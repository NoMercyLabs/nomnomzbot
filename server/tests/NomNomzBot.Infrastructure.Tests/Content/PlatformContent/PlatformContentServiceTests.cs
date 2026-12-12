// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Contracts.PlatformContent;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.PlatformContent.Entities;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Content.PlatformContent;
using NomNomzBot.Infrastructure.Tests.CustomCode;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Content.PlatformContent;

/// <summary>
/// S-ADMIN-2a — proves the platform-content propagation engine (platform-admin.md §2.1, §5) against a real
/// relational SQLite database: publish modes change the right tenant rows and no others, the blast-radius
/// preview matches real rows before anything is written, and every publish appends the audit contract.
/// </summary>
public sealed class PlatformContentServiceTests : IAsyncDisposable
{
    private PlatformContentTestDbContext _db = PlatformContentTestDbContext.New();
    private readonly IPlatformIamService _iam = Substitute.For<IPlatformIamService>();
    private readonly IVueSfcCompiler _vueCompiler = Substitute.For<IVueSfcCompiler>();
    private readonly IWidgetService _widgetService = Substitute.For<IWidgetService>();

    // This file exercises the command/widget kinds only — the pipeline kind's REAL IPipelineService
    // collaboration is proven end-to-end against a real PipelineService/PipelineEngine in
    // PlatformContentServicePipelineTests, which is why a bare substitute (never invoked here) is
    // sufficient for this file's constructor requirement.
    private readonly Application.Commands.Services.IPipelineService _pipelineService =
        Substitute.For<Application.Commands.Services.IPipelineService>();

    // This file exercises the command/widget kinds only — the code-script kind's REAL IScriptExecutor
    // collaboration (compile + the shared Jint sandbox) is proven end-to-end in
    // PlatformContentServiceCodeScriptTests, which is why a bare substitute (never invoked here) is
    // sufficient for this file's constructor requirement.
    private readonly IScriptExecutor _scriptExecutor = Substitute.For<IScriptExecutor>();
    private readonly Guid _actingPrincipalId = Guid.NewGuid();

    // Tenant widget ids the simulated CompileAsync (below) treats as a failed rebuild — set per-test.
    private readonly HashSet<Guid> _simulateRebuildFailureFor = [];

    private PlatformContentService CreateService() =>
        new(
            _db,
            _iam,
            new TestUnitOfWork(_db),
            _vueCompiler,
            _widgetService,
            _pipelineService,
            _scriptExecutor,
            ScriptBundlers.Real(),
            []
        );

    /// <summary>
    /// Stands in for the real <c>WidgetService.CompileAsync</c>: appends a new <see cref="WidgetVersion"/> row
    /// whose <c>CompiledBundle</c> is derived from the submitted source (so a test can prove the STORED bundle
    /// actually changed, not just the widget's settings), and — mirroring the real method's own contract —
    /// only repoints <c>Widget.ActiveVersionId</c> at it on a successful build. A widget id in
    /// <see cref="_simulateRebuildFailureFor"/> simulates a build failure: the version is still recorded
    /// (append-only, error row) but <c>ActiveVersionId</c> is left exactly as it was.
    /// </summary>
    private async Task<Result<WidgetVersionDetail>> SimulateCompileAsync(
        NSubstitute.Core.CallInfo call
    )
    {
        Guid widgetId = Guid.Parse(call.ArgAt<string>(1));
        string sourceCode = call.ArgAt<CompileWidgetRequest>(2).SourceCode;

        Widget? widget = await _db.Widgets.FirstOrDefaultAsync(w => w.Id == widgetId);
        if (widget is null)
            return Result.Failure<WidgetVersionDetail>("Widget not found.", "NOT_FOUND");

        bool fail = _simulateRebuildFailureFor.Contains(widgetId);
        int nextNumber =
            1
            + (
                await _db
                    .WidgetVersions.Where(v => v.WidgetId == widgetId)
                    .Select(v => (int?)v.VersionNumber)
                    .MaxAsync()
                ?? 0
            );

        WidgetVersion version = new()
        {
            Id = Guid.CreateVersion7(),
            WidgetId = widgetId,
            BroadcasterId = widget.BroadcasterId,
            VersionNumber = nextNumber,
            SourceCode = sourceCode,
            BuildStatus = fail ? "error" : "success",
            CompiledBundle = fail ? null : $"compiled::{sourceCode}",
            BuildError = fail ? "simulated rebuild failure" : null,
            ContentHash = fail ? null : new string('b', 64),
            CompiledAt = fail ? null : DateTime.UtcNow,
            CreatedAt = DateTime.UtcNow,
        };
        _db.WidgetVersions.Add(version);
        if (!fail)
            widget.ActiveVersionId = version.Id;
        await _db.SaveChangesAsync();

        return Result.Success(
            new WidgetVersionDetail(
                version.Id,
                widget.Id,
                version.VersionNumber,
                version.BuildStatus,
                version.SourceCode,
                version.BuildError,
                version.BuildLog,
                version.ContentHash,
                version.CompiledAt,
                version.CreatedAt
            )
        );
    }

    public PlatformContentServiceTests()
    {
        // The service re-asserts every action through IPlatformIamService.AuthorizePlatformAsync — that
        // funnel's own allow/deny/audit behaviour is PlatformIamService's own test suite's job; here it is
        // stubbed to allow, so these tests isolate PlatformContentService's own propagation logic and its
        // OWN audit row (AuditPublishOutcomeAsync), never PlatformIamService's internal audit write.
        _iam.AuthorizePlatformAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<Guid?>(),
                Arg.Any<bool>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>()
            )
            .Returns(Result.Success(true));

        // Widget-kind publishes gate on a real compile; default to a clean compile so command-kind tests and
        // widget-kind "happy path" tests never need to stub this explicitly — only the compile-rejection test
        // overrides it.
        _vueCompiler
            .Compile(Arg.Any<string>(), Arg.Any<string>())
            .Returns(Result.Success(new VueSfcOutput("export default {}", "")));

