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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Events;
using NomNomzBot.Domain.Obs.Entities;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Vts.Entities;
using NomNomzBot.Infrastructure.Obs.Transport;
using NomNomzBot.Infrastructure.Vts.Transport;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace NomNomzBot.Infrastructure.Tests.Integrations;

/// <summary>
/// A streamer who takes back all access is safe afterwards: every link of the channel is off, nothing more
/// is recorded, and the result says what is still left to do by hand. Runs the production registrations.
/// </summary>
public sealed class TakeBackAllAccessTests
{
    [Fact]
    public async Task Every_link_of_the_channel_is_off_and_another_channel_keeps_its_links()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid streamer = await harness.AddChannelAsync("streamer");
        Guid other = await harness.AddChannelAsync("other");
        foreach (Guid channelId in new[] { streamer, other })
        {
            await harness.AddOwnBotAsync(channelId);
            await harness.ConnectObsAsync(channelId);
            await harness.ConnectVtsAsync(channelId);
            await harness.ConnectSupporterAsync(channelId, "kofi", "webhook", "kofi-secret");
            await harness.AddOutboundWebhookAsync(channelId);
            await harness.AddCustomFeedAsync(channelId);
            await harness.AddInboundWebhookAsync(channelId);
        }
        string[] everyLink =
        [
            "own bot",
            "OBS",
            "VTube Studio",
            "supporter source",
            "outbound webhook",
            "custom feed",
            "inbound webhook",
        ];
        (await LinksThatAreOnAsync(harness, streamer)).Should().BeEquivalentTo(everyLink);

        ChannelTokenRevocationDto result = await harness.TakeBackAllAccessAsync(streamer);

