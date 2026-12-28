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

using System.Text.Json;
using FluentAssertions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.PipelineActions;

/// <summary>
/// WP-DOC-206: a pipeline step changes the chat room only when it is told exactly what to change, and only what it
/// is told. The real room service runs on a signed-up channel; the calls to the platform are the fakes.
/// </summary>
public sealed class RoomStepTests : IDisposable
{
    private const string TwitchChannelId = "1001";
    private static readonly Guid Tenant = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e624c01");
    private static readonly Guid Owner = Guid.Parse("019f2802-5c77-7dc8-b6f6-000000000c02");
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly AppDbContext _db = SqliteAppDbContext.Open();
    private readonly IModerationService _moderation = Substitute.For<IModerationService>();
    private readonly ITwitchChatApi _chat = Substitute.For<ITwitchChatApi>();
    private readonly ILockdownService _lockdown = Substitute.For<ILockdownService>();
    private readonly ITwitchModerationApi _twitchModeration =
        Substitute.For<ITwitchModerationApi>();

    public void Dispose() => _db.Dispose();

    // The nearest level of a wrong value can be 0, which turns AutoMod off.
    [Theory]
    [InlineData("")]
    [InlineData("{args.1}")]
    [InlineData("-1")]
    [InlineData("5")]
    [InlineData("0.4")]
    public async Task SetAutomodLevel_WithoutAValidLevel_LeavesAutoModAlone(string level)
    {
        SetAutomodLevelAction step = new(RoomOf(AuthEnums.Platform.Twitch));

        ActionResult result = await step.ExecuteAsync(
            Run(),
            Step("set_automod_level", new() { ["automod_level"] = level })
        );

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        _twitchModeration.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData("  ", "SlowMode")]
    [InlineData("raid", null)]
    public async Task StartLockdown_WithoutAReasonOrASetting_DoesNothing(
        string reason,
        string? control
    )
    {
        StartLockdownAction step = new(RoomOf(AuthEnums.Platform.Twitch), TimeProvider.System);
        string[] controls = control is null ? [] : [control];

        ActionResult result = await step.ExecuteAsync(
            Run(),
            Step("start_lockdown", new() { ["reason"] = reason, ["controls"] = controls })
        );

        result.Succeeded.Should().BeFalse();
        _lockdown.ReceivedCalls().Should().BeEmpty();
    }

