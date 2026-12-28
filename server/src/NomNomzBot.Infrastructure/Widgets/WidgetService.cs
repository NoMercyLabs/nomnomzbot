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

using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.DevPlatform.Dtos;
using NomNomzBot.Application.DevPlatform.Projects;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.PlatformContent.Entities;
using NomNomzBot.Domain.Sound.Entities;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Domain.Widgets.Events;
using NomNomzBot.Infrastructure.Content.PlatformContent;
using NomNomzBot.Infrastructure.Content.Widgets;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.Sound;

namespace NomNomzBot.Infrastructure.Widgets;

public class WidgetService : IWidgetService
{
    /// <summary>How long a widget's retired token keeps resolving after rotation (audit B5), so an OBS browser
    /// source that has not yet been re-copied with the new URL does not go blank mid-stream.</summary>
    private static readonly TimeSpan TokenRotationGraceWindow = TimeSpan.FromMinutes(15);

    private readonly IApplicationDbContext _db;
    private readonly string _overlayBaseUrl;
    private readonly IEventBus _eventBus;
    private readonly IWidgetBuildService _buildService;
    private readonly IWidgetSettingsSchemaProvider _settingsSchemas;
    private readonly TimeProvider _timeProvider;
    private readonly IMusicService _musicService;
    private readonly IScriptStorageService _scriptStorage;
    private readonly IPipelineStepReferenceScanner _stepReferences;
    private readonly IOverlayPresenceRegistry _presence;
    private readonly IPlaybackStateReader _playbackState;

    public WidgetService(
        IApplicationDbContext db,
        IConfiguration configuration,
        IEventBus eventBus,
        IWidgetBuildService buildService,
        IWidgetSettingsSchemaProvider settingsSchemas,
        TimeProvider timeProvider,
        IMusicService musicService,
        IScriptStorageService scriptStorage,
        IPipelineStepReferenceScanner stepReferences,
        IOverlayPresenceRegistry presence,
        IPlaybackStateReader playbackState
    )
    {
        _playbackState = playbackState;
        _db = db;
        // The overlay host page is served by this API (OverlayHostController) — the widget URL points
        // at the bot's own base URL unless an operator explicitly fronts overlays elsewhere.
        _overlayBaseUrl =
            configuration["OverlayBaseUrl"]
            ?? configuration["App:BaseUrl"]
            ?? "http://localhost:5080";
        _eventBus = eventBus;
        _buildService = buildService;
        _settingsSchemas = settingsSchemas;
        _timeProvider = timeProvider;
        _musicService = musicService;
        _scriptStorage = scriptStorage;
        _stepReferences = stepReferences;
        _presence = presence;
    }

    public async Task<Result<WidgetDetail>> CreateAsync(
        string broadcasterId,
        CreateWidgetRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (WidgetFrameworkSupport.IsUnsupported(request.Framework))
            return Result.Failure<WidgetDetail>(
                WidgetFrameworkSupport.UnsupportedMessage(request.Framework),
                WidgetFrameworkSupport.UnsupportedCode
            );

        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound<WidgetDetail>(broadcasterId);

        Channel? channel = await _db.Channels.FirstOrDefaultAsync(
            c => c.Id == broadcasterGuid,
            cancellationToken
        );

        if (channel is null)
            return Errors.ChannelNotFound<WidgetDetail>(broadcasterId);

        // Create always produces a self-authored `custom` widget — the only Source create can yield (gallery
        // installs go through InstallFromGalleryAsync).
        Widget widget = new()
        {
            BroadcasterId = broadcasterGuid,
            Name = request.Name,
            Description = request.Description,
            Framework = request.Framework,
            Source = "custom",
            IsEnabled = true,
            EventSubscriptions = request.EventSubscriptions ?? [],
            Settings = ToSettingsStore(request.Settings),
        };

        _db.Widgets.Add(widget);
        await _db.SaveChangesAsync(cancellationToken);
        await PublishConfigChangedAsync(broadcasterGuid, widget.Id, "created", cancellationToken);

        // The widget starts on the starter for its framework, built as version 1, so its address shows something at
        // once. A build that cannot run leaves the widget without a version; the editor then opens on the same starter.
        await SaveProjectAsync(
            broadcasterId,
            widget.Id.ToString(),
            StarterProject(widget.Framework),
            cancellationToken
        );

        return await GetAsync(broadcasterId, widget.Id.ToString(), cancellationToken);
    }

    public async Task<Result<WidgetDetail>> CloneToEditAsync(
        string broadcasterId,
        CloneWidgetRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound<WidgetDetail>(broadcasterId);

        // Exactly one fork source.
        bool hasGallery = request.GalleryItemId.HasValue;
        bool hasInstalled = request.InstalledWidgetId.HasValue;
        if (hasGallery == hasInstalled)
            return Result.Failure<WidgetDetail>(
                "Provide exactly one of galleryItemId or installedWidgetId to clone.",
                "WIDGET_CLONE_SOURCE_INVALID"
            );

        Channel? channel = await _db.Channels.FirstOrDefaultAsync(
            c => c.Id == broadcasterGuid,
            cancellationToken
        );
        if (channel is null)
            return Errors.ChannelNotFound<WidgetDetail>(broadcasterId);

        // Resolve the fork source — a verified gallery item or one of the caller's installed widgets — into the
        // fields the clone copies. A clone is always a fully-detached custom widget: it takes only the source's shape
        // + code, never a link back (GalleryItemId stays null; a gallery item's InstallCount is untouched).
        string forkName;
        string? forkDescription;
        string forkFramework;
        List<string> forkSubscriptions;
        Dictionary<string, object> forkSettings;
        string forkSource;

        if (hasGallery)
        {
            Guid galleryItemId = request.GalleryItemId!.Value;
            WidgetGalleryItem? item = await _db.WidgetGalleryItems.FirstOrDefaultAsync(
                i => i.Id == galleryItemId,
                cancellationToken
            );
            if (item is null)
                return Errors.NotFound<WidgetDetail>("WidgetGalleryItem", galleryItemId.ToString());
            if (item.ReviewStatus != "verified")
                return Result.Failure<WidgetDetail>(
                    "This gallery item is not verified and cannot be cloned.",
                    "WIDGET_GALLERY_ITEM_NOT_VERIFIED"
                );
            if (item.SourceCode is null)
                return Result.Failure<WidgetDetail>(
                    "This gallery item has no source to clone.",
                    "WIDGET_NO_SOURCE"
                );
            forkName = item.Name;
            forkDescription = item.Description;
            forkFramework = item.Framework;
            forkSubscriptions = [.. item.DefaultEventSubscriptions];
            forkSettings = new(item.DefaultSettings);
            forkSource = item.SourceCode;
        }
        else
        {
            Guid sourceWidgetId = request.InstalledWidgetId!.Value;
            Widget? source = await _db.Widgets.FirstOrDefaultAsync(
                w => w.Id == sourceWidgetId && w.BroadcasterId == broadcasterGuid,
                cancellationToken
            );
            if (source is null)
                return Errors.NotFound<WidgetDetail>("Widget", sourceWidgetId.ToString());

            // Copy the LATEST authored source (what the editor shows), then recompile it into the clone.
            WidgetVersion? latest = await _db
                .WidgetVersions.Where(v => v.WidgetId == sourceWidgetId)
                .OrderByDescending(v => v.VersionNumber)
                .FirstOrDefaultAsync(cancellationToken);
            if (latest?.SourceCode is null)
                return Result.Failure<WidgetDetail>(
                    "The widget has no source to clone yet — compile it first.",
                    "WIDGET_NO_SOURCE"
                );
            forkName = source.Name;
            forkDescription = source.Description;
            forkFramework = source.Framework;
            forkSubscriptions = [.. source.EventSubscriptions];
            forkSettings = new(source.Settings);
            forkSource = latest.SourceCode;
        }

        string clonedName = "Copy of " + forkName;
        if (clonedName.Length > 255)
            clonedName = clonedName[..255];

        Widget clone = new()
        {
            BroadcasterId = broadcasterGuid,
            Name = clonedName,
            Description = forkDescription,
            Framework = forkFramework,
            Source = "custom", // a self-authored fork is always custom (=> unverified trust tier), fully detached
            IsEnabled = true,
            EventSubscriptions = forkSubscriptions,
            Settings = forkSettings,
        };
        _db.Widgets.Add(clone);
        await _db.SaveChangesAsync(cancellationToken);
        await PublishConfigChangedAsync(broadcasterGuid, clone.Id, "created", cancellationToken);

        // Compile the copied source so the clone is immediately live + independently editable.
        Result<WidgetVersionDetail> compiled = await CompileAsync(
            broadcasterId,
            clone.Id.ToString(),
            new() { SourceCode = forkSource },
            cancellationToken
        );
        Result<WidgetDetail>? buildFailure = BuildFailureOrNull(
            compiled,
            "The cloned widget failed to compile.",
            "The cloned widget failed to build."
        );
        if (buildFailure is not null)
            return buildFailure;

        return await GetAsync(broadcasterId, clone.Id.ToString(), cancellationToken);
    }

    public async Task<Result<WidgetDetail>> EnsureSystemWidgetAsync(
        string broadcasterId,
        string galleryNaturalKey,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound<WidgetDetail>(broadcasterId);

        // A renamed widget resolves through every key it has had: the canonical row wins when both exist.
        string[] acceptedKeys = [.. WidgetKeyAliases.KeysFor(galleryNaturalKey)];
        List<WidgetGalleryItem> candidates = await _db
            .WidgetGalleryItems.Where(i => acceptedKeys.Contains(i.NaturalKey!))
            .ToListAsync(cancellationToken);
        WidgetGalleryItem? item = candidates
            .OrderBy(i => Array.IndexOf(acceptedKeys, i.NaturalKey))
            .FirstOrDefault();
        if (item is null)
            return Errors.NotFound<WidgetDetail>("WidgetGalleryItem", galleryNaturalKey);

        // Get-or-create (widgets-overlays.md §1.2): a system surface is "provisioned for every channel at
        // channel creation (and on first use if missing)" — this is the "on first use" leg, called from the
        // owner page (e.g. the TTS page) rather than from every channel-creation call site. Already-installed
        // is the common case and must never re-install / re-bump the gallery item's InstallCount.
        Widget? existing = await _db.Widgets.FirstOrDefaultAsync(
            w => w.BroadcasterId == broadcasterGuid && w.GalleryItemId == item.Id,
            cancellationToken
        );
        if (existing is not null)
            return await GetAsync(broadcasterId, existing.Id.ToString(), cancellationToken);

        return await InstallFromGalleryAsync(broadcasterId, item.Id.ToString(), cancellationToken);
    }