        (await LinksThatAreOnAsync(harness, streamer)).Should().BeEmpty();
        (await LinksThatAreOnAsync(harness, other)).Should().BeEquivalentTo(everyLink);
        result.NotEnded.Should().BeEmpty();
    }

    [Fact]
    public async Task Nobody_speaks_in_the_channel_afterwards_until_the_streamer_picks_again()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid streamer = await harness.AddChannelAsync("streamer");
        Guid other = await harness.AddChannelAsync("other");

        await harness.TakeBackAllAccessAsync(streamer);

        await harness.InScopeAsync<IApplicationDbContext>(async database =>
        {
            Dictionary<Guid, string?> choices = await database
                .Channels.IgnoreQueryFilters()
                .ToDictionaryAsync(channel => channel.Id, channel => channel.BotChoice);
            choices[streamer].Should().BeNull();
            choices[other].Should().Be(AuthEnums.BotChoice.Shared);
        });
    }

    [Fact]
    public async Task The_stored_secrets_of_OBS_and_VTube_Studio_are_gone()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid streamer = await harness.AddChannelAsync("streamer");
        await harness.ConnectObsAsync(streamer);
        await harness.ConnectVtsAsync(streamer);

        await harness.TakeBackAllAccessAsync(streamer);

        await harness.InScopeAsync<IApplicationDbContext>(async database =>
        {
            ObsConnection obs = await database.ObsConnections.SingleAsync();
            obs.PasswordCipher.Should().BeNull();
            obs.BridgeToken.Should().BeNull();
            obs.BridgeTokenHash.Should().BeNull();
            VtsConnection vts = await database.VtsConnections.SingleAsync();
            vts.PluginTokenCipher.Should().BeNull();
            vts.BridgeToken.Should().BeNull();
            vts.BridgeTokenHash.Should().BeNull();
        });
    }

    [Fact]
    public async Task An_open_OBS_and_VTube_Studio_session_is_closed()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid streamer = await harness.AddChannelAsync("streamer");
        await harness.ConnectObsAsync(streamer);
        await harness.ConnectVtsAsync(streamer);
        DirectObsTransport obs = harness.Singleton<DirectObsTransport>();
        DirectVtsTransport vts = harness.Singleton<DirectVtsTransport>();
        Result obsOpened = await obs.ConnectAsync(streamer);
        obsOpened.IsSuccess.Should().BeTrue(obsOpened.ErrorMessage);
        Result<string> vtsAnswered = await vts.RequestAsync(streamer, "APIStateRequest", null);
        vtsAnswered.IsSuccess.Should().BeTrue(vtsAnswered.ErrorMessage);

        await harness.TakeBackAllAccessAsync(streamer);

        obs.IsConnected(streamer).Should().BeFalse();
        Result<string> vtsAfter = await vts.RequestAsync(streamer, "APIStateRequest", null);
        vtsAfter.ErrorCode.Should().Be("VTS_DISABLED");
    }

    [Fact]
    public async Task A_correctly_signed_supporter_call_records_nothing_afterwards()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid streamer = await harness.AddChannelAsync("streamer");
        string patreon = await ConnectWebhookSourceAsync(
            harness,
            streamer,
            "patreon",
            ChannelAccessHarness.PatreonSecret
        );
        string shopify = await ConnectWebhookSourceAsync(
            harness,
            streamer,
            "shopify",
            ChannelAccessHarness.ShopifySecret
        );
        await harness.ConnectSupporterAsync(streamer, "treatstream", "socket", "treat-key");
        await harness.PostPatreonPledgeAsync(patreon, "member-1");
        await harness.PostShopifyOrderAsync(shopify, 9001);
        await harness.ReceiveTreatAsync(streamer, "2026-12-01 12:00:00");
        (await harness.SupporterEventCountAsync(streamer))
            .Should()
            .Be(3, "all three sources record while they are connected");

        await harness.TakeBackAllAccessAsync(streamer);
        await harness.PostPatreonPledgeAsync(patreon, "member-2");
        await harness.PostShopifyOrderAsync(shopify, 9002);
        await harness.ReceiveTreatAsync(streamer, "2026-12-01 13:00:00");

        (await harness.SupporterEventCountAsync(streamer)).Should().Be(3);
    }

    [Fact]
    public async Task A_supporter_source_connects_again_like_the_first_time()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid streamer = await harness.AddChannelAsync("streamer");
        string firstAddress = await ConnectWebhookSourceAsync(
            harness,
            streamer,
            "patreon",
            ChannelAccessHarness.PatreonSecret
        );
        await harness.TakeBackAllAccessAsync(streamer);

        string newAddress = await ConnectWebhookSourceAsync(
            harness,
            streamer,
            "patreon",
            ChannelAccessHarness.PatreonSecret
        );
        await harness.PostPatreonPledgeAsync(firstAddress, "member-old-address");
        await harness.PostPatreonPledgeAsync(newAddress, "member-new-address");

        newAddress.Should().NotBe(firstAddress);
        (await harness.SupporterEventCountAsync(streamer))
            .Should()
            .Be(1, "only the new address records");
    }

    [Fact]
    public async Task The_result_separates_ended_at_the_service_refused_and_remove_by_hand()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid streamer = await harness.AddChannelAsync("streamer");
        await harness.ConnectProviderAsync(streamer, AuthEnums.IntegrationProvider.Twitch);
        await harness.ConnectProviderAsync(streamer, AuthEnums.IntegrationProvider.Kick);
        await harness.ConnectProviderAsync(streamer, AuthEnums.IntegrationProvider.Spotify);
        await harness.AddDiscordServerAsync(streamer);
        await harness.ConnectSupporterAsync(streamer, "kofi", "webhook", "kofi-secret");
        await harness.ConnectVtsAsync(streamer);
        await harness.AddTtsKeysAsync(streamer);

        ChannelTokenRevocationDto result = await harness.TakeBackAllAccessAsync(streamer);

        result.EndedAtService.Should().BeEquivalentTo(["twitch", "discord"]);
        result.ProviderRevokeFailures.Should().BeEquivalentTo(["kick"]);
        result
            .RemoveByHand.Should()
            .BeEquivalentTo([
                "spotify",
                "kofi",
                "vts",
                "azure_tts",
                "elevenlabs",
                "discord_server",
            ]);
        result.NotEnded.Should().BeEmpty();
        result
            .ConnectionsRevoked.Should()
            .Be(4, "the Discord server and its stored connection are one link");
    }

    [Fact]
    public async Task Stored_app_details_and_keys_are_gone_and_API_keys_stop_working()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid streamer = await harness.AddChannelAsync("streamer");
        await harness.AddLegacyServiceAsync(streamer);
        await harness.AddTtsKeysAsync(streamer);
        await harness.AddOwnSpotifyAppAsync(streamer);
        await harness.AddAutomationKeyAsync(streamer, "api-key-secret");
        (await ApiKeyWorksAsync(harness, "api-key-secret")).Should().BeTrue();

        await harness.TakeBackAllAccessAsync(streamer);

        await harness.InScopeAsync<IApplicationDbContext>(async database =>
        {
            Service service = await database.Services.SingleAsync(row =>
                row.BroadcasterId == streamer
            );
            service.ClientId.Should().BeNull();
            service.ClientSecret.Should().BeNull();
            service.AccessToken.Should().BeNull();
            service.RefreshToken.Should().BeNull();
            service.Enabled.Should().BeFalse();
            TtsConfig tts = await database.TtsConfigs.SingleAsync();
            tts.AzureApiKeyCipher.Should().BeNull();
            tts.ElevenLabsApiKeyCipher.Should().BeNull();
            bool keepsSpotifyApp = await database.Configurations.AnyAsync(row =>
                row.BroadcasterId == streamer && row.Key.StartsWith("spotify.client_")
            );
            keepsSpotifyApp.Should().BeFalse();
        });
        (await ApiKeyWorksAsync(harness, "api-key-secret")).Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task One_part_that_fails_is_named_and_never_stops_the_rest(bool throws)
    {
        IDiscordGuildService discord = Substitute.For<IDiscordGuildService>();
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync(services =>
            services.AddSingleton(discord)
        );
        Guid streamer = await harness.AddChannelAsync("streamer");
        await harness.AddDiscordServerAsync(streamer);
        await harness.AddOwnBotAsync(streamer);
        await harness.ConnectObsAsync(streamer);
        await harness.AddAutomationKeyAsync(streamer, "api-key-secret");
        if (throws)
            discord
                .DisconnectAsync(default, default)
                .ThrowsAsyncForAnyArgs(new InvalidOperationException("database is locked"));
        else
            discord
                .DisconnectAsync(default, default)
                .ReturnsForAnyArgs(Result.Failure("not now", "UNAVAILABLE"));

        ChannelTokenRevocationDto result = await harness.TakeBackAllAccessAsync(streamer);

        result.NotEnded.Should().BeEquivalentTo(["discord"]);
        (await LinksThatAreOnAsync(harness, streamer)).Should().BeEmpty();
        (await ApiKeyWorksAsync(harness, "api-key-secret")).Should().BeFalse();
    }

    /// <summary>The history writes on its own connection, so an open transaction on SQLite would lock it out.</summary>
    [Fact]
    public async Task Disconnecting_a_Discord_server_is_kept_in_the_history()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid streamer = await harness.AddChannelAsync("streamer");
        await harness.AddDiscordServerAsync(streamer);

        await harness.InScopeAsync<IServiceProvider>(async services =>
        {
            Guid linkId = await services
                .GetRequiredService<IApplicationDbContext>()
                .DiscordGuildConnections.Select(link => link.Id)
                .SingleAsync();
            Result left = await services
                .GetRequiredService<IDiscordGuildService>()
                .DisconnectAsync(streamer, linkId);
            left.IsSuccess.Should().BeTrue(left.ErrorMessage);
        });

        int kept = await harness.InScopeAsync<IApplicationDbContext, int>(database =>
            database.EventJournals.CountAsync(row =>
                row.EventType == nameof(IntegrationDisconnectedEvent)
            )
        );
        kept.Should().Be(1);
    }

    private static async Task<string> ConnectWebhookSourceAsync(
        ChannelAccessHarness harness,
        Guid channelId,
        string source,
        string secret
    )
    {
        string? token = await harness.ConnectSupporterAsync(channelId, source, "webhook", secret);
        return token ?? throw new InvalidOperationException($"{source} has no inbound address.");
    }

    private static Task<bool> ApiKeyWorksAsync(ChannelAccessHarness harness, string secret) =>
        harness.InScopeAsync<IAutomationTokenAuthenticator, bool>(async authenticator =>
            (await authenticator.AuthenticateAsync(secret)).IsSuccess
        );

    private static Task<List<string>> LinksThatAreOnAsync(
        ChannelAccessHarness harness,
        Guid channelId
    ) =>
        harness.InScopeAsync<IApplicationDbContext, List<string>>(async database =>
        {
            Dictionary<string, bool> links = new()
            {
                ["own bot"] = await database.ChannelBotAuthorizations.AnyAsync(row =>
                    row.BroadcasterId == channelId && row.IsActive
                ),
                ["OBS"] = await database.ObsConnections.AnyAsync(row =>
                    row.BroadcasterId == channelId && row.IsEnabled
                ),
                ["VTube Studio"] = await database.VtsConnections.AnyAsync(row =>
                    row.BroadcasterId == channelId && row.IsEnabled
                ),
                ["supporter source"] = await database.SupporterConnections.AnyAsync(row =>
                    row.BroadcasterId == channelId && row.IsEnabled
                ),
                ["outbound webhook"] = await database.OutboundWebhookEndpoints.AnyAsync(row =>
                    row.BroadcasterId == channelId && row.IsEnabled
                ),
                ["custom feed"] = await database.CustomDataSources.AnyAsync(row =>
                    row.BroadcasterId == channelId && row.IsEnabled
                ),
                ["inbound webhook"] = await database.InboundWebhookEndpoints.AnyAsync(row =>
                    row.BroadcasterId == channelId && row.IsEnabled && row.Name == "inbound"
                ),
            };
            return [.. links.Where(link => link.Value).Select(link => link.Key)];
        });
}
