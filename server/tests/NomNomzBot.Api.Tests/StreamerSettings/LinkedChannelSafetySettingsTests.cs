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
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Domain.Identity.Enums;
using Record = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Api.Tests.StreamerSettings;

/// <summary>
/// A streamer has one set of safety settings. The dashboard reads and saves that set whichever of the
/// streamer's channels is selected, and only for a person with the right on the main (Twitch) channel.
/// </summary>
public sealed class LinkedChannelSafetySettingsTests : IAsyncLifetime
{
    private StreamerSettingsHost _host = null!;

    public static TheoryData<string> Settings => [.. SafetySetting.All.Select(row => row.Name)];

    public async Task InitializeAsync() => _host = await StreamerSettingsHost.StartAsync();

    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Theory]
    [MemberData(nameof(Settings))]
    public async Task A_save_on_a_linked_channel_changes_the_one_set_the_bot_uses(string name)
    {
        SafetySetting setting = SafetySetting.Named(name);
        // Also fills the bot's caches with the old value, so a stale cache fails below.
        (await _host.BotAppliesAsync(setting, StreamerSettingsHost.Main))
            .Should()
            .BeFalse();
        (await _host.BotAppliesAsync(setting, StreamerSettingsHost.Kick)).Should().BeFalse();

        await SaveAsync(setting, StreamerSettingsHost.Owner, StreamerSettingsHost.Kick);
        await _host.DeliverConfigChangesAsync();

        (await CountAsync(setting, StreamerSettingsHost.Main)).Should().BePositive();
        (await CountAsync(setting, StreamerSettingsHost.Kick)).Should().Be(0);
        (await CountAsync(setting, StreamerSettingsHost.YouTube)).Should().Be(0);
        (await _host.BotAppliesAsync(setting, StreamerSettingsHost.Main)).Should().BeTrue();
        (await _host.BotAppliesAsync(setting, StreamerSettingsHost.Kick)).Should().BeTrue();
        (await _host.BotAppliesAsync(setting, StreamerSettingsHost.YouTube)).Should().BeTrue();
        _host
            .ConfigChanges()
            .Should()
            .OnlyContain(change => change.BroadcasterId == StreamerSettingsHost.Main);
    }

    [Theory]
    [MemberData(nameof(Settings))]
    public async Task Every_channel_of_the_streamer_shows_the_same_saved_set(string name)
    {
        SafetySetting setting = SafetySetting.Named(name);
        await SaveAsync(setting, StreamerSettingsHost.Owner, StreamerSettingsHost.Main);

        string main = await ReadAsync(
            setting,
            StreamerSettingsHost.Owner,
            StreamerSettingsHost.Main
        );
        main.Should().Contain(setting.SavedMark);
        (await ReadAsync(setting, StreamerSettingsHost.Owner, StreamerSettingsHost.Kick))
            .Should()
            .Be(main);
        (await ReadAsync(setting, StreamerSettingsHost.Owner, StreamerSettingsHost.YouTube))
            .Should()
            .Be(main);
    }

    [Theory]
    [MemberData(nameof(Settings))]
    public async Task A_right_on_the_linked_channel_alone_is_refused_and_stores_nothing(string name)
    {
        SafetySetting setting = SafetySetting.Named(name);

        HttpResponseMessage read = await _host.SendAsync(
            StreamerSettingsHost.LinkedHelper,
            StreamerSettingsHost.Kick,
            HttpMethod.Get,
            setting.Path
        );
        HttpResponseMessage save = await _host.SendAsync(
            StreamerSettingsHost.LinkedHelper,
            StreamerSettingsHost.Kick,
            setting.SaveMethod,
            setting.SavePath,
            setting.Body
        );

        await ShouldNameTheMainChannelAsync(read);
        await ShouldNameTheMainChannelAsync(save);
        (await CountAsync(setting, StreamerSettingsHost.Main)).Should().Be(0);
        (await CountAsync(setting, StreamerSettingsHost.Kick)).Should().Be(0);
        _host.ConfigChanges().Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Settings))]
    public async Task A_right_on_the_main_channel_works_from_a_linked_channel(string name)
    {
        SafetySetting setting = SafetySetting.Named(name);

        await SaveAsync(setting, StreamerSettingsHost.MainHelper, StreamerSettingsHost.YouTube);

        (await ReadAsync(setting, StreamerSettingsHost.MainHelper, StreamerSettingsHost.YouTube))
            .Should()
            .Contain(setting.SavedMark);
        (await CountAsync(setting, StreamerSettingsHost.Main)).Should().BePositive();
        (await CountAsync(setting, StreamerSettingsHost.YouTube)).Should().Be(0);
    }

    [Theory]
    [MemberData(nameof(Settings))]
    public async Task A_stranger_reaches_no_channel_and_keeps_an_own_set(string name)
    {
        SafetySetting setting = SafetySetting.Named(name);

        foreach (Guid channel in new[] { StreamerSettingsHost.Main, StreamerSettingsHost.Kick })
        {
            HttpResponseMessage save = await _host.SendAsync(
                StreamerSettingsHost.Stranger,
                channel,
                setting.SaveMethod,
                setting.SavePath,
                setting.Body
            );
            save.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        (await CountAsync(setting, StreamerSettingsHost.Main)).Should().Be(0);
        (await CountAsync(setting, StreamerSettingsHost.Kick)).Should().Be(0);

        await SaveAsync(setting, StreamerSettingsHost.Owner, StreamerSettingsHost.Kick);
        (await CountAsync(setting, StreamerSettingsHost.StrangerMain)).Should().Be(0);
        (await _host.BotAppliesAsync(setting, StreamerSettingsHost.StrangerMain))
            .Should()
            .BeFalse();
    }

    [Theory]
    [MemberData(nameof(Settings))]
    public async Task A_streamer_without_a_Twitch_channel_keeps_the_settings_on_that_channel(
        string name
    )
    {
        SafetySetting setting = SafetySetting.Named(name);

        await SaveAsync(setting, StreamerSettingsHost.Solo, StreamerSettingsHost.SoloKick);

        (await CountAsync(setting, StreamerSettingsHost.SoloKick)).Should().BePositive();
        (await _host.BotAppliesAsync(setting, StreamerSettingsHost.SoloKick)).Should().BeTrue();
        (await ReadAsync(setting, StreamerSettingsHost.Solo, StreamerSettingsHost.SoloKick))
            .Should()
            .Contain(setting.SavedMark);
    }

    [Fact]
    public async Task A_refusal_on_the_Twitch_channel_itself_keeps_its_own_words()
    {
        HttpResponseMessage response = await _host.SendAsync(
            StreamerSettingsHost.LinkedHelper,
            StreamerSettingsHost.Main,
            HttpMethod.Get,
            "moderation/automod"
        );

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        JsonNode body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        body["detail"]!
            .GetValue<string>()
            .Should()
            .Be(
                "'moderation:automod:read' needs the Moderator role in this channel; you hold Everyone."
            );
    }

    [Fact]
    public async Task A_suspended_main_channel_closes_the_settings_from_a_linked_channel_too()
    {
        await _host.ChangeAsync(async db =>
            (await db.Channels.SingleAsync(row => row.Id == StreamerSettingsHost.Main)).Status =
                AuthEnums.ChannelStatus.Suspended
        );

        HttpResponseMessage response = await _host.SendAsync(
            StreamerSettingsHost.Owner,
            StreamerSettingsHost.Kick,
            HttpMethod.Get,
            "moderation/automod"
        );

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        JsonNode body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        body["code"]!.GetValue<string>().Should().Be("CHANNEL_SUSPENDED");
    }

    [Fact]
    public async Task An_unknown_channel_is_refused()
    {
        HttpResponseMessage response = await _host.SendAsync(
            StreamerSettingsHost.Owner,
            Guid.CreateVersion7(),
            HttpMethod.Get,
            "moderation/automod",
            loginChannelId: StreamerSettingsHost.Main
        );

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_rule_deleted_from_a_linked_channel_is_logged_on_the_main_channel_with_the_person()
    {
        SafetySetting rules = SafetySetting.Named("moderation rules");
        await SaveAsync(rules, StreamerSettingsHost.Owner, StreamerSettingsHost.Main);
        int ruleId = await _host.ReadAsync(db =>
            db.Records.IgnoreQueryFilters()
                .Where(row => row.RecordType == "moderation_rule")
                .Select(row => row.Id)
                .SingleAsync()
        );

        HttpResponseMessage response = await _host.SendAsync(
            StreamerSettingsHost.MainHelper,
            StreamerSettingsHost.Kick,
            HttpMethod.Delete,
            $"{rules.Path}/{ruleId}"
        );

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        Record audit = await _host.ReadAsync(db =>
            db.Records.IgnoreQueryFilters()
                .SingleAsync(row => row.RecordType == "moderation_rule_action")
        );
        audit.BroadcasterId.Should().Be(StreamerSettingsHost.Main);
        audit.UserId.Should().Be(StreamerSettingsHost.MainHelper.ToString());
        audit.Data.Should().Contain("rule_deleted").And.Contain("shared rule");
        _host
            .ConfigChanges()
            .Should()
            .ContainSingle(change => change.Action == "deleted")
            .Which.BroadcasterId.Should()
            .Be(StreamerSettingsHost.Main);
    }

    [Fact]
    public async Task An_action_stays_on_the_selected_channel()
    {
        // The offense count of a viewer belongs to the selected chat, so the linked right is enough here.
        HttpResponseMessage response = await _host.SendAsync(
            StreamerSettingsHost.LinkedHelper,
            StreamerSettingsHost.Kick,
            HttpMethod.Post,
            $"moderation/escalation/users/{StreamerSettingsHost.Stranger}/reset"
        );

        response.StatusCode.Should().NotBe(HttpStatusCode.Forbidden);
    }

    private async Task SaveAsync(SafetySetting setting, Guid caller, Guid channel)
    {
        HttpResponseMessage response = await _host.SendAsync(
            caller,
            channel,
            setting.SaveMethod,
            setting.SavePath,
            setting.Body
        );
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());
    }

    private async Task<string> ReadAsync(SafetySetting setting, Guid caller, Guid channel)
    {
        HttpResponseMessage response = await _host.SendAsync(
            caller,
            channel,
            HttpMethod.Get,
            setting.Path
        );
        string body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return body;
    }

    private Task<int> CountAsync(SafetySetting setting, Guid channel) =>
        _host.ReadAsync(db => setting.CountRows(db, channel));

    private static async Task ShouldNameTheMainChannelAsync(HttpResponseMessage response)
    {
        string text = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, text);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        JsonNode body = JsonNode.Parse(text)!;
        body["code"]!.GetValue<string>().Should().Be("FORBIDDEN_ACTION");
        body["heldRole"]!.GetValue<string>().Should().Be("Everyone");
        body["detail"]!
            .GetValue<string>()
            .Should()
            .Contain($"main channel, {StreamerSettingsHost.MainName}");
    }
}