    public async Task<Result<WidgetDetail>> FindInstalledAsync(
        string broadcasterId,
        string galleryNaturalKey,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound<WidgetDetail>(broadcasterId);

        string[] acceptedKeys = [.. WidgetKeyAliases.KeysFor(galleryNaturalKey)];
        // A request of a linked channel asks for the config owner's widget, which its tenant filter would hide.
        Widget? installed = await _db
            .Widgets.IgnoreQueryFilters()
            .Include(widget => widget.Channel)
            .Where(widget =>
                widget.BroadcasterId == broadcasterGuid
                && widget.DeletedAt == null
                && widget.GalleryItemId != null
                && _db.WidgetGalleryItems.Any(item =>
                    item.Id == widget.GalleryItemId
                    && item.DeletedAt == null
                    && acceptedKeys.Contains(item.NaturalKey!)
                )
            )
            .FirstOrDefaultAsync(cancellationToken);
        if (installed is null)
            return Errors.NotFound<WidgetDetail>("Widget", galleryNaturalKey);

        return Result.Success(await ToDetailAsync(installed, cancellationToken));
    }

    public async Task<Result<WidgetDetail>> InstallFromGalleryAsync(
        string broadcasterId,
        string galleryItemId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound<WidgetDetail>(broadcasterId);
        if (!Guid.TryParse(galleryItemId, out Guid galleryItemGuid))
            return Errors.NotFound<WidgetDetail>("WidgetGalleryItem", galleryItemId);

        Channel? channel = await _db.Channels.FirstOrDefaultAsync(
            c => c.Id == broadcasterGuid,
            cancellationToken
        );
        if (channel is null)
            return Errors.ChannelNotFound<WidgetDetail>(broadcasterId);

        WidgetGalleryItem? item = await _db.WidgetGalleryItems.FirstOrDefaultAsync(
            i => i.Id == galleryItemGuid,
            cancellationToken
        );
        if (item is null)
            return Errors.NotFound<WidgetDetail>("WidgetGalleryItem", galleryItemId);

        // Only a verified item installs. (On SaaS an item must also be AvailableInSaaS — first-party items always
        // are; the SaaS-availability gate lands with the community-submission slice + the deployment-profile check.)
        if (item.ReviewStatus != "verified")
            return Result.Failure<WidgetDetail>(
                "This gallery item is not verified and cannot be installed.",
                "WIDGET_GALLERY_ITEM_NOT_VERIFIED"
            );
        if (item.SourceCode is null)
            return Result.Failure<WidgetDetail>(
                "This gallery item has no source to install.",
                "WIDGET_NO_SOURCE"
            );

        // The installed widget's Source drives its (derived, never-stored) trust tier: a first-party item installs as
        // first_party, a verified-community item as verified_gallery. GalleryItemId links it back to the catalogue.
        string source = item.TrustTier == "first_party" ? "first_party" : "verified_gallery";

        Widget widget = new()
        {
            BroadcasterId = broadcasterGuid,
            Name = item.Name,
            Description = item.Description,
            Framework = item.Framework,
            Source = source,
            GalleryItemId = item.Id,
            InstalledSourceRevision = item.SourceRevision,
            IsEnabled = true,
            EventSubscriptions = [.. item.DefaultEventSubscriptions],
            Settings = new(item.DefaultSettings),
        };
        await StampPlatformSourceAsync(widget, item, cancellationToken);
        _db.Widgets.Add(widget);
        await _db.SaveChangesAsync(cancellationToken);
        await PublishConfigChangedAsync(broadcasterGuid, widget.Id, "created", cancellationToken);

        // Compile the shipped source into the first version so the install is immediately live.
        Result<WidgetVersionDetail> compiled = await CompileCatalogueSourceAsync(
            broadcasterId,
            widget,
            item.SourceCode,
            cancellationToken
        );
        Result<WidgetDetail>? buildFailure = BuildFailureOrNull(
            compiled,
            "The installed widget failed to compile.",
            "The installed widget failed to build."
        );
        if (buildFailure is not null)
            return buildFailure;

        // Atomic increment on the shared gallery row (SET InstallCount = InstallCount + 1 evaluated at
        // write time), not the prior in-memory `item.InstallCount += 1` + SaveChanges — concurrent
        // installs of the same gallery item (by different channels) were silently losing counts under
        // that read-modify-write. Mirrors S004's ExecuteUpdateAsync mechanism.
        Guid installedGalleryItemId = item.Id;
        await _db
            .WidgetGalleryItems.Where(i => i.Id == installedGalleryItemId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(i => i.InstallCount, i => i.InstallCount + 1),
                cancellationToken
            );

        return await GetAsync(broadcasterId, widget.Id.ToString(), cancellationToken);
    }

