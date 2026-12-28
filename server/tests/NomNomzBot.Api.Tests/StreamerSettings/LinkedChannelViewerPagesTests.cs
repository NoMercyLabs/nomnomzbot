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

using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Platform;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.ViewerData.Dtos;
using NomNomzBot.Application.ViewerData.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.ViewerData;
using NSubstitute;

namespace NomNomzBot.Api.Tests.StreamerSettings;

/// <summary>
/// The saved viewer data, the shoutout texts for one person and the client flags belong to the streamer:
/// whichever linked channel is selected, the page works on the main channel.
/// </summary>
public sealed class LinkedChannelViewerPagesTests : IAsyncLifetime
{
    private const string KickOnlyId = "777";
    private const string UnknownTwitchId = "424242";

    private StreamerSettingsHost _host = null!;

    public async Task InitializeAsync() =>
        _host = await StreamerSettingsHost.StartAsync(RegisterPages);

    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Viewer_data_saved_from_a_linked_channel_lands_on_the_main_channel()
    {
        HttpResponseMessage saved = await SaveDataAsync(
            StreamerSettingsHost.Owner,
            StreamerSettingsHost.Kick
        );
        HttpResponseMessage refused = await SaveDataAsync(
            StreamerSettingsHost.LinkedHelper,
            StreamerSettingsHost.Kick
        );

        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _host.ReadAsync(db => db.ViewerData.Select(row => row.BroadcasterId).ToListAsync()))
            .Should()
            .Equal(StreamerSettingsHost.Main);
    }

    [Fact]
    public async Task A_shoutout_text_saved_from_a_linked_channel_lands_on_the_main_channel()
    {
        HttpResponseMessage saved = await SaveTextAsync(
            StreamerSettingsHost.Owner,
            StreamerSettingsHost.YouTube,
            UnknownTwitchId
        );
        HttpResponseMessage refused = await SaveTextAsync(
            StreamerSettingsHost.Stranger,
            StreamerSettingsHost.Kick,
            UnknownTwitchId
        );

        saved
            .StatusCode.Should()
            .Be(HttpStatusCode.NoContent, await saved.Content.ReadAsStringAsync());
        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await TextChannelsAsync()).Should().Equal(StreamerSettingsHost.Main);
        HttpResponseMessage list = await _host.SendAsync(
            StreamerSettingsHost.MainHelper,
            StreamerSettingsHost.Kick,
            HttpMethod.Get,
            "moderation/shoutout-overrides"
        );
        (await ReadAsync<List<ModerationController.ShoutoutOverrideDto>>(list))
            .Should()
            .Equal(new ModerationController.ShoutoutOverrideDto(UnknownTwitchId, "Friend", "Hi!"));
    }

    [Fact]
    public async Task A_shoutout_text_for_the_id_of_a_Kick_account_is_refused_and_not_saved()
    {
        await _host.ChangeAsync(async db =>
        {
            db.UserIdentities.Add(
                new()
                {
                    UserId = StreamerSettingsHost.Solo,
                    Provider = AuthEnums.Platform.Kick,
                    ProviderUserId = KickOnlyId,
                    ProviderUsername = "solo",
                }
            );
            await db.SaveChangesAsync();
        });

        HttpResponseMessage refused = await SaveTextAsync(
            StreamerSettingsHost.Owner,
            StreamerSettingsHost.Main,
            KickOnlyId
        );

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("not a Twitch id");
        (await TextChannelsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task A_client_flag_of_the_main_channel_is_on_in_a_linked_channel_and_off_for_a_stranger()
    {
        await _host.ChangeAsync(async db =>
        {
            FeatureFlag flag = new() { Key = ClientVisibleFlags.VisualEditor };
            db.FeatureFlags.Add(flag);
            db.FeatureFlagOverrides.Add(
                new()
                {
                    FeatureFlagId = flag.Id,
                    BroadcasterId = StreamerSettingsHost.Main,
                    IsEnabled = true,
                }
            );
            await db.SaveChangesAsync();
        });

        (await FlagsAsync(StreamerSettingsHost.Owner, StreamerSettingsHost.Kick))
            .Should()
            .Equal(new ClientFlagDto(ClientVisibleFlags.VisualEditor, Enabled: true));
        (await FlagsAsync(StreamerSettingsHost.Stranger, StreamerSettingsHost.StrangerMain))
            .Should()
            .Equal(new ClientFlagDto(ClientVisibleFlags.VisualEditor, Enabled: false));
    }

    // The path names a viewer, not a channel, so the dashboard sends the selected channel in a header.
    private Task<HttpResponseMessage> SaveDataAsync(Guid caller, Guid channel) =>
        _host.SendAsync(
            caller,
            channel,
            HttpMethod.Put,
            $"/api/v1/viewers/{StreamerSettingsHost.Solo.ToString("N")[^10..]}/data/game",
            new SetViewerDatumRequest("Peak")
        );

    private Task<HttpResponseMessage> SaveTextAsync(Guid caller, Guid channel, string targetId) =>
        _host.SendAsync(
            caller,
            channel,
            HttpMethod.Put,
            "moderation/shoutout-overrides",
            new ModerationController.UpsertShoutoutOverrideRequest(targetId, "Friend", "Hi!")
        );

    private Task<List<Guid>> TextChannelsAsync() =>
        _host.ReadAsync(db => db.ShoutoutOverrides.Select(row => row.BroadcasterId).ToListAsync());

    private async Task<List<ClientFlagDto>> FlagsAsync(Guid caller, Guid channel)
    {
        HttpResponseMessage answer = await _host.SendAsync(
            caller,
            channel,
            HttpMethod.Get,
            "client-flags"
        );
        return await ReadAsync<List<ClientFlagDto>>(answer);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage answer)
    {
        answer.StatusCode.Should().Be(HttpStatusCode.OK, await answer.Content.ReadAsStringAsync());
        StatusResponseDto<T>? body = await answer.Content.ReadFromJsonAsync<StatusResponseDto<T>>();
        return body!.Data!;
    }

    private static void RegisterPages(IServiceCollection services)
    {
        services.AddScoped<IViewerDataService, ViewerDataService>();
        services.AddScoped<IFeatureFlagService, FeatureFlagService>();
        services.AddSingleton<IFeatureFlagCacheService, FeatureFlagCacheService>();
        services.AddSingleton(Substitute.For<IBillingTierService>());
        ITemplateHelperValidator everyTextIsFine = Substitute.For<ITemplateHelperValidator>();
        everyTextIsFine
            .Validate(Arg.Any<string>(), Arg.Any<TemplateHelperContext>())
            .Returns(Result.Success());
        services.AddSingleton(everyTextIsFine);
    }
}
