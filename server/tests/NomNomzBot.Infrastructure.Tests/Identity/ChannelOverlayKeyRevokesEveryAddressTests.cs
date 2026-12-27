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
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Platform.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Content.Widgets;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Tests.Widgets;
using NomNomzBot.Infrastructure.Widgets;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// "New overlay key" promises that every overlay address of the channel stops working at once. Proves it
/// through the lookup every overlay read uses, for the channel token, each widget token and a token still in
/// its grace window, and proves another channel keeps its addresses.
/// </summary>
public sealed class ChannelOverlayKeyRevokesEveryAddressTests : IDisposable
{
    private const string ChannelToken = "channel-token";
    private const string OtherChannelToken = "other-channel-token";

    private static readonly Guid ChannelId = Guid.Parse("0198d000-0000-7000-8000-0000000000a1");
    private static readonly Guid OtherChannelId = Guid.Parse(
        "0198d000-0000-7000-8000-0000000000a2"
    );

    private readonly WidgetSqliteTestDatabase _database = WidgetSqliteTestDatabase.Open();
    private readonly FakeTimeProvider _clock = new(new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
    private readonly RecordingEventBus _eventBus = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Every_old_address_of_the_channel_is_refused_and_every_new_one_is_accepted()
    {
        await SeedChannelAsync(ChannelId, ChannelToken);
        Widget alerts = await SeedWidgetAsync(ChannelId, "Alerts");
        Widget chat = await SeedWidgetAsync(ChannelId, "Chat", graceToken: "chat-grace-token");

        await using WidgetTestDbContext before = _database.NewContext();
        OverlayTokenScope? graceScope = await NewWidgetService(before)
            .ResolveOverlayScopeAsync("chat-grace-token");
        graceScope!.WidgetId.Should().Be(chat.Id, "the grace address works until the new key");

        string newChannelToken = await RotateChannelKeyAsync();

        await using WidgetTestDbContext after = _database.NewContext();
        WidgetService lookup = NewWidgetService(after);
        string[] retiredTokens =
        [
            ChannelToken,
            alerts.OverlayToken,
            chat.OverlayToken,
            "chat-grace-token",
        ];
        foreach (string retiredToken in retiredTokens)
        {
            OverlayTokenScope? scope = await lookup.ResolveOverlayScopeAsync(retiredToken);
            scope.Should().BeNull($"'{retiredToken}' is an old address");
        }

        OverlayTokenScope? channelScope = await lookup.ResolveOverlayScopeAsync(newChannelToken);
        channelScope!.BroadcasterId.Should().Be(ChannelId);
        channelScope.WidgetId.Should().BeNull();

        List<Widget> widgets = await after.Widgets.AsNoTracking().ToListAsync();
        widgets.Select(widget => widget.Id).Should().BeEquivalentTo([alerts.Id, chat.Id]);
        widgets.Select(widget => widget.OverlayToken).Should().OnlyHaveUniqueItems();
        foreach (Widget widget in widgets)
        {
            widget.PreviousOverlayToken.Should().BeNull();
            widget.PreviousOverlayTokenExpiresAt.Should().BeNull();
            OverlayTokenScope? scope = await lookup.ResolveOverlayScopeAsync(widget.OverlayToken);
            scope!.BroadcasterId.Should().Be(ChannelId);
            scope.WidgetId.Should().Be(widget.Id);
        }
    }

    [Fact]
    public async Task A_deleted_widget_gets_a_new_token_too_so_its_old_address_cannot_come_back()
    {
        await SeedChannelAsync(ChannelId, ChannelToken);
        Widget deleted = await SeedWidgetAsync(ChannelId, "Old alerts");
        await using (WidgetTestDbContext db = _database.NewContext())
        {
            db.Widgets.Remove(await db.Widgets.SingleAsync(widget => widget.Id == deleted.Id));
            await db.SaveChangesAsync();
        }

        await RotateChannelKeyAsync();

        await using WidgetTestDbContext after = _database.NewContext();
        Widget stored = await after
            .Widgets.IgnoreQueryFilters()
            .SingleAsync(widget => widget.Id == deleted.Id);
        stored.DeletedAt.Should().NotBeNull("a new key must not bring a deleted widget back");
        stored.OverlayToken.Should().NotBe(deleted.OverlayToken);
    }

    [Fact]
    public async Task Another_channel_keeps_every_address_including_one_in_its_grace_window()
    {
        await SeedChannelAsync(ChannelId, ChannelToken);
        await SeedWidgetAsync(ChannelId, "Alerts");
        await SeedChannelAsync(OtherChannelId, OtherChannelToken);
        Widget other = await SeedWidgetAsync(
            OtherChannelId,
            "Alerts",
            graceToken: "other-grace-token"
        );

        await RotateChannelKeyAsync();

        await using WidgetTestDbContext after = _database.NewContext();
        WidgetService lookup = NewWidgetService(after);
        string[] untouchedTokens = [OtherChannelToken, other.OverlayToken, "other-grace-token"];
        foreach (string untouchedToken in untouchedTokens)
        {
            OverlayTokenScope? scope = await lookup.ResolveOverlayScopeAsync(untouchedToken);
            scope!.BroadcasterId.Should().Be(OtherChannelId);
        }

        _eventBus.Published.Should().OnlyContain(rotated => rotated.BroadcasterId == ChannelId);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task A_new_key_announces_one_rotation_for_the_whole_channel(int widgetCount)
    {
        await SeedChannelAsync(ChannelId, ChannelToken);
        for (int number = 1; number <= widgetCount; number++)
            await SeedWidgetAsync(ChannelId, $"Widget {number}");

        await RotateChannelKeyAsync();

        _eventBus.Published.Should().ContainSingle().Which.BroadcasterId.Should().Be(ChannelId);
    }

    [Fact]
    public async Task A_deleted_channel_refuses_every_address_and_a_restored_one_accepts_the_same_ones()
    {
        await SeedChannelAsync(ChannelId, ChannelToken);
        Widget alerts = await SeedWidgetAsync(ChannelId, "Alerts", graceToken: "alerts-grace");
        await SeedChannelAsync(OtherChannelId, OtherChannelToken);
        Widget other = await SeedWidgetAsync(OtherChannelId, "Alerts");
        string[] addresses = [ChannelToken, alerts.OverlayToken, "alerts-grace"];

        await StampDeletedAsync(ChannelId, _clock.GetUtcNow().UtcDateTime);

        (await AcceptedAsync(addresses)).Should().BeEmpty("the channel is deleted");
        (await AcceptedAsync(other.OverlayToken)).Should().Equal(other.OverlayToken);

        await StampDeletedAsync(ChannelId, deletedAt: null);

        (await AcceptedAsync(addresses)).Should().Equal(addresses);
    }

    private async Task<List<string>> AcceptedAsync(params string[] tokens)
    {
        await using WidgetTestDbContext db = _database.NewContext();
        WidgetService lookup = NewWidgetService(db);
        List<string> accepted = [];
        foreach (string token in tokens)
        {
            OverlayTokenScope? scope = await lookup.ResolveOverlayScopeAsync(token);
            if (scope is not null)
                accepted.Add(token);
        }

        return accepted;
    }

    private async Task StampDeletedAsync(Guid channelId, DateTime? deletedAt)
    {
        await using WidgetTestDbContext db = _database.NewContext();
        Channel channel = await db
            .Channels.IgnoreQueryFilters()
            .SingleAsync(candidate => candidate.Id == channelId);
        channel.DeletedAt = deletedAt;
        await db.SaveChangesAsync();
    }

    private async Task<string> RotateChannelKeyAsync()
    {
        await using WidgetTestDbContext db = _database.NewContext();
        ChannelService channels = new(
            db,
            _clock,
            _eventBus,
            Substitute.For<IChannelRegistry>(),
            Substitute.For<ITwitchEventSubService>(),
            Substitute.For<IChatProvider>(),
            Substitute.For<IBuiltinResponseComposer>(),
            Substitute.For<IBotModeratorStatusService>(),
            Substitute.For<ISupportContactService>(),
            Substitute.For<IDeletedChannelAccessService>(),
            Substitute.For<IDeletedChannelPlanService>(),
            new(DeploymentMode.Saas)
        );

        Result<string> rotated = await channels.RotateOverlayTokenAsync(ChannelId.ToString());

        rotated.IsSuccess.Should().BeTrue(rotated.ErrorMessage);
        return rotated.Value;
    }

    private WidgetService NewWidgetService(WidgetTestDbContext db) =>
        new(
            db,
            new ConfigurationBuilder().Build(),
            _eventBus,
            Substitute.For<IWidgetBuildService>(),
            new WidgetSettingsSchemaProvider(),
            _clock,
            Substitute.For<IMusicService>(),
            Substitute.For<IScriptStorageService>(),
            new PipelineStepReferenceScanner(db),
            Substitute.For<IOverlayPresenceRegistry>(),
            Substitute.For<IPlaybackStateReader>()
        );

    private async Task SeedChannelAsync(Guid channelId, string overlayToken)
    {
        await using WidgetTestDbContext db = _database.NewContext();
        db.Channels.Add(
            new()
            {
                Id = channelId,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = overlayToken,
                Name = overlayToken,
                NameNormalized = overlayToken,
                OverlayToken = overlayToken,
            }
        );
        await db.SaveChangesAsync();
    }

    private async Task<Widget> SeedWidgetAsync(
        Guid channelId,
        string name,
        string? graceToken = null
    )
    {
        await using WidgetTestDbContext db = _database.NewContext();
        Widget widget = new()
        {
            BroadcasterId = channelId,
            Name = name,
            Framework = "vanilla",
            Source = "custom",
            IsEnabled = true,
            PreviousOverlayToken = graceToken,
            PreviousOverlayTokenExpiresAt = _clock.GetUtcNow().AddMinutes(10).UtcDateTime,
        };
        db.Widgets.Add(widget);
        await db.SaveChangesAsync();
        return widget;
    }
}