        // Widget-kind publishes rebuild each tenant's bundle through IWidgetService.CompileAsync — simulated
        // (see SimulateCompileAsync) so tests can assert on the real persisted WidgetVersion/bundle rather than
        // a bare mock verification.
        _widgetService
            .CompileAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CompileWidgetRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call => SimulateCompileAsync(call));
    }

    private async Task<Widget> AddWidgetAsync(
        Guid broadcasterId,
        Dictionary<string, object> settings,
        List<string> eventSubscriptions,
        Guid? sourceDefinitionId,
        int? sourceVersion,
        string? sourceHash
    )
    {
        Widget row = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = broadcasterId,
            Name = "now-playing",
            Framework = "vue",
            Source = "first_party",
            Settings = settings,
            EventSubscriptions = eventSubscriptions,
            PlatformSourceDefinitionId = sourceDefinitionId,
            PlatformSourceVersion = sourceVersion,
            PlatformSourceHash = sourceHash,
            PlatformSourceSyncedAt = sourceDefinitionId is null ? null : DateTime.UtcNow,
        };
        _db.Widgets.Add(row);
        await _db.SaveChangesAsync();
        return row;
    }

    private async Task<(
        PlatformContentDefinition Definition,
        PlatformContentVersion V1
    )> SeedPublishedWidgetDefinitionAsync(string key = "now-playing")
    {
        const string payload =
            "{\"sourceCode\":\"<template><div/></template>\",\"defaultSettings\":{\"color\":\"red\"},\"defaultEventSubscriptions\":[\"music.now_playing\"]}";
        PlatformContentDefinition definition = new()
        {
            Kind = PlatformContentKinds.Widget,
            Key = key,
            DisplayName = key,
            CreatedAt = DateTime.UtcNow,
            CreatedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentDefinitions.Add(definition);

        PlatformContentVersion v1 = new()
        {
            DefinitionId = definition.Id,
            Version = 1,
            ContentHash = PlatformContentHash.ComputeHash(payload),
            PayloadJson = payload,
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
            PublishedAt = DateTime.UtcNow,
            PublishedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v1);
        definition.CurrentVersionId = v1.Id;
        definition.LatestDraftVersionId = v1.Id;
        await _db.SaveChangesAsync();

        return (definition, v1);
    }

    private async Task<Channel> AddChannelAsync(string name)
    {
        Channel channel = new()
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            NameNormalized = name.ToLowerInvariant(),
        };
        _db.Channels.Add(channel);
        await _db.SaveChangesAsync();
        return channel;
    }

    private async Task<ChannelBuiltinCommand> AddBuiltinAsync(
        Guid broadcasterId,
        string key,
        string? overridesJson,
        Guid? sourceDefinitionId,
        int? sourceVersion,
        string? sourceHash
    )
    {
        ChannelBuiltinCommand row = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = broadcasterId,
            BuiltinKey = key,
            IsEnabled = true,
            OverridesJson = overridesJson,
            PlatformSourceDefinitionId = sourceDefinitionId,
            PlatformSourceVersion = sourceVersion,
            PlatformSourceHash = sourceHash,
            PlatformSourceSyncedAt = sourceDefinitionId is null ? null : DateTime.UtcNow,
        };
        _db.ChannelBuiltinCommands.Add(row);
        await _db.SaveChangesAsync();
        return row;
    }

    private async Task<(
        PlatformContentDefinition Definition,
        PlatformContentVersion V1
    )> SeedPublishedDefinitionAsync(string key = "sr")
    {
        PlatformContentDefinition definition = new()
        {
            Kind = PlatformContentKinds.Command,
            Key = key,
            DisplayName = key,
            CreatedAt = DateTime.UtcNow,
            CreatedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentDefinitions.Add(definition);

        PlatformContentVersion v1 = new()
        {
            DefinitionId = definition.Id,
            Version = 1,
            ContentHash = PlatformContentHash.ComputeHash("{}"),
            PayloadJson = "{}",
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
            PublishedAt = DateTime.UtcNow,
            PublishedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v1);
        definition.CurrentVersionId = v1.Id;
        definition.LatestDraftVersionId = v1.Id;
        await _db.SaveChangesAsync();

        return (definition, v1);
    }

    // ---------------------------------------------------------------------------------------------------
    // DONE-WHEN 1 + 3: update_in_place_where_untouched changes an untouched tenant's row, leaves a
    // customised tenant's row exactly as it was.
    // ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task UpdateInPlaceWhereUntouched_ChangesUntouchedTenant_LeavesCustomisedTenantUnchanged()
    {
        (PlatformContentDefinition definition, PlatformContentVersion v1) =
            await SeedPublishedDefinitionAsync();

        Channel untouchedChannel = await AddChannelAsync("untouched-streamer");
        ChannelBuiltinCommand untouchedRow = await AddBuiltinAsync(
            untouchedChannel.Id,
            "sr",
            overridesJson: null,
            sourceDefinitionId: definition.Id,
            sourceVersion: 1,
            sourceHash: v1.ContentHash
        );

        Channel customisedChannel = await AddChannelAsync("customised-streamer");
        const string customPayload = "{\"cooldownSeconds\":30}";
        ChannelBuiltinCommand customisedRow = await AddBuiltinAsync(
            customisedChannel.Id,
            "sr",
            overridesJson: customPayload,
            sourceDefinitionId: definition.Id,
            sourceVersion: 1,
            sourceHash: v1.ContentHash
        );

        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash("{\"cooldownSeconds\":10}"),
            PayloadJson = "{\"cooldownSeconds\":10}",
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v2);
        await _db.SaveChangesAsync();

        PlatformContentService sut = CreateService();

        Result<PlatformContentPublishJobDto> publishResult = await sut.PublishAsync(
            _actingPrincipalId,
            definition.Id,
            v2.Id,
            new PublishContentRequest(
                PlatformContentPublishModes.UpdateInPlaceWhereUntouched,
                PublishNote: null,
                ConfirmedPreviewAffectedCount: 1
            )
        );

        Assert.True(publishResult.IsSuccess, publishResult.ErrorMessage);
        Assert.Equal(PlatformContentPublishJobStatuses.Completed, publishResult.Value.Status);
        Assert.Equal(1, publishResult.Value.ConfirmedAffectedCount);

        ChannelBuiltinCommand untouchedAfter = await _db
            .ChannelBuiltinCommands.AsNoTracking()
            .SingleAsync(b => b.Id == untouchedRow.Id);
        Assert.Equal("{\"cooldownSeconds\":10}", untouchedAfter.OverridesJson);
        Assert.Equal(2, untouchedAfter.PlatformSourceVersion);
        Assert.Equal(v2.ContentHash, untouchedAfter.PlatformSourceHash);

        ChannelBuiltinCommand customisedAfter = await _db
            .ChannelBuiltinCommands.AsNoTracking()
            .SingleAsync(b => b.Id == customisedRow.Id);
        Assert.Equal(customPayload, customisedAfter.OverridesJson);
        Assert.Equal(1, customisedAfter.PlatformSourceVersion);
        Assert.Equal(v1.ContentHash, customisedAfter.PlatformSourceHash);
    }

    // Plan item A5: the definition detail carries the installs summary the admin reads before pushing —
    // counted from the same rows the publish selection reads.
    [Fact]
    public async Task GetDefinition_counts_installed_behind_and_edited_copies_from_real_rows()
    {
        (PlatformContentDefinition definition, PlatformContentVersion v1) =
            await SeedPublishedDefinitionAsync();
        Channel untouchedChannel = await AddChannelAsync("untouched-streamer");
        await AddBuiltinAsync(
            untouchedChannel.Id,
            "sr",
            overridesJson: null,
            sourceDefinitionId: definition.Id,
            sourceVersion: 1,
            sourceHash: v1.ContentHash
        );
        Channel customisedChannel = await AddChannelAsync("customised-streamer");
        await AddBuiltinAsync(
            customisedChannel.Id,
            "sr",
            overridesJson: "{\"cooldownSeconds\":30}",
            sourceDefinitionId: definition.Id,
            sourceVersion: 1,
            sourceHash: v1.ContentHash
        );
        Channel ownChannel = await AddChannelAsync("own-streamer");
        await AddBuiltinAsync(
            ownChannel.Id,
            "sr",
            overridesJson: null,
            sourceDefinitionId: null,
            sourceVersion: null,
            sourceHash: null
        );
        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash("{\"cooldownSeconds\":10}"),
            PayloadJson = "{\"cooldownSeconds\":10}",
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
            PublishedAt = DateTime.UtcNow,
        };
        _db.PlatformContentVersions.Add(v2);
        definition.CurrentVersionId = v2.Id;
        await _db.SaveChangesAsync();

        Result<PlatformContentDefinitionDetailDto> detail = await CreateService()
            .GetDefinitionAsync(_actingPrincipalId, definition.Id);

        Assert.True(detail.IsSuccess, detail.ErrorMessage);
        Assert.Equal(3, detail.Value.Installs.InstalledCount);
        Assert.Equal(2, detail.Value.Installs.BehindCount); // the two v1 copies; the channel's own row has no version
        Assert.Equal(2, detail.Value.Installs.EditedCount); // the customised copy and the channel's own row
    }

    // ---------------------------------------------------------------------------------------------------
    // DONE-WHEN 2: the blast-radius preview returns correct counts from real tenant rows before anything
    // is written.
    // ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task PreviewPublish_ReturnsRealCounts_AndWritesNothing()
    {
        (PlatformContentDefinition definition, PlatformContentVersion v1) =
            await SeedPublishedDefinitionAsync();

        Channel untouched1 = await AddChannelAsync("untouched-1");
        await AddBuiltinAsync(untouched1.Id, "sr", null, definition.Id, 1, v1.ContentHash);
        Channel untouched2 = await AddChannelAsync("untouched-2");
        await AddBuiltinAsync(untouched2.Id, "sr", null, definition.Id, 1, v1.ContentHash);
        Channel customised = await AddChannelAsync("customised");
        await AddBuiltinAsync(customised.Id, "sr", "{\"x\":1}", definition.Id, 1, v1.ContentHash);
        Channel neverInstalled = await AddChannelAsync("never-installed");
        await AddBuiltinAsync(neverInstalled.Id, "sr", null, sourceDefinitionId: null, null, null);

        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash("{\"a\":1}"),
            PayloadJson = "{\"a\":1}",
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v2);
        await _db.SaveChangesAsync();

        PlatformContentService sut = CreateService();

        Result<PublishPreviewDto> preview = await sut.PreviewPublishAsync(
            _actingPrincipalId,
            definition.Id,
            v2.Id,
            PlatformContentPublishModes.UpdateInPlaceWhereUntouched
        );

        Assert.True(preview.IsSuccess, preview.ErrorMessage);
        Assert.Equal(2, preview.Value.AffectedCount);
        Assert.Equal(2, preview.Value.SkippedCount); // customised + never-installed

        // Nothing written: the four rows still hold their original OverridesJson, and no publish job exists.
        List<ChannelBuiltinCommand> rows = await _db
            .ChannelBuiltinCommands.AsNoTracking()
            .ToListAsync();
        Assert.All(rows, r => Assert.True(r.PlatformSourceVersion is null or 1));
        Assert.Equal(0, await _db.PlatformContentPublishJobs.CountAsync());
    }

    // ---------------------------------------------------------------------------------------------------
    // Regression (S-UX-4-FINISH): the blast-radius preview is cross-tenant BY DESIGN — it must count every
    // affected tenant even when the CALLING platform employee happens to own a channel of their own. Before
    // PlatformContentService.IgnoreQueryFilters()'d these queries, the ambient CurrentTenantService value
    // (set from the caller's OWN channel by TenantResolutionMiddleware whenever a request carries no
    // explicit channelId — every platform/content/* route) silently scoped "every tenant" down to just that
    // one channel, undercounting (or, as here, entirely missing) every other tenant. Found live: driving the
    // Content tab as an admin who also owns a channel returned skippedCount 0 when it should have been 1.
    // ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task PreviewPublish_CountsEveryTenant_EvenWhenCallerHasAnAmbientTenantOfTheirOwn()
    {
        await _db.DisposeAsync();

        Channel callersOwnChannel = new()
        {
            Id = Guid.CreateVersion7(),
            Name = "callers-own-channel",
            NameNormalized = "callers-own-channel",
        };

        // The ambient tenant is set to the CALLER'S OWN channel — exactly what TenantResolutionMiddleware
        // does for a request with no explicit channelId, which is every request this service's controller
        // (PlatformContentController) ever receives.
        _db = PlatformContentTestDbContext.New(ambientTenantId: callersOwnChannel.Id);
        _db.Channels.Add(callersOwnChannel);
        await _db.SaveChangesAsync();

        (PlatformContentDefinition definition, PlatformContentVersion v1) =
            await SeedPublishedDefinitionAsync();

        // Installed on the caller's OWN channel (untouched) ...
        await AddBuiltinAsync(callersOwnChannel.Id, "sr", null, definition.Id, 1, v1.ContentHash);
        // ... AND on a completely different tenant the caller does not own (also untouched) — this is the
        // row the bug hid.
        Channel otherTenant = await AddChannelAsync("other-tenant");
        await AddBuiltinAsync(otherTenant.Id, "sr", null, definition.Id, 1, v1.ContentHash);

        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash("{\"a\":1}"),
            PayloadJson = "{\"a\":1}",
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v2);
        await _db.SaveChangesAsync();

        PlatformContentService sut = CreateService();

        Result<PublishPreviewDto> preview = await sut.PreviewPublishAsync(
            _actingPrincipalId,
            definition.Id,
            v2.Id,
            PlatformContentPublishModes.UpdateInPlaceWhereUntouched
        );

        Assert.True(preview.IsSuccess, preview.ErrorMessage);
        // Both tenants, not just the caller's own — this is the line that fails without IgnoreQueryFilters.
        Assert.Equal(2, preview.Value.AffectedCount);
        Assert.Contains("other-tenant", preview.Value.SampleTenantNames);
        Assert.Contains("callers-own-channel", preview.Value.SampleTenantNames);
    }

    // ---------------------------------------------------------------------------------------------------
    // DONE-WHEN 3: publish_as_new touches nothing; force overwrites every installed row including edits.
    // ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task PublishAsNew_TouchesNoTenantRows()
    {
        (PlatformContentDefinition definition, PlatformContentVersion v1) =
            await SeedPublishedDefinitionAsync();

        Channel channel = await AddChannelAsync("streamer");
        const string original = "{\"keep\":true}";
        ChannelBuiltinCommand row = await AddBuiltinAsync(
            channel.Id,
            "sr",
            original,
            definition.Id,
            1,
            v1.ContentHash
        );

        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash("{\"new\":true}"),
            PayloadJson = "{\"new\":true}",
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v2);
        await _db.SaveChangesAsync();

        PlatformContentService sut = CreateService();

        Result<PublishPreviewDto> preview = await sut.PreviewPublishAsync(
            _actingPrincipalId,
            definition.Id,
            v2.Id,
            PlatformContentPublishModes.PublishAsNew
        );
        Assert.Equal(0, preview.Value.AffectedCount);

        Result<PlatformContentPublishJobDto> publishResult = await sut.PublishAsync(
            _actingPrincipalId,
            definition.Id,
            v2.Id,
            new PublishContentRequest(PlatformContentPublishModes.PublishAsNew, null, 0)
        );

        Assert.True(publishResult.IsSuccess, publishResult.ErrorMessage);
        Assert.Equal(0, publishResult.Value.ConfirmedAffectedCount);

        ChannelBuiltinCommand after = await _db
            .ChannelBuiltinCommands.AsNoTracking()
            .SingleAsync(b => b.Id == row.Id);
        Assert.Equal(original, after.OverridesJson);
        Assert.Equal(1, after.PlatformSourceVersion);
    }

    [Fact]
    public async Task Force_OverwritesEveryInstalledRow_IncludingCustomisedOnes()
    {
        (PlatformContentDefinition definition, PlatformContentVersion v1) =
            await SeedPublishedDefinitionAsync();

        Channel untouchedChannel = await AddChannelAsync("untouched");
        ChannelBuiltinCommand untouchedRow = await AddBuiltinAsync(
            untouchedChannel.Id,
            "sr",
            null,
            definition.Id,
            1,
            v1.ContentHash
        );
        Channel customisedChannel = await AddChannelAsync("customised");
        ChannelBuiltinCommand customisedRow = await AddBuiltinAsync(
            customisedChannel.Id,
            "sr",
            "{\"mine\":true}",
            definition.Id,
            1,
            v1.ContentHash
        );

        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash("{\"forced\":true}"),
            PayloadJson = "{\"forced\":true}",
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v2);
        await _db.SaveChangesAsync();

        PlatformContentService sut = CreateService();

        Result<PublishPreviewDto> preview = await sut.PreviewPublishAsync(
            _actingPrincipalId,
            definition.Id,
            v2.Id,
            PlatformContentPublishModes.Force
        );
        Assert.Equal(2, preview.Value.AffectedCount);
        Assert.Equal(0, preview.Value.SkippedCount);

        Result<PlatformContentPublishJobDto> publishResult = await sut.PublishAsync(
            _actingPrincipalId,
            definition.Id,
            v2.Id,
            new PublishContentRequest(
                PlatformContentPublishModes.Force,
                PublishNote: "security fix — overwrite everyone",
                ConfirmedPreviewAffectedCount: 2
            )
        );

        Assert.True(publishResult.IsSuccess, publishResult.ErrorMessage);
        Assert.Equal(2, publishResult.Value.ConfirmedAffectedCount);

        ChannelBuiltinCommand untouchedAfter = await _db
            .ChannelBuiltinCommands.AsNoTracking()
            .SingleAsync(b => b.Id == untouchedRow.Id);
        Assert.Equal("{\"forced\":true}", untouchedAfter.OverridesJson);

        ChannelBuiltinCommand customisedAfter = await _db
            .ChannelBuiltinCommands.AsNoTracking()
            .SingleAsync(b => b.Id == customisedRow.Id);
        Assert.Equal("{\"forced\":true}", customisedAfter.OverridesJson);
        Assert.Equal(2, customisedAfter.PlatformSourceVersion);
    }

    // ---------------------------------------------------------------------------------------------------
    // DONE-WHEN 4: every publish writes the audit record §5 specifies.
    // ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Publish_WritesAuditRecordWithAffectedCountAndJobId()
    {
        (PlatformContentDefinition definition, PlatformContentVersion v1) =
            await SeedPublishedDefinitionAsync();

        Channel channel = await AddChannelAsync("streamer");
        await AddBuiltinAsync(channel.Id, "sr", null, definition.Id, 1, v1.ContentHash);

        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash("{\"a\":1}"),
            PayloadJson = "{\"a\":1}",
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v2);
        await _db.SaveChangesAsync();

        PlatformContentService sut = CreateService();

        Result<PlatformContentPublishJobDto> publishResult = await sut.PublishAsync(
            _actingPrincipalId,
            definition.Id,
            v2.Id,
            new PublishContentRequest(
                PlatformContentPublishModes.UpdateInPlaceWhereUntouched,
                null,
                1
            )
        );
        Assert.True(publishResult.IsSuccess, publishResult.ErrorMessage);
        Guid jobId = publishResult.Value.Id;

        IamAuditLog auditRow = await _db
            .IamAuditLogs.AsNoTracking()
            .SingleAsync(a => a.PublishJobId == jobId);
        Assert.Equal("content:publish", auditRow.Permission);
        Assert.Equal($"command:sr@v2", auditRow.TargetResource);
        Assert.Equal(1, auditRow.AffectedTenantCount);
        Assert.Equal(IamOutcome.Allowed, auditRow.Outcome);
        Assert.Equal(_actingPrincipalId, auditRow.PrincipalId);
    }

    [Fact]
    public async Task ForcePublish_WithoutJustification_IsRejected()
    {
        (PlatformContentDefinition definition, PlatformContentVersion _) =
            await SeedPublishedDefinitionAsync();

        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash("{\"a\":1}"),
            PayloadJson = "{\"a\":1}",
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v2);
        await _db.SaveChangesAsync();

        PlatformContentService sut = CreateService();

        Result<PlatformContentPublishJobDto> publishResult = await sut.PublishAsync(
            _actingPrincipalId,
            definition.Id,
            v2.Id,
            new PublishContentRequest(PlatformContentPublishModes.Force, PublishNote: null, 0)
        );

        Assert.True(publishResult.IsFailure);
        Assert.Equal("VALIDATION_FAILED", publishResult.ErrorCode);
        Assert.Equal(0, await _db.PlatformContentPublishJobs.CountAsync());
    }

    [Fact]
    public async Task Publish_WithStalePreviewCount_FailsClosedAsPreviewStale()
    {
        (PlatformContentDefinition definition, PlatformContentVersion v1) =
            await SeedPublishedDefinitionAsync();

        Channel channel = await AddChannelAsync("streamer");
        await AddBuiltinAsync(channel.Id, "sr", null, definition.Id, 1, v1.ContentHash);

        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash("{\"a\":1}"),
            PayloadJson = "{\"a\":1}",
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v2);
        await _db.SaveChangesAsync();

        PlatformContentService sut = CreateService();

        // Confirmed count (5) does not match the real affected count (1) — a tenant edited/onboarded
        // between preview and publish.
        Result<PlatformContentPublishJobDto> publishResult = await sut.PublishAsync(
            _actingPrincipalId,
            definition.Id,
            v2.Id,
            new PublishContentRequest(
                PlatformContentPublishModes.UpdateInPlaceWhereUntouched,
                null,
                5
            )
        );

        Assert.True(publishResult.IsFailure);
        Assert.Equal("PREVIEW_STALE", publishResult.ErrorCode);
        Assert.Equal(0, await _db.PlatformContentPublishJobs.CountAsync());
    }

    // ---------------------------------------------------------------------------------------------------
    // S-ADMIN-2c — widget kind on the same spine (platform-admin.md §3.1, generalized to Widget).
    // ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Widget_UpdateInPlaceWhereUntouched_ChangesUntouchedTenant_LeavesCustomisedTenantUnchanged()
    {
        (PlatformContentDefinition definition, PlatformContentVersion _) =
            await SeedPublishedWidgetDefinitionAsync();
        string v1SettingsHash = WidgetContentPayload.ComputeSettingsHash(
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"]
        );

        Channel untouchedChannel = await AddChannelAsync("untouched-streamer");
        Widget untouchedRow = await AddWidgetAsync(
            untouchedChannel.Id,
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"],
            definition.Id,
            1,
            v1SettingsHash
        );

        Channel customisedChannel = await AddChannelAsync("customised-streamer");
        Widget customisedRow = await AddWidgetAsync(
            customisedChannel.Id,
            new Dictionary<string, object> { ["color"] = "blue" }, // tenant edited the colour
            ["music.now_playing"],
            definition.Id,
            1,
            v1SettingsHash
        );

        const string v2Payload =
            "{\"sourceCode\":\"<template><div/></template>\",\"defaultSettings\":{\"color\":\"green\"},\"defaultEventSubscriptions\":[\"music.now_playing\"]}";
        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash(v2Payload),
            PayloadJson = v2Payload,
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v2);
        await _db.SaveChangesAsync();

        PlatformContentService sut = CreateService();

        Result<PlatformContentPublishJobDto> publishResult = await sut.PublishAsync(
            _actingPrincipalId,
            definition.Id,
            v2.Id,
            new PublishContentRequest(
                PlatformContentPublishModes.UpdateInPlaceWhereUntouched,
                PublishNote: null,
                ConfirmedPreviewAffectedCount: 1
            )
        );

        Assert.True(publishResult.IsSuccess, publishResult.ErrorMessage);
        Assert.Equal(1, publishResult.Value.ConfirmedAffectedCount);

        Widget untouchedAfter = await _db
            .Widgets.AsNoTracking()
            .SingleAsync(w => w.Id == untouchedRow.Id);
        Assert.Equal("green", untouchedAfter.Settings["color"]);
        Assert.Equal(2, untouchedAfter.PlatformSourceVersion);

        Widget customisedAfter = await _db
            .Widgets.AsNoTracking()
            .SingleAsync(w => w.Id == customisedRow.Id);
        Assert.Equal("blue", customisedAfter.Settings["color"]);
        Assert.Equal(1, customisedAfter.PlatformSourceVersion);
    }

    [Fact]
    public async Task Widget_UpdateInPlaceWhereUntouched_LeavesTenantWhoEditedTheCode_Unchanged()
    {
        (PlatformContentDefinition definition, PlatformContentVersion _) =
            await SeedPublishedWidgetDefinitionAsync();
        string v1SettingsHash = WidgetContentPayload.ComputeSettingsHash(
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"]
        );
        const string catalogueSource = "<template><div/></template>";

        // Both tenants kept the default settings, so the settings hash alone reads both as untouched. Only the
        // second one saved its own code over the catalogue version.
        Channel untouchedChannel = await AddChannelAsync("untouched-streamer");
        Widget untouchedRow = await AddWidgetAsync(
            untouchedChannel.Id,
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"],
            definition.Id,
            1,
            v1SettingsHash
        );
        await AddWidgetVersionAsync(untouchedRow, 1, catalogueSource);
        untouchedRow.CatalogueVersionNumber = 1;

        Channel editedChannel = await AddChannelAsync("code-edited-streamer");
        Widget editedRow = await AddWidgetAsync(
            editedChannel.Id,
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"],
            definition.Id,
            1,
            v1SettingsHash
        );
        await AddWidgetVersionAsync(editedRow, 1, catalogueSource);
        WidgetVersion channelEdit = await AddWidgetVersionAsync(
            editedRow,
            2,
            "<template><p>mine</p></template>"
        );
        editedRow.CatalogueVersionNumber = 1;
        editedRow.ActiveVersionId = channelEdit.Id;
        await _db.SaveChangesAsync();

        const string v2Payload =
            "{\"sourceCode\":\"<template><span/></template>\",\"defaultSettings\":{\"color\":\"green\"},\"defaultEventSubscriptions\":[\"music.now_playing\"]}";
        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash(v2Payload),
            PayloadJson = v2Payload,
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v2);
        await _db.SaveChangesAsync();

        Result<PlatformContentPublishJobDto> publishResult = await CreateService()
            .PublishAsync(
                _actingPrincipalId,
                definition.Id,
                v2.Id,
                new PublishContentRequest(
                    PlatformContentPublishModes.UpdateInPlaceWhereUntouched,
                    PublishNote: null,
                    ConfirmedPreviewAffectedCount: 1
                )
            );

        Assert.True(publishResult.IsSuccess, publishResult.ErrorMessage);
        Assert.Equal(1, publishResult.Value.ConfirmedAffectedCount);

        // The untouched tenant took the new catalogue source, and that version is its new catalogue baseline.
        Widget untouchedAfter = await _db
            .Widgets.AsNoTracking()
            .SingleAsync(w => w.Id == untouchedRow.Id);
        WidgetVersion untouchedActive = await _db
            .WidgetVersions.AsNoTracking()
            .SingleAsync(v => v.Id == untouchedAfter.ActiveVersionId);
        Assert.Equal("<template><span/></template>", untouchedActive.SourceCode);
        Assert.Equal(2, untouchedAfter.CatalogueVersionNumber);

        // The code-edited tenant keeps serving its own code: no new version, nothing re-stamped.
        Widget editedAfter = await _db
            .Widgets.AsNoTracking()
            .SingleAsync(w => w.Id == editedRow.Id);
        Assert.Equal(channelEdit.Id, editedAfter.ActiveVersionId);
        Assert.Equal(2, await _db.WidgetVersions.CountAsync(v => v.WidgetId == editedRow.Id));
        Assert.Equal("red", editedAfter.Settings["color"]);
        Assert.Equal(1, editedAfter.PlatformSourceVersion);
        Assert.Equal(1, editedAfter.CatalogueVersionNumber);
    }

    [Fact]
    public async Task Widget_AdminPublish_OwnsTheGalleryRow_AndTheSeederOffersTheShippedFileAsADraft()
    {
        const string key = "alerts";
        const string olderShippedSource = "<template><i>older shipped file</i></template>";
        const string adminSource = "<template><b>admin</b></template>";
        string newShippedSource = Infrastructure.Content.Widgets.FirstPartyWidgetSettings.SourceOf(
            key
        );

        WidgetGalleryItem gallery = new()
        {
            NaturalKey = key,
            Name = "Alerts",
            Framework = "vue",
            SourceKind = "in_repo",
            TrustTier = "first_party",
            ReviewStatus = "verified",
            SourceCode = olderShippedSource,
            SourceRevision = 1,
        };
        _db.WidgetGalleryItems.Add(gallery);
        (PlatformContentDefinition definition, PlatformContentVersion _) =
            await SeedPublishedWidgetDefinitionAsync(key);

        Channel channel = await AddChannelAsync("installed-streamer");
        Widget installed = await AddWidgetAsync(
            channel.Id,
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"],
            definition.Id,
            1,
            WidgetContentPayload.ComputeSettingsHash(
                new Dictionary<string, object> { ["color"] = "red" },
                ["music.now_playing"]
            )
        );
        await AddWidgetVersionAsync(installed, 1, olderShippedSource);
        installed.GalleryItemId = gallery.Id;
        installed.InstalledSourceRevision = 1;
        installed.CatalogueVersionNumber = 1;
        await _db.SaveChangesAsync();

        const string v2Payload =
            "{\"sourceCode\":\"<template><b>admin</b></template>\",\"defaultSettings\":{\"color\":\"red\"},\"defaultEventSubscriptions\":[\"music.now_playing\"]}";
        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash(v2Payload),
            PayloadJson = v2Payload,
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v2);
        await _db.SaveChangesAsync();

        Result<PlatformContentPublishJobDto> publishResult = await CreateService()
            .PublishAsync(
                _actingPrincipalId,
                definition.Id,
                v2.Id,
                new PublishContentRequest(
                    PlatformContentPublishModes.UpdateInPlaceWhereUntouched,
                    PublishNote: null,
                    ConfirmedPreviewAffectedCount: 1
                )
            );
        Assert.True(publishResult.IsSuccess, publishResult.ErrorMessage);

        // The publish wrote the gallery row: admin source, a revision bump, and admin ownership.
        WidgetGalleryItem afterPublish = await _db
            .WidgetGalleryItems.AsNoTracking()
            .SingleAsync(i => i.Id == gallery.Id);
        Assert.Equal(adminSource, afterPublish.SourceCode);
        Assert.Equal(2, afterPublish.SourceRevision);
        Assert.True(afterPublish.AdminOwned);

        // Two seeder runs with a different shipped file: the row keeps the admin source, and the shipped file
        // waits as one draft version on the admin definition.
        Infrastructure.Content.Widgets.FirstPartyWidgetCatalogueSeeder seeder = new(_db);
        await seeder.SeedAsync();
        await _db.SaveChangesAsync();
        await seeder.SeedAsync();
        await _db.SaveChangesAsync();

        WidgetGalleryItem afterSeed = await _db
            .WidgetGalleryItems.AsNoTracking()
            .SingleAsync(i => i.Id == gallery.Id);
        Assert.Equal(adminSource, afterSeed.SourceCode);
        Assert.Equal(2, afterSeed.SourceRevision);
        Assert.True(afterSeed.AdminOwned);

        Widget installedAfter = await _db
            .Widgets.AsNoTracking()
            .SingleAsync(w => w.Id == installed.Id);
        WidgetVersion installedActive = await _db
            .WidgetVersions.AsNoTracking()
            .SingleAsync(v => v.Id == installedAfter.ActiveVersionId);
        Assert.Equal(adminSource, installedActive.SourceCode);

        PlatformContentDefinition definitionAfter = await _db
            .PlatformContentDefinitions.AsNoTracking()
            .SingleAsync(d => d.Id == definition.Id);
        Assert.Equal(v2.Id, definitionAfter.CurrentVersionId);
        List<PlatformContentVersion> drafts = await _db
            .PlatformContentVersions.AsNoTracking()
            .Where(v => v.DefinitionId == definition.Id && v.PublishedAt == null)
            .ToListAsync();
        PlatformContentVersion draft = Assert.Single(drafts);
        Assert.Equal(3, draft.Version);
        Assert.Equal(draft.Id, definitionAfter.LatestDraftVersionId);
        Assert.True(
            WidgetContentPayload.TryParse(
                draft.PayloadJson,
                out WidgetContentPayload? shipped,
                out string? parseError
            ),
            parseError
        );
        Assert.Equal(newShippedSource, shipped!.SourceCode);
    }

    private async Task<WidgetVersion> AddWidgetVersionAsync(
        Widget widget,
        int versionNumber,
        string sourceCode
    )
    {
        WidgetVersion version = new()
        {
            WidgetId = widget.Id,
            BroadcasterId = widget.BroadcasterId,
            VersionNumber = versionNumber,
            SourceCode = sourceCode,
            BuildStatus = "success",
            CompiledBundle = $"compiled::{sourceCode}",
            ContentHash = new string('c', 64),
            CompiledAt = DateTime.UtcNow,
            CreatedAt = DateTime.UtcNow,
        };
        _db.WidgetVersions.Add(version);
        await _db.SaveChangesAsync();
        return version;
    }

    [Fact]
    public async Task Widget_PreviewPublish_ReturnsRealCounts_AndWritesNothing()
    {
        (PlatformContentDefinition definition, PlatformContentVersion _) =
            await SeedPublishedWidgetDefinitionAsync();
        string v1SettingsHash = WidgetContentPayload.ComputeSettingsHash(
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"]
        );

        Channel untouched1 = await AddChannelAsync("untouched-1");
        await AddWidgetAsync(
            untouched1.Id,
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"],
            definition.Id,
            1,
            v1SettingsHash
        );
        Channel customised = await AddChannelAsync("customised");
        await AddWidgetAsync(
            customised.Id,
            new Dictionary<string, object> { ["color"] = "purple" },
            ["music.now_playing"],
            definition.Id,
            1,
            v1SettingsHash
        );
        Channel neverInstalled = await AddChannelAsync("never-installed");
        await AddWidgetAsync(
            neverInstalled.Id,
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"],
            sourceDefinitionId: null,
            null,
            null
        );

        const string v2Payload =
            "{\"sourceCode\":\"<template><div/></template>\",\"defaultSettings\":{\"color\":\"green\"},\"defaultEventSubscriptions\":[\"music.now_playing\"]}";
        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash(v2Payload),
            PayloadJson = v2Payload,
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v2);
        await _db.SaveChangesAsync();

        PlatformContentService sut = CreateService();

        Result<PublishPreviewDto> preview = await sut.PreviewPublishAsync(
            _actingPrincipalId,
            definition.Id,
            v2.Id,
            PlatformContentPublishModes.UpdateInPlaceWhereUntouched
        );

        Assert.True(preview.IsSuccess, preview.ErrorMessage);
        Assert.Equal(1, preview.Value.AffectedCount); // untouched1 only
        Assert.Equal(1, preview.Value.SkippedCount); // customised (never-installed isn't in the candidate set)

        // Nothing written: every widget row still holds its original settings, and no publish job exists.
        List<Widget> rows = await _db.Widgets.AsNoTracking().ToListAsync();
        Assert.All(rows, w => Assert.True(w.PlatformSourceVersion is null or 1));
        Assert.Equal(0, await _db.PlatformContentPublishJobs.CountAsync());
    }

    [Fact]
    public async Task Widget_Publish_RejectsWhenSourceFailsToCompile_WritesNothing()
    {
        (PlatformContentDefinition definition, PlatformContentVersion _) =
            await SeedPublishedWidgetDefinitionAsync();
        string v1SettingsHash = WidgetContentPayload.ComputeSettingsHash(
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"]
        );
        Channel channel = await AddChannelAsync("streamer");
        Widget row = await AddWidgetAsync(
            channel.Id,
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"],
            definition.Id,
            1,
            v1SettingsHash
        );

        const string brokenPayload =
            "{\"sourceCode\":\"<template><div></template>\",\"defaultSettings\":{\"color\":\"green\"},\"defaultEventSubscriptions\":[\"music.now_playing\"]}";
        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash(brokenPayload),
            PayloadJson = brokenPayload,
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v2);
        await _db.SaveChangesAsync();

        _vueCompiler
            .Compile(Arg.Any<string>(), Arg.Any<string>())
            .Returns(
                Result.Failure<VueSfcOutput>("Unclosed tag <div>.", "WIDGET_VUE_COMPILE_FAILED")
            );

        PlatformContentService sut = CreateService();

        Result<PlatformContentPublishJobDto> publishResult = await sut.PublishAsync(
            _actingPrincipalId,
            definition.Id,
            v2.Id,
            new PublishContentRequest(
                PlatformContentPublishModes.UpdateInPlaceWhereUntouched,
                PublishNote: null,
                ConfirmedPreviewAffectedCount: 1
            )
        );

        Assert.True(publishResult.IsFailure);
        Assert.Equal("VALIDATION_FAILED", publishResult.ErrorCode);
        Assert.Equal(0, await _db.PlatformContentPublishJobs.CountAsync());

        Widget rowAfter = await _db.Widgets.AsNoTracking().SingleAsync(w => w.Id == row.Id);
        Assert.Equal("red", rowAfter.Settings["color"]);
        Assert.Equal(1, rowAfter.PlatformSourceVersion);
    }

    [Fact]
    public async Task Widget_Publish_WritesAuditRecordWithAffectedCountAndJobId()
    {
        (PlatformContentDefinition definition, PlatformContentVersion _) =
            await SeedPublishedWidgetDefinitionAsync();
        string v1SettingsHash = WidgetContentPayload.ComputeSettingsHash(
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"]
        );
        Channel channel = await AddChannelAsync("streamer");
        await AddWidgetAsync(
            channel.Id,
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"],
            definition.Id,
            1,
            v1SettingsHash
        );

        const string v2Payload =
            "{\"sourceCode\":\"<template><div/></template>\",\"defaultSettings\":{\"color\":\"green\"},\"defaultEventSubscriptions\":[\"music.now_playing\"]}";
        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash(v2Payload),
            PayloadJson = v2Payload,
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v2);
        await _db.SaveChangesAsync();

        PlatformContentService sut = CreateService();

        Result<PlatformContentPublishJobDto> publishResult = await sut.PublishAsync(
            _actingPrincipalId,
            definition.Id,
            v2.Id,
            new PublishContentRequest(
                PlatformContentPublishModes.UpdateInPlaceWhereUntouched,
                null,
                1
            )
        );
        Assert.True(publishResult.IsSuccess, publishResult.ErrorMessage);
        Guid jobId = publishResult.Value.Id;

        IamAuditLog auditRow = await _db
            .IamAuditLogs.AsNoTracking()
            .SingleAsync(a => a.PublishJobId == jobId);
        Assert.Equal("content:publish", auditRow.Permission);
        Assert.Equal("widget:now-playing@v2", auditRow.TargetResource);
        Assert.Equal(1, auditRow.AffectedTenantCount);
        Assert.Equal(IamOutcome.Allowed, auditRow.Outcome);
    }

    // ---------------------------------------------------------------------------------------------------
    // S-ADMIN-2c-b — a widget publish rebuilds the tenant's compiled bundle, not just Settings/Subscriptions.
    // ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Widget_Publish_RebuildsUntouchedTenantsCompiledBundle_ToReflectTheNewSource()
    {
        (PlatformContentDefinition definition, PlatformContentVersion _) =
            await SeedPublishedWidgetDefinitionAsync();
        string v1SettingsHash = WidgetContentPayload.ComputeSettingsHash(
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"]
        );

        Channel channel = await AddChannelAsync("untouched-streamer");
        Widget row = await AddWidgetAsync(
            channel.Id,
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"],
            definition.Id,
            1,
            v1SettingsHash
        );

        const string v2Payload =
            "{\"sourceCode\":\"<template><div class=\\\"v2\\\"/></template>\",\"defaultSettings\":{\"color\":\"green\"},\"defaultEventSubscriptions\":[\"music.now_playing\"]}";
        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash(v2Payload),
            PayloadJson = v2Payload,
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v2);
        await _db.SaveChangesAsync();

        PlatformContentService sut = CreateService();
        Result<PlatformContentPublishJobDto> publishResult = await sut.PublishAsync(
            _actingPrincipalId,
            definition.Id,
            v2.Id,
            new PublishContentRequest(
                PlatformContentPublishModes.UpdateInPlaceWhereUntouched,
                PublishNote: null,
                ConfirmedPreviewAffectedCount: 1
            )
        );

        Assert.True(publishResult.IsSuccess, publishResult.ErrorMessage);
        Assert.Empty(publishResult.Value.RebuildFailedWidgetIds);

        Widget afterPublish = await _db.Widgets.AsNoTracking().SingleAsync(w => w.Id == row.Id);
        Assert.NotNull(afterPublish.ActiveVersionId);

        // Not just Settings — the STORED compiled bundle must actually reflect the new Vue source.
        WidgetVersion active = await _db
            .WidgetVersions.AsNoTracking()
            .SingleAsync(v => v.Id == afterPublish.ActiveVersionId);
        Assert.Equal("success", active.BuildStatus);
        Assert.Contains("v2", active.CompiledBundle);
    }

    [Fact]
    public async Task Widget_Publish_SkipsCustomisedTenant_AndRecordsAFailedTenantRebuildWithoutBlankingItsBundle()
    {
        (PlatformContentDefinition definition, PlatformContentVersion _) =
            await SeedPublishedWidgetDefinitionAsync();
        string v1SettingsHash = WidgetContentPayload.ComputeSettingsHash(
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"]
        );

        Channel customisedChannel = await AddChannelAsync("customised-streamer");
        Widget customisedRow = await AddWidgetAsync(
            customisedChannel.Id,
            new Dictionary<string, object> { ["color"] = "blue" }, // tenant edited it — excluded upstream
            ["music.now_playing"],
            definition.Id,
            1,
            v1SettingsHash
        );

        Channel failingChannel = await AddChannelAsync("failing-rebuild-streamer");
        Widget failingRow = await AddWidgetAsync(
            failingChannel.Id,
            new Dictionary<string, object> { ["color"] = "red" },
            ["music.now_playing"],
            definition.Id,
            1,
            v1SettingsHash
        );
        // Give it a PREVIOUS successful bundle so we can prove it survives the failed rebuild untouched.
        WidgetVersion previousGood = new()
        {
            Id = Guid.CreateVersion7(),
            WidgetId = failingRow.Id,
            BroadcasterId = failingChannel.Id,
            VersionNumber = 1,
            SourceCode = "<template><div class=\"v1\"/></template>",
            BuildStatus = "success",
            CompiledBundle = "compiled::v1-bundle",
            ContentHash = new string('a', 64),
            CompiledAt = DateTime.UtcNow,
            CreatedAt = DateTime.UtcNow,
        };
        _db.WidgetVersions.Add(previousGood);
        failingRow.ActiveVersionId = previousGood.Id;
        await _db.SaveChangesAsync();
        _simulateRebuildFailureFor.Add(failingRow.Id);

        const string v2Payload =
            "{\"sourceCode\":\"<template><div class=\\\"v2\\\"/></template>\",\"defaultSettings\":{\"color\":\"green\"},\"defaultEventSubscriptions\":[\"music.now_playing\"]}";
        PlatformContentVersion v2 = new()
        {
            DefinitionId = definition.Id,
            Version = 2,
            ContentHash = PlatformContentHash.ComputeHash(v2Payload),
            PayloadJson = v2Payload,
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = _actingPrincipalId,
        };
        _db.PlatformContentVersions.Add(v2);
        await _db.SaveChangesAsync();

        PlatformContentService sut = CreateService();
        Result<PlatformContentPublishJobDto> publishResult = await sut.PublishAsync(
            _actingPrincipalId,
            definition.Id,
            v2.Id,
            new PublishContentRequest(
                PlatformContentPublishModes.UpdateInPlaceWhereUntouched,
                PublishNote: null,
                ConfirmedPreviewAffectedCount: 1 // only failingRow is untouched-and-linked; customisedRow is skipped
            )
        );

        Assert.True(publishResult.IsSuccess, publishResult.ErrorMessage);

        // The failure is recorded on the job — never silently swallowed.
        Assert.Contains(failingRow.Id, publishResult.Value.RebuildFailedWidgetIds);

        // The customised tenant was never even attempted: its settings AND its bundle are untouched, and no
        // new WidgetVersion was appended for it.
        Widget customisedAfter = await _db
            .Widgets.AsNoTracking()
            .SingleAsync(w => w.Id == customisedRow.Id);
        Assert.Equal("blue", customisedAfter.Settings["color"]);
        Assert.Equal(0, await _db.WidgetVersions.CountAsync(v => v.WidgetId == customisedRow.Id));

        // The failing tenant's settings were updated (fan-out still ran) but its PREVIOUS successful bundle
        // stays live — a rebuild failure never blanks a working overlay.
        Widget failingAfter = await _db
            .Widgets.AsNoTracking()
            .SingleAsync(w => w.Id == failingRow.Id);
        Assert.Equal("green", failingAfter.Settings["color"]);
        Assert.Equal(previousGood.Id, failingAfter.ActiveVersionId);
    }

    // ---------------------------------------------------------------------------------------------------
    // §3.1: retiring a definition stops it being offered again and touches NOTHING that is already
    // installed. This is what makes RetireDefinition's [NotDestructive] classification true rather than
    // merely present — the scanner accepts any classification, so only this test can catch a retire that
    // grows a cascade.
    // ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task RetireDefinition_StampsRetiredAt_AndLeavesEveryInstalledTenantCopyRunning()
    {
        (PlatformContentDefinition definition, PlatformContentVersion v1) =
            await SeedPublishedDefinitionAsync();

        Channel untouchedChannel = await AddChannelAsync("untouched-streamer");
        ChannelBuiltinCommand untouchedRow = await AddBuiltinAsync(
            untouchedChannel.Id,
            "sr",
            overridesJson: null,
            definition.Id,
            sourceVersion: 1,
            v1.ContentHash
        );

        Channel customisedChannel = await AddChannelAsync("customised-streamer");
        const string customPayload = "{\"cooldownSeconds\":99}";
        ChannelBuiltinCommand customisedRow = await AddBuiltinAsync(
            customisedChannel.Id,
            "sr",
            customPayload,
            definition.Id,
            sourceVersion: 1,
            sourceHash: "a-hash-that-no-longer-matches"
        );

        PlatformContentService sut = CreateService();
        Result result = await sut.RetireDefinitionAsync(_actingPrincipalId, definition.Id);

        Assert.True(result.IsSuccess, result.ErrorMessage);

        PlatformContentDefinition retired = await _db
            .PlatformContentDefinitions.AsNoTracking()
            .SingleAsync(d => d.Id == definition.Id);
        Assert.NotNull(retired.RetiredAt);

        // Both installed copies keep running, byte for byte: enabled, their own overrides, and still
        // pointing at the definition they came from. A retire that cascaded would blank one of these.
        ChannelBuiltinCommand untouchedAfter = await _db
            .ChannelBuiltinCommands.AsNoTracking()
            .SingleAsync(b => b.Id == untouchedRow.Id);
        Assert.True(untouchedAfter.IsEnabled);
        Assert.Null(untouchedAfter.OverridesJson);
        Assert.Equal(definition.Id, untouchedAfter.PlatformSourceDefinitionId);
        Assert.Equal(1, untouchedAfter.PlatformSourceVersion);
        Assert.Equal(v1.ContentHash, untouchedAfter.PlatformSourceHash);

        ChannelBuiltinCommand customisedAfter = await _db
            .ChannelBuiltinCommands.AsNoTracking()
            .SingleAsync(b => b.Id == customisedRow.Id);
        Assert.True(customisedAfter.IsEnabled);
        Assert.Equal(customPayload, customisedAfter.OverridesJson);
        Assert.Equal(definition.Id, customisedAfter.PlatformSourceDefinitionId);
        Assert.Equal(1, customisedAfter.PlatformSourceVersion);

        // The published version itself survives — retiring the catalogue entry does not unpublish what
        // tenants are already running from.
        PlatformContentVersion versionAfter = await _db
            .PlatformContentVersions.AsNoTracking()
            .SingleAsync(v => v.Id == v1.Id);
        Assert.NotNull(versionAfter.PublishedAt);
        Assert.Equal(2, await _db.ChannelBuiltinCommands.CountAsync());
    }

    public async ValueTask DisposeAsync() => await _db.DisposeAsync();
}
