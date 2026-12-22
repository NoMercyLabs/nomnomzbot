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

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Domain.Widgets.Events;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Content.Widgets;
using NomNomzBot.Infrastructure.Widgets;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// Per-widget overlay tokens + rotation with a grace window (audit B5, BUILD-TODO "individual tokens per
/// widget / rotatable tokens"). Proves: every widget mints its OWN token (never the channel-wide one); rotating
/// ONE widget's token never touches another widget's token or resolution (the actual blast-radius bug — every
/// browser source going blank on any rotation); the retired token keeps resolving through the stated grace
/// window and genuinely stops after it; and the rotation result carries the real before/after URLs.
/// </summary>
public sealed class WidgetServiceOverlayTokenRotationTests
{
    private static readonly IConfiguration EmptyConfig = new ConfigurationBuilder().Build();

    private static WidgetService NewService(WidgetTestDbContext db, FakeTimeProvider clock) =>
        NewService(db, clock, Substitute.For<IEventBus>());

    private static WidgetService NewService(
        WidgetTestDbContext db,
        FakeTimeProvider clock,
        IEventBus bus
    ) =>
        new(
            db,
            EmptyConfig,
            bus,
            Substitute.For<IWidgetBuildService>(),
            new WidgetSettingsSchemaProvider(),
            clock,
            Substitute.For<NomNomzBot.Application.Music.Services.IMusicService>(),
            Substitute.For<NomNomzBot.Application.Contracts.CustomCode.IScriptStorageService>(),
            new PipelineStepReferenceScanner(db),
            Substitute.For<IOverlayPresenceRegistry>(),
            Substitute.For<NomNomzBot.Domain.Music.Interfaces.IPlaybackStateReader>()
        );

    private static async Task SeedChannelAsync(WidgetSqliteTestDatabase database, Guid channelId)
    {
        await using WidgetTestDbContext db = database.NewContext();
        db.Channels.Add(
            new()
            {
                Id = channelId,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = "12345",
                Name = "teststreamer",
                NameNormalized = "teststreamer",
                OverlayToken = "channel-wide-tok",
            }
        );
        await db.SaveChangesAsync();
    }

    private static async Task<Widget> SeedWidgetAsync(
        WidgetSqliteTestDatabase database,
        Guid channelId,
        string name
    )
    {
        await using WidgetTestDbContext db = database.NewContext();
        Widget widget = new()
        {
            BroadcasterId = channelId,
            Name = name,
            Framework = "vanilla",
            Source = "custom",
            IsEnabled = true,
        };
        db.Widgets.Add(widget);
        await db.SaveChangesAsync();
        return widget;
    }