    public async Task<Result<WidgetDetail>> UpdateFromGalleryAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !Guid.TryParse(broadcasterId, out Guid broadcasterGuid)
            || !Guid.TryParse(widgetId, out Guid widgetGuid)
        )
            return Errors.NotFound<WidgetDetail>("Widget", widgetId);

        Widget? widget = await _db.Widgets.FirstOrDefaultAsync(
            w => w.Id == widgetGuid && w.BroadcasterId == broadcasterGuid,
            cancellationToken
        );
        if (widget is null)
            return Errors.NotFound<WidgetDetail>("Widget", widgetId);
        if (widget.GalleryItemId is null)
            return Result.Failure<WidgetDetail>(
                "This widget was not installed from the gallery and has nothing to update from.",
                "WIDGET_NOT_GALLERY_LINKED"
            );

        WidgetGalleryItem? item = await _db.WidgetGalleryItems.FirstOrDefaultAsync(
            i => i.Id == widget.GalleryItemId.Value,
            cancellationToken
        );
        if (item is null)
            return Errors.NotFound<WidgetDetail>(
                "WidgetGalleryItem",
                widget.GalleryItemId.Value.ToString()
            );
        if (item.SourceCode is null)
            return Result.Failure<WidgetDetail>(
                "This gallery item has no source to update from.",
                "WIDGET_NO_SOURCE"
            );

        // Compile-on-save with the gallery's current source, exactly like an authored save — a new WidgetVersion,
        // never an edit to the streamer's history. This is also the "Reset to system default" action: a channel's
        // own edited versions stay in the history (rollback reaches them), and the new version becomes the
        // catalogue baseline again. Settings/subscriptions the streamer has since customized are left untouched;
        // only the source (and the revision it is pinned to) moves.
        Result<WidgetVersionDetail> compiled = await CompileCatalogueSourceAsync(
            broadcasterId,
            widget,
            item.SourceCode,
            cancellationToken
        );
        // The failed version is kept (append-only history), but the overlay still serves the previous code — say
        // so instead of reporting a reset/update that did not reach the live overlay.
        Result<WidgetDetail>? buildFailure = BuildFailureOrNull(
            compiled,
            "The updated widget failed to compile.",
            "The catalogue source failed to build; the overlay keeps its current code."
        );
        if (buildFailure is not null)
            return buildFailure;

        widget.InstalledSourceRevision = item.SourceRevision;
        await _db.SaveChangesAsync(cancellationToken);

        return await GetAsync(broadcasterId, widgetId, cancellationToken);
    }

    public async Task<Result<WidgetDetail>> UpdateAsync(
        string broadcasterId,
        string widgetId,
        UpdateWidgetRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !Guid.TryParse(broadcasterId, out Guid broadcasterGuid)
            || !Guid.TryParse(widgetId, out Guid widgetGuid)
        )
            return Errors.NotFound<WidgetDetail>("Widget", widgetId);

        Widget? widget = await _db
            .Widgets.Include(w => w.Channel)
            .FirstOrDefaultAsync(
                w => w.Id == widgetGuid && w.BroadcasterId == broadcasterGuid,
                cancellationToken
            );

        if (widget is null)
            return Errors.NotFound<WidgetDetail>("Widget", widgetId);

        if (request.Name is not null)
        {
            Result<string> renamed = NameRules.Normalize(request.Name, 200);
            if (renamed.IsFailure)
                return renamed.ToTyped<WidgetDetail>();
            widget.Name = renamed.Value;
        }
        if (request.Description is not null)
            widget.Description = request.Description;
        bool wasEnabled = widget.IsEnabled;
        if (request.IsEnabled.HasValue)
            widget.IsEnabled = request.IsEnabled.Value;
        if (request.EventSubscriptions is not null)
            widget.EventSubscriptions = request.EventSubscriptions;
        if (request.Settings is not null)
        {
            widget.Settings = ToSettingsStore(request.Settings);
            await SubscribeChosenSourceAsync(widget, cancellationToken);
        }

        await _db.SaveChangesAsync(cancellationToken);
        await PublishConfigChangedAsync(broadcasterGuid, widget.Id, "updated", cancellationToken);
        // An open overlay has to leave or come back without anyone touching the browser source.
        if (widget.IsEnabled != wasEnabled)
            await _eventBus.PublishAsync(
                new WidgetEnabledChangedEvent
                {
                    BroadcasterId = broadcasterGuid,
                    WidgetId = widget.Id,
                },
                cancellationToken
            );
        // An open overlay read its settings once, at page load; without this push it keeps acting on the
        // old ones until someone reloads the browser source (live 2026-10-01).
        if (request.Settings is not null)
            await _eventBus.PublishAsync(
                new WidgetSettingsChangedEvent
                {
                    BroadcasterId = broadcasterGuid,
                    WidgetId = widget.Id,
                    Settings = await EffectiveSettingsAsync(widget, cancellationToken),
                },
                cancellationToken
            );

        return Result.Success(await ToDetailAsync(widget, cancellationToken));
    }

    public async Task<Result> DeleteAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !Guid.TryParse(broadcasterId, out Guid broadcasterGuid)
            || !Guid.TryParse(widgetId, out Guid widgetGuid)
        )
            return Result.Failure($"Widget '{widgetId}' was not found.", "NOT_FOUND");

        Widget? widget = await _db.Widgets.FirstOrDefaultAsync(
            w => w.Id == widgetGuid && w.BroadcasterId == broadcasterGuid,
            cancellationToken
        );

        if (widget is null)
            return Result.Failure($"Widget '{widgetId}' was not found.", "NOT_FOUND");

        _db.Widgets.Remove(widget);
        await _db.SaveChangesAsync(cancellationToken);
        await PublishConfigChangedAsync(broadcasterGuid, widget.Id, "deleted", cancellationToken);

        return Result.Success();
    }

    /// <summary>
    /// Counts what breaks if this widget goes: its stored versions follow a real FK (<c>WidgetVersion.WidgetId</c>),
    /// but pipeline steps name it only inside <c>PipelineStep.ConfigJson</c>, so those are scanned rather than joined.
    /// </summary>
    public async Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !Guid.TryParse(broadcasterId, out Guid broadcasterGuid)
            || !Guid.TryParse(widgetId, out Guid widgetGuid)
        )
            return Result<BlastRadiusDto>.Failure(
                $"Widget '{widgetId}' was not found.",
                "NOT_FOUND"
            );

        Widget? widget = await _db.Widgets.FirstOrDefaultAsync(
            w => w.Id == widgetGuid && w.BroadcasterId == broadcasterGuid,
            cancellationToken
        );
        if (widget is null)
            return Result<BlastRadiusDto>.Failure(
                $"Widget '{widgetId}' was not found.",
                "NOT_FOUND"
            );

        int versionCount = await _db.WidgetVersions.CountAsync(
            v => v.BroadcasterId == broadcasterGuid && v.WidgetId == widgetGuid,
            cancellationToken
        );

        Result<PipelineStepReferenceScan> scan = await _stepReferences.ScanAsync(
            broadcasterGuid,
            ["widget_id", "widget"],
            [widgetGuid.ToString()],
            ct: cancellationToken
        );
        if (scan.IsFailure)
            return Result<BlastRadiusDto>.Failure(
                scan.ErrorMessage ?? "The reference scan failed.",
                scan.ErrorCode ?? "SCAN_FAILED"
            );

        List<BlastRadiusCategoryDto> categories = [];
        if (versionCount > 0)
            categories.Add(new(BlastRadiusCategoryKeys.WidgetVersions, versionCount, []));
        if (scan.Value.MatchCount > 0)
            categories.Add(
                new(
                    BlastRadiusCategoryKeys.PipelineSteps,
                    scan.Value.MatchCount,
                    scan.Value.PipelineNames
                )
            );

        return Result<BlastRadiusDto>.Success(new(categories, scan.Value.IsMinimum));
    }

    public async Task<Result<PagedList<WidgetDetail>>> ListAsync(
        string broadcasterId,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Result.Success(
                new PagedList<WidgetDetail>([], pagination.Page, pagination.PageSize, 0)
            );

        IQueryable<Widget> query = _db
            .Widgets.Include(w => w.Channel)
            .Where(w => w.BroadcasterId == broadcasterGuid);

        int total = await query.CountAsync(cancellationToken);

        List<Widget> widgets = await query
            .OrderBy(w => w.Name)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(cancellationToken);

        List<Guid> linkedGalleryItemIds =
        [
            .. widgets
                .Where(w => w.GalleryItemId is not null)
                .Select(w => w.GalleryItemId!.Value)
                .Distinct(),
        ];
        Dictionary<Guid, int> galleryRevisions = await _db
            .WidgetGalleryItems.Where(i => linkedGalleryItemIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, i => i.SourceRevision, cancellationToken);
        Dictionary<Guid, string?> galleryNaturalKeys = await _db
            .WidgetGalleryItems.Where(i => linkedGalleryItemIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, i => i.NaturalKey, cancellationToken);

        List<Guid> pageWidgetIds = [.. widgets.Select(w => w.Id)];
        Dictionary<Guid, int> latestVersionNumbers = await _db
            .WidgetVersions.Where(v => pageWidgetIds.Contains(v.WidgetId))
            .GroupBy(v => v.WidgetId)
            .Select(g => new { WidgetId = g.Key, Latest = g.Max(v => v.VersionNumber) })
            .ToDictionaryAsync(x => x.WidgetId, x => x.Latest, cancellationToken);

        Dictionary<Guid, ObsBrowserSource> canvases = await CanvasesAsync(
            widgets,
            cancellationToken
        );

        List<WidgetDetail> items =
        [
            .. widgets.Select(w =>
                ToDetail(
                    w,
                    w.GalleryItemId is { } gid && galleryRevisions.TryGetValue(gid, out int rev)
                        ? rev
                        : null,
                    latestVersionNumbers.TryGetValue(w.Id, out int latest) ? latest : null,
                    w.GalleryItemId is { } linkedId
                    && galleryNaturalKeys.TryGetValue(linkedId, out string? naturalKey)
                        ? naturalKey
                        : null,
                    canvases.GetValueOrDefault(w.Id)
                )
            ),
        ];

        return Result.Success(
            new PagedList<WidgetDetail>(items, pagination.Page, pagination.PageSize, total)
        );
    }

    public async Task<Result<WidgetDetail>> GetAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !Guid.TryParse(broadcasterId, out Guid broadcasterGuid)
            || !Guid.TryParse(widgetId, out Guid widgetGuid)
        )
            return Errors.NotFound<WidgetDetail>("Widget", widgetId);

        Widget? widget = await _db
            .Widgets.Include(w => w.Channel)
            .FirstOrDefaultAsync(
                w => w.Id == widgetGuid && w.BroadcasterId == broadcasterGuid,
                cancellationToken
            );

        if (widget is null)
            return Errors.NotFound<WidgetDetail>("Widget", widgetId);

        return Result.Success(await ToDetailAsync(widget, cancellationToken));
    }

    public Task<Result<WidgetSettingsSchema>> GetSettingsSchemaAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    ) => SettingsSchemaAsync(broadcasterId, widgetId, null, cancellationToken);

    public Task<Result<WidgetSettingsSchema>> GetDraftSettingsSchemaAsync(
        string broadcasterId,
        string widgetId,
        IReadOnlyDictionary<string, string> files,
        CancellationToken cancellationToken = default
    ) => SettingsSchemaAsync(broadcasterId, widgetId, files, cancellationToken);

    // The form of the saved code, or of the files in the editor when they are given.
    private async Task<Result<WidgetSettingsSchema>> SettingsSchemaAsync(
        string broadcasterId,
        string widgetId,
        IReadOnlyDictionary<string, string>? draft,
        CancellationToken cancellationToken
    )
    {
        if (
            !Guid.TryParse(broadcasterId, out Guid broadcasterGuid)
            || !Guid.TryParse(widgetId, out Guid widgetGuid)
        )
            return Errors.NotFound<WidgetSettingsSchema>("Widget", widgetId);

        Widget? widget = await _db.Widgets.FirstOrDefaultAsync(
            w => w.Id == widgetGuid && w.BroadcasterId == broadcasterGuid,
            cancellationToken
        );
        if (widget is null)
            return Errors.NotFound<WidgetSettingsSchema>("Widget", widgetId);

        // A first-party widget is installed from a gallery item whose NaturalKey IS its widget key (alerts,
        // chat_box, …); that key selects the authored schema. A self-authored `custom` widget carries no gallery
        // link (and no first-party key); its schema, if any, comes from the settings.json in its project.
        string? naturalKey = widget.GalleryItemId switch
        {
            { } galleryItemId => await _db
                .WidgetGalleryItems.Where(item => item.Id == galleryItemId)
                .Select(item => item.NaturalKey)
                .FirstOrDefaultAsync(cancellationToken),
            _ => null,
        };

        WidgetSettingsSchema? schema = (naturalKey is not null) switch
        {
            true => _settingsSchemas.GetByKey(naturalKey),
            false => null,
        };
        CustomWidgetSettingsDeclaration.ProjectSettings? declared = (draft is null) switch
        {
            true => await ReadDeclaredSettingsAsync(widget, cancellationToken),
            false => await CustomWidgetSettingsDeclaration.ReadProjectAsync(
                draft,
                _buildService,
                cancellationToken
            ),
        };
        // Half-typed code says what is wrong, so the editor keeps the form it shows.
        if (schema is null || (draft is not null && declared is { Fields.IsFailure: true }))
            return DeclaredSchema(widget, declared?.Fields);

        // A system widget whose code declares settings shows them too: the code wins per key, a new key is added
        // after the catalogue fields, and a setting removed from the code is gone. No declaration, or one that does
        // not parse, keeps the catalogue form.
        return Result.Success(
            (declared is { Fields.IsSuccess: true }) switch
            {
                true => Merge(
                    schema,
                    declared.Fields.Value,
                    RemovedSettings(schema.WidgetKey, declared)
                ),
                false => schema,
            }
        );
    }

    // The settings the shipped widget has and the author took out of the code of this copy. An older copy never had
    // the theme and layout settings in its code, so there they are not taken out.
    private static HashSet<string> RemovedSettings(
        string? widgetKey,
        CustomWidgetSettingsDeclaration.ProjectSettings? declared
    )
    {
        if (
            declared is not { IsWholeForm: true, Fields.IsSuccess: true }
            || FirstPartyWidgetCatalogue.Find(widgetKey) is not { } shipped
        )
            return [];

        bool isOlder = declared.Fields.Value.Any(FirstPartyWidgetWords.IsWordless);
        return
        [
            .. FirstPartyWidgetSettings
                .FieldsOf(shipped.Key)
                .Select(f => f.Key)
                .Where(key => !isOlder || !FirstPartyWidgetWords.IsShared(key))
                .Except(declared.Fields.Value.Select(f => f.Key)),
        ];
    }

    private static WidgetSettingsSchema Merge(
        WidgetSettingsSchema catalogue,
        IReadOnlyList<WidgetSettingsField> declared,
        HashSet<string> removed
    )
    {
        Dictionary<string, WidgetSettingsField> byKey = declared.ToDictionary(f => f.Key);
        Dictionary<string, WidgetSettingsField> shipped = FirstPartyWidgetSettings
            .FieldsOf(catalogue.WidgetKey)
            .ToDictionary(f => f.Key);
        List<WidgetSettingsField> fields =
        [
            .. catalogue
                .Fields.Where(f => !removed.Contains(f.Key))
                .Select(f =>
                    byKey.TryGetValue(f.Key, out WidgetSettingsField? installed) switch
                    {
                        true => FirstPartyWidgetWords.Installed(
                            f,
                            shipped.GetValueOrDefault(f.Key),
                            installed
                        ),
                        false => f,
                    }
                ),
            .. declared.Where(f => catalogue.Fields.All(c => c.Key != f.Key)),
        ];
        return catalogue with { Fields = fields };
    }

    // What the active version's stored files declare; null with no active version or no declaration.
    private async Task<CustomWidgetSettingsDeclaration.ProjectSettings?> ReadDeclaredSettingsAsync(
        Widget widget,
        CancellationToken cancellationToken
    )
    {
        string? filesJson = widget.ActiveVersionId switch
        {
            { } versionId => await _db
                .WidgetVersions.Where(v => v.Id == versionId)
                .Select(v => v.FilesJson)
                .FirstOrDefaultAsync(cancellationToken),
            _ => null,
        };
        Dictionary<string, string>? files = ProjectJson.DeserializeFiles(filesJson);
        return (files is null) switch
        {
            true => null,
            false => await CustomWidgetSettingsDeclaration.ReadProjectAsync(
                files,
                _buildService,
                cancellationToken
            ),
        };
    }

    // The form of a custom widget is what its project declares; without one the answer is WIDGET_NO_SETTINGS_SCHEMA.
    private static Result<WidgetSettingsSchema> DeclaredSchema(
        Widget widget,
        Result<IReadOnlyList<WidgetSettingsField>>? fields
    )
    {
        if (fields is null)
            return Result.Failure<WidgetSettingsSchema>(
                "This widget has no settings yet. Add them in its code with NomNomz.defineSettings({ ... }).",
                "WIDGET_NO_SETTINGS_SCHEMA"
            );

        if (fields.IsFailure)
            return Result.Failure<WidgetSettingsSchema>(fields.ErrorMessage, fields.ErrorCode);

        return Result.Success(
            new WidgetSettingsSchema("custom", widget.Name, fields.Value, widget.EventSubscriptions)
        );
    }

    public async Task<Result<Dictionary<string, object>>> GetEffectiveSettingsAsync(
        Guid broadcasterId,
        Guid widgetId,
        CancellationToken cancellationToken = default
    )
    {
        Widget? widget = await _db
            .Widgets.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(
                w => w.Id == widgetId && w.BroadcasterId == broadcasterId && w.DeletedAt == null,
                cancellationToken
            );
        return (widget is null) switch
        {
            true => Errors.NotFound<Dictionary<string, object>>("Widget", widgetId.ToString()),
            false => Result.Success(await EffectiveSettingsAsync(widget, cancellationToken)),
        };
    }

    // The current version's stored files carry the settings.json declaration (same lookup as
    // ReadDeclaredSettingsAsync); a widget with no active version has no declaration.
    private async Task<Dictionary<string, object>> EffectiveSettingsAsync(
        Widget widget,
        CancellationToken cancellationToken
    )
    {
        string? filesJson = widget.ActiveVersionId switch
        {
            { } versionId => await _db
                .WidgetVersions.IgnoreQueryFilters()
                .Where(v => v.Id == versionId)
                .Select(v => v.FilesJson)
                .FirstOrDefaultAsync(cancellationToken),
            _ => null,
        };
        (int Revision, string? NaturalKey)? gallery = await GetGalleryLinkAsync(
            widget.GalleryItemId,
            cancellationToken
        );
        Dictionary<string, object> effective = await WithDeclaredDefaultsAsync(
            widget,
            gallery?.NaturalKey,
            filesJson,
            cancellationToken
        );
        FirstPartyWidgetCatalogue.KeepPlace(gallery?.NaturalKey, widget.Settings, effective);

        // The size the overlay is drawn for on a 1080p canvas; the OBS resize reads it, the page does not.
        ObsBrowserSource? canvas = WidgetCanvasDeclaration.FromStored(filesJson);
        if (ObsSetupFor(gallery?.NaturalKey, widget.Settings, canvas) is { } design)
        {
            effective[FirstPartyWidgetCatalogue.DesignWidthSettingKey] = design.Width;
            effective[FirstPartyWidgetCatalogue.DesignHeightSettingKey] = design.Height;
        }
        if (
            FirstPartyWidgetCatalogue.Find(gallery?.NaturalKey) is { } definition
            && FirstPartyWidgetObsSizing.KeepsSourceWidth(definition, widget.Settings)
        )
            effective[FirstPartyWidgetCatalogue.KeepSourceWidthSettingKey] = true;
        return effective;
    }

    // Declared defaults first, saved values on top. An absent or invalid settings.json declares nothing, so the
    // saved bag passes through unchanged (an invalid declaration is already reported by the schema endpoint).
    private async Task<Dictionary<string, object>> WithDeclaredDefaultsAsync(
        Widget widget,
        string? widgetKey,
        string? filesJson,
        CancellationToken cancellationToken
    )
    {
        Dictionary<string, object> effective = [];
        Dictionary<string, string>? files = ProjectJson.DeserializeFiles(filesJson);
        CustomWidgetSettingsDeclaration.ProjectSettings? declared = (files is null) switch
        {
            true => null,
            false => await CustomWidgetSettingsDeclaration.ReadProjectAsync(
                files,
                _buildService,
                cancellationToken
            ),
        };
        if (declared is { Fields.IsSuccess: true })
            foreach (WidgetSettingsField field in declared.Fields.Value)
                if (field.Default is not null)
                    effective[field.Key] = field.Default;

        // The saved value of a removed setting stays stored, so it is back when the author puts the setting back.
        HashSet<string> removed = RemovedSettings(widgetKey, declared);
        foreach (KeyValuePair<string, object> entry in widget.Settings)
            if (!removed.Contains(entry.Key))
                effective[entry.Key] = entry.Value;

        // The channel's theme color for all overlays; a channel with none gets no such setting, so the overlay
        // falls back to the theme's own color (the page resolves: own color, then this, then the theme's).
        string? globalAccent = await GlobalAccentColorAsync(
            widget.BroadcasterId,
            cancellationToken
        );
        if (globalAccent is not null)
            effective[IOverlayThemeColorService.SettingKey] = globalAccent;

        // Only a widget that plays its own sounds reads the channel's volume; the audio page scales the rest.
        if (filesJson?.Contains(IChannelAudioMixService.MasterVolumeSettingKey) == true)
        {
            ChannelAudioMixDto mix = await ChannelAudioMixService.ReadAsync(
                _db,
                widget.BroadcasterId,
                cancellationToken
            );
            if (mix.EffectiveMasterVolume < AudioMixDefaults.MaxVolume)
                effective[IChannelAudioMixService.MasterVolumeSettingKey] =
                    mix.EffectiveMasterVolume;
        }
        return effective;
    }

    public async Task<
        IReadOnlyDictionary<Guid, Dictionary<string, object>>
    > GetChannelVolumeWidgetSettingsAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        List<Widget> widgets = await _db
            .Widgets.AsNoTracking()
            .Where(w =>
                w.BroadcasterId == broadcasterId
                && w.IsEnabled
                && _db.WidgetVersions.Any(v =>
                    v.Id == w.ActiveVersionId
                    && v.FilesJson != null
                    && v.FilesJson.Contains(IChannelAudioMixService.MasterVolumeSettingKey)
                )
            )
            .ToListAsync(cancellationToken);

        return await EffectiveSettingsByIdAsync(widgets, cancellationToken);
    }

    public async Task<
        IReadOnlyDictionary<Guid, Dictionary<string, object>>
    > GetChannelColorWidgetSettingsAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        List<Widget> widgets = await _db
            .Widgets.AsNoTracking()
            .Where(widget => widget.BroadcasterId == broadcasterId && widget.IsEnabled)
            .ToListAsync(cancellationToken);
        return await EffectiveSettingsByIdAsync(widgets, cancellationToken);
    }

    private async Task<Dictionary<Guid, Dictionary<string, object>>> EffectiveSettingsByIdAsync(
        List<Widget> widgets,
        CancellationToken cancellationToken
    )
    {
        Dictionary<Guid, Dictionary<string, object>> settings = [];
        foreach (Widget widget in widgets)
            settings[widget.Id] = await EffectiveSettingsAsync(widget, cancellationToken);
        return settings;
    }

    private async Task<string?> GlobalAccentColorAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        string? color = await _db
            .Configurations.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(c =>
                c.BroadcasterId == broadcasterId && c.Key == IOverlayThemeColorService.ConfigKey
            )
            .Select(c => c.Value)
            .FirstOrDefaultAsync(cancellationToken);
        return string.IsNullOrWhiteSpace(color) ? null : color.Trim();
    }

    public async Task<Result<WidgetVersionDetail>> CompileAsync(
        string broadcasterId,
        string widgetId,
        CompileWidgetRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !Guid.TryParse(broadcasterId, out Guid broadcasterGuid)
            || !Guid.TryParse(widgetId, out Guid widgetGuid)
        )
            return Errors.NotFound<WidgetVersionDetail>("Widget", widgetId);

        Widget? widget = await _db.Widgets.FirstOrDefaultAsync(
            w => w.Id == widgetGuid && w.BroadcasterId == broadcasterGuid,
            cancellationToken
        );

        if (widget is null)
            return Errors.NotFound<WidgetVersionDetail>("Widget", widgetId);

        // Append the next version (append-only: corrections are new versions, never edits). A failed build is a
        // persisted `error` row, so the history is a complete, tamper-evident record of every save.
        int nextNumber =
            await _db
                .WidgetVersions.Where(v => v.WidgetId == widget.Id)
                .Select(v => (int?)v.VersionNumber)
                .MaxAsync(cancellationToken)
            ?? 0;
        nextNumber += 1;

        // Wrap the authored source into a one-file project (dev-platform.md §4.2) — single-file authoring stays a
        // FilesJson with one entry — and persist the file set + manifest alongside the legacy SourceCode. The build
        // now consumes the project (multi-file capable), so a later editor can save extra files without a shape change.
        (Dictionary<string, string> files, ProjectManifest manifest) = ProjectScaffold.SingleFile(
            "widget",
            widget.Framework,
            request.SourceCode
        );

        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
        WidgetVersion version = new()
        {
            WidgetId = widget.Id,
            BroadcasterId = broadcasterGuid,
            VersionNumber = nextNumber,
            SourceCode = request.SourceCode,
            FilesJson = ProjectJson.SerializeFiles(files),
            ManifestJson = ProjectJson.SerializeManifest(manifest),
            BuildStatus = "pending",
            CreatedAt = now,
        };
        _db.WidgetVersions.Add(version);

        Result<IReadOnlyDictionary<string, string>> buildFiles = await WithLibrariesAsync(
            broadcasterGuid,
            widget.Framework,
            files,
            cancellationToken
        );
        Result<WidgetBuildOutput> build = buildFiles.IsSuccess switch
        {
            true => await _buildService.BuildAsync(
                new(manifest, buildFiles.Value),
                cancellationToken
            ),
            false => Result.Failure<WidgetBuildOutput>(
                buildFiles.ErrorMessage,
                buildFiles.ErrorCode,
                errorData: buildFiles.ErrorData
            ),
        };

        if (build.IsSuccess)
        {
            version.BuildStatus = "success";
            version.CompiledBundle = build.Value.CompiledBundle;
            version.ContentHash = build.Value.ContentHash;
            version.BuildLog = build.Value.BuildLog;
            version.CompiledAt = now;
            widget.ActiveVersionId = version.Id;
            widget.EventSubscriptions = WidgetEventSubscriptions.Including(
                widget.EventSubscriptions,
                build.Value.CompiledBundle
            );
            await _db.SaveChangesAsync(cancellationToken);

            await _eventBus.PublishAsync(
                new WidgetBuildSucceededEvent
                {
                    BroadcasterId = broadcasterGuid,
                    WidgetId = widget.Id,
                    VersionId = version.Id,
                    VersionNumber = version.VersionNumber,
                    ContentHash = build.Value.ContentHash,
                },
                cancellationToken
            );
        }
        else
        {
            version.BuildStatus = "error";
            version.BuildError = build.ErrorMessage;
            version.BuildLog = build.ErrorMessage;
            await _db.SaveChangesAsync(cancellationToken);

            await _eventBus.PublishAsync(
                new WidgetBuildFailedEvent
                {
                    BroadcasterId = broadcasterGuid,
                    WidgetId = widget.Id,
                    VersionId = version.Id,
                    VersionNumber = version.VersionNumber,
                    BuildError = build.ErrorMessage ?? "The widget build failed.",
                },
                cancellationToken
            );
        }

        return Result.Success(ToVersionDetail(version));
    }

    public async Task<Result<ProjectDto>> GetProjectAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !Guid.TryParse(broadcasterId, out Guid broadcasterGuid)
            || !Guid.TryParse(widgetId, out Guid widgetGuid)
        )
            return Errors.NotFound<ProjectDto>("Widget", widgetId);

        Widget? widget = await _db.Widgets.FirstOrDefaultAsync(
            w => w.Id == widgetGuid && w.BroadcasterId == broadcasterGuid,
            cancellationToken
        );
        if (widget is null)
            return Errors.NotFound<ProjectDto>("Widget", widgetId);

        // The editor opens the LATEST authored version (what "compile-on-save" last wrote, success or not), so the
        // author resumes from their most recent save rather than the currently-live one.
        WidgetVersion? latest = await _db
            .WidgetVersions.Where(v => v.WidgetId == widgetGuid)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken);
        // A widget with no saved version opens on the starter for its framework. Nothing is stored until the first save.
        if (latest is null)
            return Result.Success(StarterProject(widget.Framework));

        return Result.Success(ToProjectDto(latest, widget.Framework));
    }

    public async Task<Result<WidgetVersionDetail>> SaveProjectAsync(
        string broadcasterId,
        string widgetId,
        ProjectDto project,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !Guid.TryParse(broadcasterId, out Guid broadcasterGuid)
            || !Guid.TryParse(widgetId, out Guid widgetGuid)
        )
            return Errors.NotFound<WidgetVersionDetail>("Widget", widgetId);

        Widget? widget = await _db.Widgets.FirstOrDefaultAsync(
            w => w.Id == widgetGuid && w.BroadcasterId == broadcasterGuid,
            cancellationToken
        );
        if (widget is null)
            return Errors.NotFound<WidgetVersionDetail>("Widget", widgetId);

        Result<IReadOnlyList<WidgetSettingsField>>? declared =
            await CustomWidgetSettingsDeclaration.FromProjectAsync(
                project.Files,
                _buildService,
                cancellationToken
            );
        if (declared is { IsFailure: true })
            return Result.Failure<WidgetVersionDetail>(
                declared.ErrorMessage,
                declared.ErrorCode,
                errorData: declared.ErrorData
            );

        Result<ObsBrowserSource?> canvas = WidgetCanvasDeclaration.Read(project.Files);
        if (canvas.IsFailure)
            return Result.Failure<WidgetVersionDetail>(
                canvas.ErrorMessage,
                canvas.ErrorCode,
                errorData: canvas.ErrorData
            );

        Result samples = WidgetEventSampleFiles.Validate(project.Files);
        if (samples.IsFailure)
            return Result.Failure<WidgetVersionDetail>(samples.ErrorMessage, samples.ErrorCode);

        ProjectManifest manifest = project.Manifest.ToManifest();

        // The trust boundary (dev-platform.md §4.2): re-build the submitted project server-side rather than trust any
        // client bundle. BuildAsync runs the entry-exists, path-traversal, and dependency-allowlist guards (phase 3)
        // AND the bundler — one call covers validation + compile. A failure means NOTHING is persisted (append-only
        // history stays a record of real saves, not rejected attempts), and the reason is surfaced to the editor.
        Result<IReadOnlyDictionary<string, string>> buildFiles = await WithLibrariesAsync(
            broadcasterGuid,
            manifest.Framework,
            project.Files,
            cancellationToken
        );
        if (buildFiles.IsFailure)
            return Result.Failure<WidgetVersionDetail>(
                buildFiles.ErrorMessage,
                buildFiles.ErrorCode,
                errorData: buildFiles.ErrorData
            );

        Result<WidgetBuildOutput> build = await _buildService.BuildAsync(
            new(manifest, buildFiles.Value),
            cancellationToken
        );
        if (build.IsFailure)
            return Result.Failure<WidgetVersionDetail>(
                build.ErrorMessage ?? "The widget project failed to build.",
                MapProjectBuildFailureCode(build.ErrorCode),
                errorData: build.ErrorData
            );

        int nextNumber =
            await _db
                .WidgetVersions.Where(v => v.WidgetId == widget.Id)
                .Select(v => (int?)v.VersionNumber)
                .MaxAsync(cancellationToken)
            ?? 0;
        nextNumber += 1;

        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
        WidgetVersion version = new()
        {
            WidgetId = widget.Id,
            BroadcasterId = broadcasterGuid,
            VersionNumber = nextNumber,
            // The legacy single-source column keeps the entry file's content so consumers that read SourceCode still work.
            SourceCode = project.Files[manifest.Entry],
            FilesJson = ProjectJson.SerializeFiles(project.Files),
            ManifestJson = ProjectJson.SerializeManifest(manifest),
            BuildStatus = "success",
            CompiledBundle = build.Value.CompiledBundle,
            ContentHash = build.Value.ContentHash,
            BuildLog = build.Value.BuildLog,
            CompiledAt = now,
            CreatedAt = now,
        };
        _db.WidgetVersions.Add(version);

        // Keep the widget's declared framework in lock-step with the saved manifest so the two never drift.
        widget.Framework = manifest.Framework;
        widget.ActiveVersionId = version.Id;
        widget.EventSubscriptions = WidgetEventSubscriptions.Including(
            widget.EventSubscriptions,
            build.Value.CompiledBundle
        );
        await _db.SaveChangesAsync(cancellationToken);

        await _eventBus.PublishAsync(
            new WidgetBuildSucceededEvent
            {
                BroadcasterId = broadcasterGuid,
                WidgetId = widget.Id,
                VersionId = version.Id,
                VersionNumber = version.VersionNumber,
                ContentHash = build.Value.ContentHash,
            },
            cancellationToken
        );
        await PublishConfigChangedAsync(broadcasterGuid, widget.Id, "updated", cancellationToken);
        await PublishCanvasAsync(widget, version.FilesJson, cancellationToken);

        return Result.Success(ToVersionDetail(version));
    }

    public async Task<Result<PagedList<WidgetVersionSummary>>> ListVersionsAsync(
        string broadcasterId,
        string widgetId,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !Guid.TryParse(broadcasterId, out Guid broadcasterGuid)
            || !Guid.TryParse(widgetId, out Guid widgetGuid)
        )
            return Errors.NotFound<PagedList<WidgetVersionSummary>>("Widget", widgetId);

        bool owned = await _db.Widgets.AnyAsync(
            w => w.Id == widgetGuid && w.BroadcasterId == broadcasterGuid,
            cancellationToken
        );
        if (!owned)
            return Errors.NotFound<PagedList<WidgetVersionSummary>>("Widget", widgetId);

        IQueryable<WidgetVersion> query = _db.WidgetVersions.Where(v => v.WidgetId == widgetGuid);
        int total = await query.CountAsync(cancellationToken);

        List<WidgetVersion> versions = await query
            .OrderByDescending(v => v.VersionNumber)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(cancellationToken);

        List<WidgetVersionSummary> items = [.. versions.Select(ToVersionSummary)];
        return Result.Success(
            new PagedList<WidgetVersionSummary>(items, pagination.Page, pagination.PageSize, total)
        );
    }

    public async Task<Result<WidgetVersionDetail>> GetVersionAsync(
        string broadcasterId,
        string widgetId,
        string versionId,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !Guid.TryParse(broadcasterId, out Guid broadcasterGuid)
            || !Guid.TryParse(widgetId, out Guid widgetGuid)
            || !Guid.TryParse(versionId, out Guid versionGuid)
        )
            return Errors.NotFound<WidgetVersionDetail>("Widget version", versionId);

        bool owned = await _db.Widgets.AnyAsync(
            w => w.Id == widgetGuid && w.BroadcasterId == broadcasterGuid,
            cancellationToken
        );
        if (!owned)
            return Errors.NotFound<WidgetVersionDetail>("Widget", widgetId);

        WidgetVersion? version = await _db.WidgetVersions.FirstOrDefaultAsync(
            v => v.Id == versionGuid && v.WidgetId == widgetGuid,
            cancellationToken
        );
        if (version is null)
            return Errors.NotFound<WidgetVersionDetail>("Widget version", versionId);

        return Result.Success(ToVersionDetail(version));
    }

    public async Task<Result<WidgetDetail>> RollbackAsync(
        string broadcasterId,
        string widgetId,
        string versionId,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !Guid.TryParse(broadcasterId, out Guid broadcasterGuid)
            || !Guid.TryParse(widgetId, out Guid widgetGuid)
            || !Guid.TryParse(versionId, out Guid versionGuid)
        )
            return Errors.NotFound<WidgetDetail>("Widget", widgetId);

        Widget? widget = await _db
            .Widgets.Include(w => w.Channel)
            .FirstOrDefaultAsync(
                w => w.Id == widgetGuid && w.BroadcasterId == broadcasterGuid,
                cancellationToken
            );
        if (widget is null)
            return Errors.NotFound<WidgetDetail>("Widget", widgetId);

        WidgetVersion? target = await _db.WidgetVersions.FirstOrDefaultAsync(
            v => v.Id == versionGuid && v.WidgetId == widgetGuid,
            cancellationToken
        );
        if (target is null)
            return Errors.NotFound<WidgetDetail>("Widget version", versionId);
        if (target.BuildStatus != "success")
            return Result.Failure<WidgetDetail>(
                "Can only roll back to a version that built successfully.",
                "WIDGET_VERSION_NOT_SUCCESSFUL"
            );

        // Re-point at the earlier successful build — no recompile — then cache-bust the live overlay.
        widget.ActiveVersionId = target.Id;
        await _db.SaveChangesAsync(cancellationToken);

        await _eventBus.PublishAsync(
            new WidgetBuildSucceededEvent
            {
                BroadcasterId = broadcasterGuid,
                WidgetId = widget.Id,
                VersionId = target.Id,
                VersionNumber = target.VersionNumber,
                ContentHash = target.ContentHash ?? string.Empty,
            },
            cancellationToken
        );
        await PublishCanvasAsync(widget, target.FilesJson, cancellationToken);

        return Result.Success(await ToDetailAsync(widget, cancellationToken));
    }

    /// <summary>Mints a new token for exactly this widget (audit B5) and starts the grace window on the retired
    /// one. See <see cref="WidgetTokenRotationResult"/> for what the dashboard shows the streamer afterward.</summary>
    public async Task<Result<WidgetTokenRotationResult>> RotateOverlayTokenAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !Guid.TryParse(broadcasterId, out Guid broadcasterGuid)
            || !Guid.TryParse(widgetId, out Guid widgetGuid)
        )
            return Errors.NotFound<WidgetTokenRotationResult>("Widget", widgetId);

        Widget? widget = await _db.Widgets.FirstOrDefaultAsync(
            w => w.Id == widgetGuid && w.BroadcasterId == broadcasterGuid,
            cancellationToken
        );
        if (widget is null)
            return Errors.NotFound<WidgetTokenRotationResult>("Widget", widgetId);

        string previousUrl = BuildOverlayUrl(widget.Id, widget.OverlayToken);
        DateTimeOffset graceExpiresAt = _timeProvider.GetUtcNow().Add(TokenRotationGraceWindow);

        widget.PreviousOverlayToken = widget.OverlayToken;
        widget.PreviousOverlayTokenExpiresAt = graceExpiresAt.UtcDateTime;
        widget.OverlayToken = Widget.GenerateOverlayToken();
        await _db.SaveChangesAsync(cancellationToken);

        await _eventBus.PublishAsync(
            new WidgetOverlayTokenRotatedEvent
            {
                BroadcasterId = broadcasterGuid,
                WidgetId = widget.Id,
            },
            cancellationToken
        );

        return Result.Success(
            new WidgetTokenRotationResult(
                widget.Id,
                previousUrl,
                BuildOverlayUrl(widget.Id, widget.OverlayToken),
                graceExpiresAt
            )
        );
    }

    /// <summary>Resolves an overlay token to the scope it authenticates — a widget's own token, its
    /// still-grace-windowed previous token, or (legacy) the channel-wide token. See
    /// <see cref="ResolveOverlayTokenScopeAsync"/> for the shared lookup every token-gated overlay read uses.</summary>
    public Task<OverlayTokenScope?> ResolveOverlayScopeAsync(
        string overlayToken,
        CancellationToken cancellationToken = default
    ) => ResolveOverlayTokenScopeAsync(overlayToken, cancellationToken);

    /// <summary>Resolves an overlay token to the channel it authenticates — a widget's own token, its
    /// still-grace-windowed previous token, or (legacy) the channel-wide token. Thin convenience over
    /// <see cref="ResolveOverlayScopeAsync"/> for callers that never need the widget id.</summary>
    public async Task<Guid?> ResolveBroadcasterIdByOverlayTokenAsync(
        string overlayToken,
        CancellationToken cancellationToken = default
    )
    {
        OverlayTokenScope? scope = await ResolveOverlayTokenScopeAsync(
            overlayToken,
            cancellationToken
        );
        return scope?.BroadcasterId;
    }

    public async Task<Result> RecordRuntimeErrorAsync(
        string broadcasterId,
        string widgetId,
        string error,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !Guid.TryParse(broadcasterId, out Guid broadcasterGuid)
            || !Guid.TryParse(widgetId, out Guid widgetGuid)
        )
            return Result.Failure($"Widget '{widgetId}' was not found.", "NOT_FOUND");

        Widget? widget = await _db.Widgets.FirstOrDefaultAsync(
            w => w.Id == widgetGuid && w.BroadcasterId == broadcasterGuid,
            cancellationToken
        );
        if (widget is null)
            return Result.Failure($"Widget '{widgetId}' was not found.", "NOT_FOUND");

        widget.LastRuntimeError = error;
        widget.LastRanAt = _timeProvider.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> ClearRuntimeErrorAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !Guid.TryParse(broadcasterId, out Guid broadcasterGuid)
            || !Guid.TryParse(widgetId, out Guid widgetGuid)
        )
            return Result.Failure($"Widget '{widgetId}' was not found.", "NOT_FOUND");

        Widget? widget = await _db.Widgets.FirstOrDefaultAsync(
            w => w.Id == widgetGuid && w.BroadcasterId == broadcasterGuid,
            cancellationToken
        );
        if (widget is null)
            return Result.Failure($"Widget '{widgetId}' was not found.", "NOT_FOUND");

        // Nothing to clear: leave LastRanAt untouched rather than fabricating a "last ran" time for a widget
        // that has never actually reported in.
        if (widget.LastRuntimeError is null)
            return Result.Success();

        widget.LastRuntimeError = null;
        widget.LastRanAt = _timeProvider.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<OverlayManifest>> GetOverlayManifestAsync(
        string overlayToken,
        CancellationToken cancellationToken = default
    )
    {
        OverlayTokenScope? scope = await ResolveOverlayTokenScopeAsync(
            overlayToken,
            cancellationToken
        );
        if (scope is null)
            return Result.Failure<OverlayManifest>(
                "No channel found for the provided overlay token.",
                "NOT_FOUND"
            );

        // The overlay is anonymous (token-authed, no JWT tenant), so CurrentBroadcasterId is empty and the tenant
        // query filter would hide every row — bypass the filters and scope to the resolved channel + not-deleted
        // explicitly. Only enabled widgets with an active, successfully-built version are served. A widget-scoped
        // token (audit S-OVERLAY-1) additionally narrows to that ONE widget — never the whole channel's manifest.
        List<Widget> widgets = await _db
            .Widgets.IgnoreQueryFilters()
            .Where(w =>
                w.BroadcasterId == scope.BroadcasterId
                && w.DeletedAt == null
                && w.IsEnabled
                && w.ActiveVersionId != null
                && (scope.WidgetId == null || w.Id == scope.WidgetId)
            )
            .OrderBy(w => w.Name)
            .ToListAsync(cancellationToken);

        List<Guid> activeVersionIds = [.. widgets.Select(w => w.ActiveVersionId!.Value)];
        Dictionary<Guid, WidgetVersion> versions = await _db
            .WidgetVersions.IgnoreQueryFilters()
            .Where(v => activeVersionIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, cancellationToken);

        List<Guid> galleryItemIds =
        [
            .. widgets.Where(w => w.GalleryItemId != null).Select(w => w.GalleryItemId!.Value),
        ];
        Dictionary<Guid, string?> galleryKeys = await _db
            .WidgetGalleryItems.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(i => galleryItemIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, i => i.NaturalKey, cancellationToken);

        List<OverlayWidgetEntry> entries = [];
        foreach (Widget widget in widgets)
        {
            if (
                !versions.TryGetValue(widget.ActiveVersionId!.Value, out WidgetVersion? version)
                || version.BuildStatus != "success"
                || string.IsNullOrEmpty(version.ContentHash)
            )
                continue;

            string? galleryKey = widget.GalleryItemId switch
            {
                { } galleryItemId => galleryKeys.GetValueOrDefault(galleryItemId),
                _ => null,
            };
            Dictionary<string, object> settings = await WithDeclaredDefaultsAsync(
                widget,
                galleryKey,
                version.FilesJson,
                cancellationToken
            );
            FirstPartyWidgetCatalogue.KeepPlace(galleryKey, widget.Settings, settings);
            entries.Add(
                new(
                    widget.Id,
                    widget.Name,
                    widget.Framework,
                    ResolveTrustTier(widget.Source),
                    $"/api/v1/overlay/bundle/{widget.Id}?token={Uri.EscapeDataString(overlayToken)}&v={version.ContentHash}",
                    version.ContentHash,
                    widget.EventSubscriptions,
                    settings.ToDictionary(k => k.Key, v => (object?)v.Value),
                    galleryKey
                )
            );
        }

        return Result.Success(
            new OverlayManifest(scope.BroadcasterId, GenerateCspNonce(), entries)
        );
    }

    public async Task<Result<string>> GetSpotifyPlaybackTokenAsync(
        string overlayToken,
        CancellationToken cancellationToken = default
    )
    {
        Guid? broadcasterId = await ResolveBroadcasterIdByOverlayTokenAsync(
            overlayToken,
            cancellationToken
        );
        if (broadcasterId is null)
            return Result.Failure<string>(
                "No channel found for the provided overlay token.",
                "NOT_FOUND"
            );

        return await _musicService.GetEmbeddedPlaybackTokenAsync(
            broadcasterId.Value.ToString(),
            cancellationToken
        );
    }

    public async Task<Result<NowPlayingShapeDto?>> GetNowPlayingSnapshotAsync(
        string overlayToken,
        CancellationToken cancellationToken = default
    )
    {
        Guid? broadcasterId = await ResolveBroadcasterIdByOverlayTokenAsync(
            overlayToken,
            cancellationToken
        );
        if (broadcasterId is null)
            return Result.Failure<NowPlayingShapeDto?>(
                "No channel found for the provided overlay token.",
                "NOT_FOUND"
            );

        NowPlaying? nowPlaying = await _musicService.GetNowPlayingAsync(
            broadcasterId.Value.ToString(),
            cancellationToken
        );
        if (nowPlaying is null)
            return Result.Success<NowPlayingShapeDto?>(null);

        return Result.Success<NowPlayingShapeDto?>(
            NowPlayingShapeDto.Build(
                _playbackState.StateOf(broadcasterId.Value),
                _playbackState.LevelOf(broadcasterId.Value),
                nowPlaying.Provider,
                nowPlaying.TrackUri,
                nowPlaying.TrackName,
                nowPlaying.Artist,
                nowPlaying.ImageUrl,
                nowPlaying.DurationMs,
                nowPlaying.ProgressMs,
                nowPlaying.IsPlaying,
                nowPlaying.RequestedBy
            )
        );
    }

    public async Task<Result<string?>> GetScriptStorageValueAsync(
        string overlayToken,
        string key,
        CancellationToken cancellationToken = default
    )
    {
        Guid? broadcasterId = await ResolveBroadcasterIdByOverlayTokenAsync(
            overlayToken,
            cancellationToken
        );
        if (broadcasterId is null)
            return Result.Failure<string?>(
                "No channel found for the provided overlay token.",
                "NOT_FOUND"
            );

        string? value = await _scriptStorage.GetAsync(broadcasterId.Value, key, cancellationToken);
        return Result.Success(value);
    }

    public async Task<Result<IReadOnlyList<MusicQueueItem>>> GetQueueSnapshotAsync(
        string overlayToken,
        CancellationToken cancellationToken = default
    )
    {
        Guid? broadcasterId = await ResolveBroadcasterIdByOverlayTokenAsync(
            overlayToken,
            cancellationToken
        );
        if (broadcasterId is null)
            return Result.Failure<IReadOnlyList<MusicQueueItem>>(
                "No channel found for the provided overlay token.",
                "NOT_FOUND"
            );

        MusicQueue queue = await _musicService.GetQueueAsync(
            broadcasterId.Value.ToString(),
            cancellationToken
        );
        return Result.Success(queue.Queue);
    }

    public async Task<Result<OverlayBundle>> GetOverlayBundleAsync(
        string overlayToken,
        string widgetId,
        CancellationToken cancellationToken = default
    )
    {
        if (!TryDecodeWidgetId(widgetId, out Guid widgetGuid))
            return Errors.NotFound<OverlayBundle>("Widget", widgetId);

        OverlayTokenScope? scope = await ResolveOverlayTokenScopeAsync(
            overlayToken,
            cancellationToken
        );
        if (scope is null)
            return Result.Failure<OverlayBundle>(
                "No channel found for the provided overlay token.",
                "NOT_FOUND"
            );

        // A widget-scoped token may only ever fetch its OWN bundle — never another widget's, even inside the
        // same channel (audit S-OVERLAY-1).
        if (scope.WidgetId is { } scopedWidgetId && scopedWidgetId != widgetGuid)
            return Errors.NotFound<OverlayBundle>("Widget", widgetId);

        Widget? widget = await _db
            .Widgets.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                w =>
                    w.Id == widgetGuid
                    && w.BroadcasterId == scope.BroadcasterId
                    && w.DeletedAt == null
                    && w.IsEnabled
                    && w.ActiveVersionId != null,
                cancellationToken
            );
        if (widget is null)
            return Errors.NotFound<OverlayBundle>("Widget", widgetId);

        return await LoadActiveBundleAsync(widget, widgetId, cancellationToken);
    }

    public async Task<Result<OverlayBundle>> GetBuildAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !Guid.TryParse(broadcasterId, out Guid broadcasterGuid)
            || !TryDecodeWidgetId(widgetId, out Guid widgetGuid)
        )
            return Errors.NotFound<OverlayBundle>("Widget", widgetId);

        Widget? widget = await _db
            .Widgets.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                w =>
                    w.Id == widgetGuid
                    && w.BroadcasterId == broadcasterGuid
                    && w.DeletedAt == null
                    && w.ActiveVersionId != null,
                cancellationToken
            );
        if (widget is null)
            return Errors.NotFound<OverlayBundle>("Widget", widgetId);

        return await LoadActiveBundleAsync(widget, widgetId, cancellationToken);
    }

    // The one load of a widget's active, successfully built bundle, shared by the anonymous overlay read and the
    // signed-in build read so both answer the same bytes. The caller has already scoped the widget to its channel.
    private async Task<Result<OverlayBundle>> LoadActiveBundleAsync(
        Widget widget,
        string widgetId,
        CancellationToken cancellationToken
    )
    {
        WidgetVersion? version = await _db
            .WidgetVersions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                v => v.Id == widget.ActiveVersionId!.Value && v.BuildStatus == "success",
                cancellationToken
            );
        if (version is null || version.CompiledBundle is null)
            return Errors.NotFound<OverlayBundle>("Widget bundle", widgetId);

        return Result.Success(
            new OverlayBundle(
                version.CompiledBundle,
                widget.Framework,
                version.ContentHash ?? string.Empty
            )
        );
    }

    // Decodes the bundle route's widget id, accepting BOTH wire forms a client may hold: the 26-char ULID the JSON
    // API serializes owned ids as (UlidGuidJsonConverter), and the raw UUIDv7 Guid the server-built overlay URL
    // carries. This public, anonymous route reaches the service as a raw string (no model binder), so it decodes
    // via the shared OwnedIdCodec — ULID first (its fixed 26-char length never collides with any Guid format),
    // then a raw Guid — rather than 404ing a perfectly valid ULID-serialized id like every other widget route accepts.
    private static bool TryDecodeWidgetId(string value, out Guid id) =>
        OwnedIdCodec.TryDecode(value, out id);

    public IReadOnlyList<WidgetTemplate> GetTemplates()
    {
        return WidgetTemplateCatalogue.All;
    }

    // Derives the render-time trust tier from Source (widgets-overlays.md §1). Fail-closed: custom / anything
    // unexpected maps to `unverified`, never silently to a higher tier.
    private static string ResolveTrustTier(string source)
    {
        return source switch
        {
            "first_party" => "first_party",
            "verified_gallery" => "verified_community",
            _ => "unverified",
        };
    }

    private static string GenerateCspNonce()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
    }

    // Project a stored version's file set + manifest back to the editor's wire shape. A legacy row whose
    // FilesJson/ManifestJson was never backfilled is projected as its one-file scaffold from the compiled SourceCode,
    // so GET always returns a coherent project.
    private static ProjectDto StarterProject(string framework)
    {
        (Dictionary<string, string> files, ProjectManifest manifest) = ProjectScaffold.SingleFile(
            "widget",
            framework,
            WidgetTemplateCatalogue.StarterSource(framework)
        );

        return new(files, ProjectManifestDto.FromManifest(manifest));
    }

    private static ProjectDto ToProjectDto(WidgetVersion version, string framework)
    {
        Dictionary<string, string>? files = ProjectJson.DeserializeFiles(version.FilesJson);
        ProjectManifest? manifest = ProjectJson.DeserializeManifest(version.ManifestJson);
        if (files is null || manifest is null)
            (files, manifest) = ProjectScaffold.SingleFile(
                "widget",
                framework,
                version.SourceCode ?? string.Empty
            );

        return new(files, ProjectManifestDto.FromManifest(manifest));
    }

    // A project save either persists a successful version or returns a failure — there is no `error` row. Translate
    // the build boundary's coded failures to an app error code the API maps sanely: a bundler/validation problem or an unsupported framework is a
    // 400 (user input), a missing build tool a 503. The build's message (the reason / build log) is surfaced verbatim.
    // A widget imports a library script of its channel as `@lib/<slug>`. Only a Vue widget has a build step that can
    // bundle it. The build gets the author's files plus the libraries; the stored project keeps the author's files.
    private async Task<Result<IReadOnlyDictionary<string, string>>> WithLibrariesAsync(
        Guid broadcasterId,
        string framework,
        IReadOnlyDictionary<string, string> files,
        CancellationToken cancellationToken
    )
    {
        if (!ScriptLibraryResolver.ImportsALibrary(files))
            return Result.Success(files);
        if (!string.Equals(framework, "vue", StringComparison.OrdinalIgnoreCase))
            return Result.Failure<IReadOnlyDictionary<string, string>>(
                "Only a Vue widget can import a library script: a vanilla widget has no build step. "
                    + "Create a new Vue overlay to use @lib imports.",
                "VALIDATION_FAILED"
            );

        ScriptLibraryResolution resolution = await ScriptLibraryResolver.ResolveAsync(
            _db,
            broadcasterId,
            ownLibraryName: null,
            files,
            cancellationToken
        );
        if (resolution.Errors.Count == 0)
            return Result.Success(resolution.Files);

        List<ProjectBuildError> errors =
        [
            .. resolution.Errors.Select(e => new ProjectBuildError(
                "WIDGET_LIBRARY_UNRESOLVED",
                e.Message,
                e.File,
                e.Line,
                e.Column
            )),
        ];
        return Result.Failure<IReadOnlyDictionary<string, string>>(
            string.Join('\n', errors.Select(e => e.Message)),
            "VALIDATION_FAILED",
            errorData: new ProjectBuildFailure(errors)
        );
    }

    private static string MapProjectBuildFailureCode(string? buildErrorCode)
    {
        return buildErrorCode switch
        {
            "WIDGET_BUILD_TOOL_UNAVAILABLE" => "SERVICE_UNAVAILABLE",
            WidgetFrameworkSupport.UnsupportedCode => WidgetFrameworkSupport.UnsupportedCode,
            _ => "VALIDATION_FAILED",
        };
    }

    private static WidgetVersionSummary ToVersionSummary(WidgetVersion v)
    {
        return new(v.Id, v.VersionNumber, v.BuildStatus, v.ContentHash, v.CompiledAt, v.CreatedAt);
    }

    private static WidgetVersionDetail ToVersionDetail(WidgetVersion v)
    {
        return new(
            v.Id,
            v.WidgetId,
            v.VersionNumber,
            v.BuildStatus,
            v.SourceCode,
            v.BuildError,
            v.BuildLog,
            v.ContentHash,
            v.CompiledAt,
            v.CreatedAt
        );
    }

    /// <summary>
    /// Stamps <see cref="Widget.PlatformSourceDefinitionId"/> (+ siblings) when the gallery item being installed
    /// is genuinely backed by the platform-content spine (S-ADMIN-2c-b): a published <c>PlatformContentDefinition</c>
    /// with <c>Kind = widget</c> whose <c>Key</c> equals the item's <see cref="WidgetGalleryItem.NaturalKey"/> —
    /// the same natural-key linking rule the command kind uses, never a name match. Only a first-party item can
    /// carry a <c>NaturalKey</c> (community submissions leave it null), so this is a no-op for a community
    /// install. Leaves the row unstamped (null) when no definition matches, the definition has never been
    /// published, or the key is ambiguous — never guesses.
    /// </summary>
    private async Task StampPlatformSourceAsync(
        Widget widget,
        WidgetGalleryItem item,
        CancellationToken cancellationToken
    )
    {
        if (item.NaturalKey is null)
            return;

        List<PlatformContentDefinition> matches = await _db
            .PlatformContentDefinitions.Where(d =>
                d.Kind == PlatformContentKinds.Widget
                && d.Key == item.NaturalKey
                && d.RetiredAt == null
            )
            .ToListAsync(cancellationToken);
        if (matches.Count != 1)
            return; // no match, or ambiguous — never guess.

        PlatformContentDefinition definition = matches[0];
        if (definition.CurrentVersionId is not { } currentVersionId)
            return; // drafted but never published — nothing installable to attribute yet.

        PlatformContentVersion? version = await _db.PlatformContentVersions.FirstOrDefaultAsync(
            v => v.Id == currentVersionId,
            cancellationToken
        );
        if (version is null)
            return;

        widget.PlatformSourceDefinitionId = definition.Id;
        widget.PlatformSourceVersion = version.Version;
        // The hash the publish blast radius compares against: without it a gallery install always counted as
        // "edited" and an update-in-place publish never reached it (A5).
        widget.PlatformSourceHash = WidgetContentPayload.ComputeSettingsHash(
            widget.Settings,
            widget.EventSubscriptions
        );
        widget.PlatformSourceSyncedAt = _timeProvider.GetUtcNow().UtcDateTime;
    }

    /// <summary>E5 dashboard live-sync: fired after every successful write so other open dashboards refetch.</summary>
    private Task PublishConfigChangedAsync(
        Guid broadcasterId,
        Guid widgetId,
        string action,
        CancellationToken ct
    )
    {
        return _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "widgets",
                EntityId = widgetId.ToString(),
                Action = action,
            },
            ct
        );
    }

    // The DTO carries nullable values (Dictionary<string, object?>); the store column is non-null
    // (Dictionary<string, object>). Coalesce a null override to "" so a key is never dropped, AND normalize any
    // System.Text.Json.JsonElement (what a value deserialized from the request body actually is) to a plain CLR
    // primitive — otherwise the store/serialize round-trip mangles it into {"ValueKind":...} and the widget's
    // injected window.WIDGET_SETTINGS is unusable (it can't read its own accentColor / durations / toggles).
    private static Dictionary<string, object> ToSettingsStore(Dictionary<string, object?>? settings)
    {
        return settings?.ToDictionary(k => k.Key, v => NormalizeSetting(v.Value))
            ?? new Dictionary<string, object>();
    }

    /// <summary>Coerce a settings value to a plain CLR object graph so it round-trips through any serializer — a
    /// value parsed from JSON arrives as a <see cref="JsonElement"/>, which serializes as its reflected properties
    /// (ValueKind) rather than its value.</summary>
    private static object NormalizeSetting(object? value)
    {
        if (value is not JsonElement element)
            return value ?? "";

        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString() ?? "",
            JsonValueKind.Number => element.TryGetInt64(out long l) ? l : element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Array => element
                .EnumerateArray()
                .Select(item => NormalizeSetting(item))
                .ToList(),
            JsonValueKind.Object => element
                .EnumerateObject()
                .ToDictionary(
                    property => property.Name,
                    property => NormalizeSetting(property.Value)
                ),
            _ => "",
        };
    }

    // A closed overlay cannot report which custom data source it reads, so the saved choice subscribes it.
    private async Task SubscribeChosenSourceAsync(Widget widget, CancellationToken ct)
    {
        if (
            !widget.Settings.TryGetValue("source", out object? chosen)
            || chosen is not string { Length: > 0 } source
        )
            return;

        (int Revision, string? NaturalKey)? gallery = await GetGalleryLinkAsync(
            widget.GalleryItemId,
            ct
        );
        string eventType = $"custom.{source}";
        if (gallery?.NaturalKey != "custom_data" || widget.Wants(eventType))
            return;

        widget.EventSubscriptions = [.. widget.EventSubscriptions, eventType];
    }

    private string BuildOverlayUrl(Guid widgetId, string overlayToken) =>
        $"{_overlayBaseUrl}/overlay?widgetId={widgetId}&token={Uri.EscapeDataString(overlayToken)}";

    public async Task<bool> IsSwitchedOffAsync(
        string overlayToken,
        string widgetId,
        CancellationToken cancellationToken = default
    )
    {
        OverlayTokenScope? scope = await ResolveOverlayTokenScopeAsync(
            overlayToken,
            cancellationToken
        );
        if (
            scope is null
            || !Guid.TryParse(widgetId, out Guid widgetGuid)
            || (scope.WidgetId is { } only && only != widgetGuid)
        )
            return false;

        return await _db
            .Widgets.IgnoreQueryFilters()
            .AnyAsync(
                widget =>
                    widget.Id == widgetGuid
                    && widget.BroadcasterId == scope.BroadcasterId
                    && widget.DeletedAt == null
                    && !widget.IsEnabled,
                cancellationToken
            );
    }

    /// <summary>
    /// The one lookup every token-gated overlay read (<see cref="GetOverlayManifestAsync"/>,
    /// <see cref="GetOverlayBundleAsync"/>, the Spotify/now-playing/queue/script-storage reads, and the hub ticket
    /// exchange) shares: try the token as a widget's own <see cref="Widget.OverlayToken"/>, then as a
    /// still-grace-windowed <see cref="Widget.PreviousOverlayToken"/>, then (legacy full-manifest path, and any
    /// caller still using the channel-wide token directly) as <see cref="Channel.OverlayToken"/>. A widget-matched
    /// token scopes to that widget's OWN channel AND that widget alone — rotating widget A's token can never
    /// affect widget B, and widget A's token can never see widget B's manifest entry either.
    /// </summary>
    private async Task<OverlayTokenScope?> ResolveOverlayTokenScopeAsync(
        string overlayToken,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(overlayToken))
            return null;

        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
        Widget? widget = await _db
            .Widgets.IgnoreQueryFilters()
            .Include(w => w.Channel)
            .FirstOrDefaultAsync(
                w =>
                    w.DeletedAt == null
                    && w.Channel.DeletedAt == null
                    && (
                        w.OverlayToken == overlayToken
                        || (
                            w.PreviousOverlayToken == overlayToken
                            && w.PreviousOverlayTokenExpiresAt != null
                            && w.PreviousOverlayTokenExpiresAt > now
                        )
                    ),
                cancellationToken
            );
        if (widget is not null)
            return new OverlayTokenScope(widget.Channel.Id, widget.Id, overlayToken);

        Channel? channel = await _db.Channels.FirstOrDefaultAsync(
            c => c.OverlayToken == overlayToken && c.DeletedAt == null,
            cancellationToken
        );
        return channel is null ? null : new OverlayTokenScope(channel.Id, null, overlayToken);
    }

    /// <summary>
    /// Compiles catalogue-shipped source (install, update/reset from the gallery) into the widget's next version
    /// and records that version as the widget's catalogue baseline (<see cref="Widget.CatalogueVersionNumber"/>),
    /// so any later channel save reads as an edit. A failed build keeps the previous baseline: the overlay still
    /// serves the earlier code, so a channel edit stays marked as an edit and the reset can be retried. The very
    /// first catalogue version (install) is always the baseline — nothing precedes it — so a widget installed
    /// while the build tool was missing still tells a later channel edit apart. Only a missing widget fails.
    /// </summary>
    private async Task<Result<WidgetVersionDetail>> CompileCatalogueSourceAsync(
        string broadcasterId,
        Widget widget,
        string sourceCode,
        CancellationToken cancellationToken
    )
    {
        Result<WidgetVersionDetail> compiled = await CompileAsync(
            broadcasterId,
            widget.Id.ToString(),
            new() { SourceCode = sourceCode },
            cancellationToken
        );
        if (compiled.IsFailure)
            return compiled;

        if (compiled.Value.BuildStatus == "success" || widget.CatalogueVersionNumber is null)
        {
            widget.CatalogueVersionNumber = compiled.Value.VersionNumber;
            await _db.SaveChangesAsync(cancellationToken);
        }
        return compiled;
    }

    /// <summary>
    /// The failure to return when a compile either failed outright or produced a version whose build is not
    /// <c>success</c>; null when the widget built and is live.
    /// </summary>
    private static Result<WidgetDetail>? BuildFailureOrNull(
        Result<WidgetVersionDetail> compiled,
        string compileFailureMessage,
        string buildFailureMessage
    )
    {
        if (compiled.IsFailure)
            return Result.Failure<WidgetDetail>(
                compiled.ErrorMessage ?? compileFailureMessage,
                compiled.ErrorCode ?? "WIDGET_BUILD_FAILED"
            );

        if (compiled.Value.BuildStatus != "success")
            return Result.Failure<WidgetDetail>(
                compiled.Value.BuildError ?? buildFailureMessage,
                "WIDGET_BUILD_FAILED"
            );

        return null;
    }

    /// <summary>One widget's detail with its gallery revision and newest version number looked up.</summary>
    private async Task<WidgetDetail> ToDetailAsync(Widget widget, CancellationToken ct)
    {
        (int Revision, string? NaturalKey)? gallery = await GetGalleryLinkAsync(
            widget.GalleryItemId,
            ct
        );
        int? latestVersionNumber = await _db
            .WidgetVersions.IgnoreQueryFilters()
            .Where(version => version.WidgetId == widget.Id)
            .Select(version => (int?)version.VersionNumber)
            .MaxAsync(ct);
        Dictionary<Guid, ObsBrowserSource> canvases = await CanvasesAsync([widget], ct);
        return ToDetail(
            widget,
            gallery?.Revision,
            latestVersionNumber,
            gallery?.NaturalKey,
            canvases.GetValueOrDefault(widget.Id)
        );
    }

    // The size each widget's own code declares, by widget id. Only versions that name the call are read.
    private async Task<Dictionary<Guid, ObsBrowserSource>> CanvasesAsync(
        IReadOnlyList<Widget> widgets,
        CancellationToken ct
    )
    {
        List<Guid> versionIds = [.. widgets.Select(w => w.ActiveVersionId).OfType<Guid>()];
        List<WidgetVersion> versions = await _db
            .WidgetVersions.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(v =>
                versionIds.Contains(v.Id)
                && v.FilesJson != null
                && v.FilesJson.Contains(WidgetCanvasDeclaration.CallName)
            )
            .ToListAsync(ct);

        Dictionary<Guid, ObsBrowserSource> canvases = [];
        foreach (WidgetVersion version in versions)
            if (WidgetCanvasDeclaration.FromStored(version.FilesJson) is { } canvas)
                canvases[version.WidgetId] = canvas;
        return canvases;
    }

    // A declared canvas sizes the browser source in OBS, so a save of the code sends the size along.
    private async Task PublishCanvasAsync(
        Widget widget,
        string? filesJson,
        CancellationToken cancellationToken
    )
    {
        if (WidgetCanvasDeclaration.FromStored(filesJson) is null)
            return;

        await _eventBus.PublishAsync(
            new WidgetSettingsChangedEvent
            {
                BroadcasterId = widget.BroadcasterId,
                WidgetId = widget.Id,
                Settings = await EffectiveSettingsAsync(widget, cancellationToken),
            },
            cancellationToken
        );
    }

    private WidgetDetail ToDetail(
        Widget w,
        int? currentGalleryRevision,
        int? latestVersionNumber,
        string? galleryNaturalKey,
        ObsBrowserSource? canvas
    )
    {
        return new(
            w.Id,
            w.Name,
            w.Description,
            w.Framework,
            w.Source,
            w.IsEnabled,
            BuildOverlayUrl(w.Id, w.OverlayToken),
            w.ActiveVersionId,
            w.GalleryItemId,
            w.Settings.ToDictionary(k => k.Key, v => (object?)v.Value),
            w.EventSubscriptions,
            w.LastRuntimeError,
            w.LastRanAt,
            w.CreatedAt,
            w.UpdatedAt,
            w.GalleryItemId is not null
                && currentGalleryRevision is { } rev
                && rev > (w.InstalledSourceRevision ?? 0),
            _presence.IsWidgetAttached(w.BroadcasterId, w.Id),
            w.IsSourceCustomized(latestVersionNumber),
            ObsSetupFor(galleryNaturalKey, w.Settings, canvas)
        );
    }

    // The browser source size follows the saved settings (scale, message count, row count), so it is computed per read.
    // The size the widget's own code declares wins.
    private static ObsBrowserSource? ObsSetupFor(
        string? galleryNaturalKey,
        Dictionary<string, object> settings,
        ObsBrowserSource? canvas
    )
    {
        FirstPartyWidgetDefinition? definition = FirstPartyWidgetCatalogue.Find(galleryNaturalKey);
        if (definition is null)
            return canvas;

        ObsBrowserSource setup = FirstPartyWidgetObsSizing.For(definition, settings);
        return canvas is null ? setup : setup with { Width = canvas.Width, Height = canvas.Height };
    }

    /// <summary>
    /// The linked gallery item's current <see cref="WidgetGalleryItem.SourceRevision"/> and natural key, or null if
    /// unlinked.
    /// </summary>
    private async Task<(int Revision, string? NaturalKey)?> GetGalleryLinkAsync(
        Guid? galleryItemId,
        CancellationToken ct
    )
    {
        if (galleryItemId is null)
            return null;

        var link = await _db
            .WidgetGalleryItems.Where(i => i.Id == galleryItemId.Value)
            .Select(i => new { i.SourceRevision, i.NaturalKey })
            .FirstOrDefaultAsync(ct);

        return link is null ? null : (link.SourceRevision, link.NaturalKey);
    }
}