    // Only Twitch can be tightened: a lockdown elsewhere would only silence the stream's own alerts.
    [Fact]
    public async Task StartLockdown_OnAKickChannel_DoesNothing()
    {
        StartLockdownAction step = new(RoomOf(AuthEnums.Platform.Kick), TimeProvider.System);

        ActionResult result = await step.ExecuteAsync(
            Run(),
            Step(
                "start_lockdown",
                new() { ["reason"] = "raid", ["controls"] = new[] { "SlowMode" } }
            )
        );

        result.ErrorCode.Should().Be("NOT_SUPPORTED");
        _lockdown.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task StartLockdown_WhenTwitchRefusesEverySetting_IsAFailure()
    {
        _lockdown
            .EngageAsync(
                Tenant,
                AuthEnums.Platform.Twitch,
                "manual: raid",
                Arg.Any<IReadOnlyCollection<LockdownControl>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(WindowThatRefused(LockdownControl.SlowMode)));
        StartLockdownAction step = new(RoomOf(AuthEnums.Platform.Twitch), TimeProvider.System);

        ActionResult result = await step.ExecuteAsync(
            Run(),
            Step(
                "start_lockdown",
                new() { ["reason"] = "raid", ["controls"] = new[] { "SlowMode" } }
            )
        );

        result.Succeeded.Should().BeFalse("chat is still open");
        result.ErrorCode.Should().Be("LOCKDOWN_NOT_APPLIED");
    }

    [Fact]
    public async Task ExtendLockdown_WithoutARunningOne_FailsAndNeverStartsOne()
    {
        _lockdown
            .AddTimeAsync(Tenant, AuthEnums.Platform.Twitch, Arg.Any<CancellationToken>())
            .Returns(
                Result.Failure<LockdownWindowStatus>(
                    "No lockdown window is active here.",
                    "NOT_FOUND"
                )
            );
        ExtendLockdownAction step = new(RoomOf(AuthEnums.Platform.Twitch), TimeProvider.System);

        ActionResult result = await step.ExecuteAsync(Run(), Step("extend_lockdown", new()));

        result.ErrorCode.Should().Be("NOT_FOUND");
        _lockdown.ReceivedCalls().Should().ContainSingle("only the extension is asked");
    }

    [Theory]
    [InlineData("")]
    [InlineData("{args}")]
    public async Task SetBlockedTerm_WithoutAWord_DoesNothing(string term)
    {
        SetBlockedTermAction step = new(RoomOf(AuthEnums.Platform.Twitch));

        ActionResult result = await step.ExecuteAsync(
            Run(),
            Step("set_blocked_term", new() { ["term"] = term, ["change"] = "add" })
        );

        result.Succeeded.Should().BeFalse();
        _moderation.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(ModeChanges))]
    public async Task SetChatMode_SendsOnlyTheChosenMode(
        string mode,
        string state,
        UpdateChatSettingsRequest expected
    )
    {
        SetChatModeAction step = new(RoomOf(AuthEnums.Platform.Twitch));
        _chat
            .UpdateChatSettingsAsync(
                Arg.Any<Guid>(),
                Arg.Any<UpdateChatSettingsRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<TwitchChatSettings>("not read here", "TEST"));

        await step.ExecuteAsync(
            Run(),
            Step(
                "set_chat_mode",
                new()
                {
                    ["mode"] = mode,
                    ["state"] = state,
                    ["slow_seconds"] = 500,
                    ["follow_minutes"] = 10,
                }
            )
        );

        await _chat
            .Received(1)
            .UpdateChatSettingsAsync(Tenant, expected, Arg.Any<CancellationToken>());
    }

    public static TheoryData<string, string, UpdateChatSettingsRequest> ModeChanges =>
        new()
        {
            { "slow", "on", new(SlowMode: true, SlowModeWaitTime: 120) },
            { "slow", "off", new(SlowMode: false) },
            { "followers", "on", new(FollowerMode: true, FollowerModeDuration: 10) },
            { "followers", "off", new(FollowerMode: false) },
            { "subscribers", "on", new(SubscriberMode: true) },
            { "emotes", "off", new(EmoteMode: false) },
        };

    private PipelineRoomService RoomOf(string provider)
    {
        _db.Channels.Add(
            new()
            {
                Id = Tenant,
                TwitchChannelId = TwitchChannelId,
                OwnerUserId = Owner,
                IsOnboarded = true,
                Name = "c",
                NameNormalized = "c",
                Provider = provider,
            }
        );
        OwnerTwitchTokenSeed.Add(_db, Owner, TwitchChannelId, TwitchLoginRole.Broadcaster);
        _db.SaveChanges();

        return new(
            _db,
            _moderation,
            Substitute.For<IModerationListService>(),
            _chat,
            _lockdown,
            new ActingModeratorResolverService(_db, Substitute.For<IModeratorChatReaders>()),
            _twitchModeration
        );
    }

    private static LockdownWindowStatus WindowThatRefused(LockdownControl refused) =>
        new(
            Guid.NewGuid(),
            AuthEnums.Platform.Twitch,
            "manual: raid",
            Now,
            Now.AddMinutes(15),
            EndedAt: null,
            RestoredAt: null,
            Engaged: [],
            Unavailable: [],
            ApplyFailed: [refused],
            RestorationFailed: []
        );

    private static ActionDefinition Step(string type, Dictionary<string, object> fields) =>
        new()
        {
            Type = type,
            Parameters = fields.ToDictionary(
                field => field.Key,
                field => JsonSerializer.SerializeToElement(field.Value)
            ),
        };

    private static PipelineExecutionContext Run() =>
        new()
        {
            BroadcasterId = Tenant,
            TriggeredByUserId = "mod-1",
            TriggeredByDisplayName = "Mod",
            MessageId = "msg-1",
            RawMessage = "!room",
        };
}