    [Fact]
    public async Task Two_widgets_on_the_same_channel_get_genuinely_different_overlay_tokens()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);

        Widget widgetA = await SeedWidgetAsync(database, channel, "Alerts");
        Widget widgetB = await SeedWidgetAsync(database, channel, "Now Playing");

        widgetA.OverlayToken.Should().NotBeNullOrWhiteSpace();
        widgetB.OverlayToken.Should().NotBeNullOrWhiteSpace();
        widgetA.OverlayToken.Should().NotBe(widgetB.OverlayToken);
        // Never derived from / equal to the channel-wide token either.
        widgetA.OverlayToken.Should().NotBe("channel-wide-tok");
    }

    [Fact]
    public async Task Rotating_widget_As_token_does_not_invalidate_widget_Bs_active_resolution()
    {
        // The actual bug this slice fixes: rotating one widget used to kill EVERY widget's browser source
        // because they all shared one channel-wide token. Prove B keeps resolving to the same channel,
        // completely unaffected by A's rotation, using the exact lookup ticket issuance depends on.
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        FakeTimeProvider clock = new(new(2026, 9, 12, 12, 0, 0, TimeSpan.Zero));
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        Widget widgetA = await SeedWidgetAsync(database, channel, "Alerts");
        Widget widgetB = await SeedWidgetAsync(database, channel, "Now Playing");
        string widgetBTokenBefore = widgetB.OverlayToken;

        await using (WidgetTestDbContext db = database.NewContext())
        {
            WidgetService service = NewService(db, clock);
            Result<WidgetTokenRotationResult> rotate = await service.RotateOverlayTokenAsync(
                channel.ToString(),
                widgetA.Id.ToString()
            );
            rotate.IsSuccess.Should().BeTrue(rotate.ErrorMessage);
        }

        await using WidgetTestDbContext read = database.NewContext();
        WidgetService reader = NewService(read, clock);

        // B's original token still resolves to the SAME channel — completely untouched by A's rotation.
        Guid? resolvedForB = await reader.ResolveBroadcasterIdByOverlayTokenAsync(
            widgetBTokenBefore
        );
        resolvedForB.Should().Be(channel);

        Widget stillB = await read.Widgets.SingleAsync(w => w.Id == widgetB.Id);
        stillB.OverlayToken.Should().Be(widgetBTokenBefore);
        stillB.PreviousOverlayToken.Should().BeNull();
    }

    [Fact]
    public async Task Rotation_mints_a_new_token_and_the_retired_one_resolves_through_the_grace_window()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        FakeTimeProvider clock = new(new(2026, 9, 12, 12, 0, 0, TimeSpan.Zero));
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        Widget widget = await SeedWidgetAsync(database, channel, "Alerts");
        string oldToken = widget.OverlayToken;

        WidgetTokenRotationResult rotation;
        await using (WidgetTestDbContext db = database.NewContext())
        {
            WidgetService service = NewService(db, clock);
            Result<WidgetTokenRotationResult> result = await service.RotateOverlayTokenAsync(
                channel.ToString(),
                widget.Id.ToString()
            );
            result.IsSuccess.Should().BeTrue(result.ErrorMessage);
            rotation = result.Value;
        }

        rotation.PreviousUrl.Should().Contain(oldToken);
        rotation.NewUrl.Should().NotContain(oldToken);
        rotation.PreviousUrl.Should().NotBe(rotation.NewUrl);
        rotation.GraceExpiresAt.Should().Be(clock.GetUtcNow().AddMinutes(15));

        await using WidgetTestDbContext read1 = database.NewContext();
        WidgetService readerAtRotation = NewService(read1, clock);

        // Still inside the grace window: BOTH the old and the new token resolve to the channel.
        (await readerAtRotation.ResolveBroadcasterIdByOverlayTokenAsync(oldToken))
            .Should()
            .Be(channel);
        Widget rotated = await read1.Widgets.SingleAsync(w => w.Id == widget.Id);
        (await readerAtRotation.ResolveBroadcasterIdByOverlayTokenAsync(rotated.OverlayToken))
            .Should()
            .Be(channel);
        rotated.OverlayToken.Should().NotBe(oldToken);

        // Advance PAST the 15-minute grace window: the old token genuinely stops working; the new one keeps
        // working forever (no expiry on the live token).
        clock.Advance(TimeSpan.FromMinutes(16));
        await using WidgetTestDbContext read2 = database.NewContext();
        WidgetService readerAfterGrace = NewService(read2, clock);

        (await readerAfterGrace.ResolveBroadcasterIdByOverlayTokenAsync(oldToken))
            .Should()
            .BeNull();
        (await readerAfterGrace.ResolveBroadcasterIdByOverlayTokenAsync(rotated.OverlayToken))
            .Should()
            .Be(channel);
    }

    /// <summary>Audit S-OVERLAY-1: the retired token, while still inside its grace window, resolves to the
    /// SAME single-widget scope as before rotation — a browser source mid-reload during a rotation must not
    /// suddenly see the whole channel's manifest.</summary>
    [Fact]
    public async Task Previous_token_within_grace_resolves_to_the_same_single_widget_scope()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        FakeTimeProvider clock = new(new(2026, 9, 12, 12, 0, 0, TimeSpan.Zero));
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        Widget widget = await SeedWidgetAsync(database, channel, "Alerts");
        string oldToken = widget.OverlayToken;

        await using (WidgetTestDbContext db = database.NewContext())
        {
            WidgetService service = NewService(db, clock);
            Result<WidgetTokenRotationResult> rotate = await service.RotateOverlayTokenAsync(
                channel.ToString(),
                widget.Id.ToString()
            );
            rotate.IsSuccess.Should().BeTrue(rotate.ErrorMessage);
        }

        await using WidgetTestDbContext read = database.NewContext();
        WidgetService reader = NewService(read, clock);

        OverlayTokenScope? scope = await reader.ResolveOverlayScopeAsync(oldToken);
        scope.Should().NotBeNull();
        scope.BroadcasterId.Should().Be(channel);
        scope.WidgetId.Should().Be(widget.Id);
    }

    /// <summary>Past the grace window the retired token resolves to nothing at all — not even a narrowed
    /// scope — proving expiry genuinely revokes it rather than merely widening it.</summary>
    [Fact]
    public async Task Previous_token_past_grace_resolves_to_no_scope()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        FakeTimeProvider clock = new(new(2026, 9, 12, 12, 0, 0, TimeSpan.Zero));
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        Widget widget = await SeedWidgetAsync(database, channel, "Alerts");
        string oldToken = widget.OverlayToken;

        await using (WidgetTestDbContext db = database.NewContext())
        {
            WidgetService service = NewService(db, clock);
            Result<WidgetTokenRotationResult> rotate = await service.RotateOverlayTokenAsync(
                channel.ToString(),
                widget.Id.ToString()
            );
            rotate.IsSuccess.Should().BeTrue(rotate.ErrorMessage);
        }

        clock.Advance(TimeSpan.FromMinutes(16));
        await using WidgetTestDbContext read = database.NewContext();
        WidgetService reader = NewService(read, clock);

        OverlayTokenScope? scope = await reader.ResolveOverlayScopeAsync(oldToken);
        scope.Should().BeNull();
    }

    [Fact]
    public async Task Rotate_fails_NOT_FOUND_for_an_unknown_widget()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        FakeTimeProvider clock = new(new(2026, 9, 12, 12, 0, 0, TimeSpan.Zero));
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, clock);

        Result<WidgetTokenRotationResult> result = await service.RotateOverlayTokenAsync(
            channel.ToString(),
            Guid.NewGuid().ToString()
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    /// <summary>A rotation tells the overlay hub which widget changed, so open pages on a retired token can be
    /// closed at once. The event names the widget and the channel and carries no token.</summary>
    [Fact]
    public async Task Rotation_publishes_a_rotated_event_for_that_widget_without_any_token()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        FakeTimeProvider clock = new(new(2026, 9, 12, 12, 0, 0, TimeSpan.Zero));
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        Widget widget = await SeedWidgetAsync(database, channel, "Alerts");
        IEventBus bus = Substitute.For<IEventBus>();

        await using WidgetTestDbContext db = database.NewContext();
        Result<WidgetTokenRotationResult> rotate = await NewService(db, clock, bus)
            .RotateOverlayTokenAsync(channel.ToString(), widget.Id.ToString());
        rotate.IsSuccess.Should().BeTrue(rotate.ErrorMessage);

        await bus.Received(1)
            .PublishAsync(
                Arg.Is<WidgetOverlayTokenRotatedEvent>(e =>
                    e.WidgetId == widget.Id && e.BroadcasterId == channel
                ),
                Arg.Any<CancellationToken>()
            );
    }

    /// <summary>The hub keeps the token a page connected with, so the scope must carry the token that was
    /// presented: the retired one for a page on the old URL, the live one or the channel token otherwise.</summary>
    [Fact]
    public async Task Scope_carries_the_presented_token()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        FakeTimeProvider clock = new(new(2026, 9, 12, 12, 0, 0, TimeSpan.Zero));
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        Widget widget = await SeedWidgetAsync(database, channel, "Alerts");
        string oldToken = widget.OverlayToken;

        await using (WidgetTestDbContext db = database.NewContext())
            (
                await NewService(db, clock)
                    .RotateOverlayTokenAsync(channel.ToString(), widget.Id.ToString())
            )
                .IsSuccess.Should()
                .BeTrue();

        await using WidgetTestDbContext read = database.NewContext();
        WidgetService reader = NewService(read, clock);
        string newToken = (await read.Widgets.SingleAsync(w => w.Id == widget.Id)).OverlayToken;

        (await reader.ResolveOverlayScopeAsync(oldToken))!.Token.Should().Be(oldToken);
        (await reader.ResolveOverlayScopeAsync(newToken))!.Token.Should().Be(newToken);
        OverlayTokenScope? channelScope = await reader.ResolveOverlayScopeAsync("channel-wide-tok");
        channelScope!.WidgetId.Should().BeNull();
        channelScope.Token.Should().Be("channel-wide-tok");
    }
}
