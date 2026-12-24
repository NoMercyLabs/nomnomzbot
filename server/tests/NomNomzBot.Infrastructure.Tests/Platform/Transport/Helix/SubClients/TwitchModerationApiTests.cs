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
using Microsoft.AspNetCore.Http;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Platform.Transport.Helix.SubClients;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix.SubClients.Fakes;

namespace NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix.SubClients;

/// <summary>
/// Behavioural tests for the Moderation sub-client: each method resolves the tenant Guid to the Twitch id,
/// gates on the required scope, and builds the exact Helix request (verb / path / auth / query / body). Most
/// endpoints require both <c>broadcaster_id</c> and <c>moderator_id</c> set to the resolved id; the tests
/// assert that. The capturing transport lets us check the request shape and short-circuits with no HTTP.
/// </summary>
public class TwitchModerationApiTests
{
    private static readonly Guid Tenant = Guid.Parse("0195e0d2-4444-7444-8444-000000000004");
    private const string TwitchId = "44322889";
    private const string TargetId = "9999";

    // The RAW Twitch id of a DIFFERENT channel the operator moderates — proves broadcaster_id is passed straight
    // through (never resolved from a Guid) while moderator_id is the operator's own resolved id (TwitchId). The stub
    // identity resolver maps the operator's user Guid (Tenant) to TwitchId, so Tenant doubles as the operator here.
    private const string OperatorChannel = "55443322";

    private static TwitchModerationApi Build(
        CapturingHelixTransport transport,
        params string[] scopes
    ) => Build(transport, new BotModerationMarks(TimeProvider.System), null, scopes);

    private static TwitchModerationApi Build(
        CapturingHelixTransport transport,
        IBotModerationMarks marks,
        HttpContext? request,
        params string[] scopes
    ) =>
        new(
            transport,
            new StubIdentityResolver(Tenant, TwitchId),
            new StubScopeTokenResolver(scopes),
            new HttpContextAccessor { HttpContext = request },
            marks
        );

    private static TwitchModerationApi BanReady(IBotModerationMarks marks, HttpContext? request) =>
        Build(
            new CapturingHelixTransport
            {
                SingleResult = new TwitchBanResult(
                    TwitchId,
                    TwitchId,
                    TargetId,
                    DateTimeOffset.UnixEpoch,
                    null
                ),
            },
            marks,
            request,
            TwitchScopes.ModeratorManageBannedUsers
        );

    [Fact]
    public async Task A_ban_the_bot_makes_on_its_own_is_marked_so_its_notice_speaks()
    {
        BotModerationMarks marks = new(TimeProvider.System);

        await BanReady(marks, null).BanUserAsync(Tenant, TargetId, "spam");

        marks.Consume(TargetId, BotModerationActions.Ban).Should().BeTrue();
    }

    [Fact]
    public async Task A_ban_a_person_presses_in_the_dashboard_is_not_marked()
    {
        BotModerationMarks marks = new(TimeProvider.System);

        await BanReady(marks, new DefaultHttpContext()).BanUserAsync(Tenant, TargetId, "spam");

        marks.Consume(TargetId, BotModerationActions.Ban).Should().BeFalse();
    }

    private static TwitchAutoModSettings SampleSettings(int overall = 2) =>
        new(TwitchId, TwitchId, overall, 1, 2, 3, 4, 0, 1, 2, 3);

    // ── Ban / Timeout / Unban ──

    [Fact]
    public async Task BanUser_MissingScope_ShortCircuits_WithoutCallingTransport()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport);

        Result<TwitchBanResult> result = await api.BanUserAsync(Tenant, TargetId, "spam");

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task BanUser_WithScope_BuildsUserTokenPost_WithBroadcasterAndModeratorId_MapsResult()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchBanResult(
                TwitchId,
                TwitchId,
                TargetId,
                DateTimeOffset.UnixEpoch,
                null
            ),
        };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageBannedUsers);

        Result<TwitchBanResult> result = await api.BanUserAsync(Tenant, TargetId, "spam");

        result.IsSuccess.Should().BeTrue();
        result.Value.UserId.Should().Be(TargetId);
        result.Value.EndTime.Should().BeNull();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Post);
        transport.LastRequest.Path.Should().Be("moderation/bans");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport.LastRequest.Priority.Should().Be(TwitchCallPriority.UserInteractive);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == TwitchId);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
        transport.LastRequest.Body.Should().NotBeNull();
    }

    [Fact]
    public async Task TimeoutUser_WithScope_BuildsPost_ToBansPath_WithModeratorId()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchBanResult(
                TwitchId,
                TwitchId,
                TargetId,
                DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch.AddSeconds(600)
            ),
        };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageBannedUsers);

        Result<TwitchBanResult> result = await api.TimeoutUserAsync(
            Tenant,
            TargetId,
            600,
            "cool off"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.EndTime.Should().NotBeNull();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Post);
        transport.LastRequest.Path.Should().Be("moderation/bans");
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task UnbanUser_MissingScope_ShortCircuits()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport);

        Result result = await api.UnbanUserAsync(Tenant, TargetId);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task UnbanUser_WithScope_BuildsUserTokenDelete_WithModeratorAndTargetUserId()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageBannedUsers);

        Result result = await api.UnbanUserAsync(Tenant, TargetId);

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Delete);
        transport.LastRequest.Path.Should().Be("moderation/bans");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == TwitchId);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "user_id" && q.Value == TargetId);
    }

    [Fact]
    public async Task UnbanUser_WhenTwitchSaysTheUserIsNotBanned_ReportsTheBanAsCleared()
    {
        CapturingHelixTransport transport = new()
        {
            SendResult = Result.Failure(
                "Twitch request failed (400).",
                TwitchErrorCodes.TwitchError,
                "{\"error\":\"Bad Request\",\"status\":400,\"message\":\"The user in the user_id query parameter is not banned.\"}"
            ),
        };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageBannedUsers);

        Result result = await api.UnbanUserAsync(Tenant, TargetId);

        result.IsSuccess.Should().BeTrue("a ban that does not exist is a ban that is gone");
        transport.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task UnbanUser_AnyOtherTwitchRefusal_StaysAFailure()
    {
        CapturingHelixTransport transport = new()
        {
            SendResult = Result.Failure(
                "Twitch request failed (400).",
                TwitchErrorCodes.TwitchError,
                "{\"message\":\"The user in the moderator_id query parameter is not a moderator.\"}"
            ),
        };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageBannedUsers);

        Result result = await api.UnbanUserAsync(Tenant, TargetId);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.TwitchError);
    }

    // ── Banned users / unban requests ──

    [Fact]
    public async Task GetBannedUsers_MissingScope_ShortCircuits()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport);

        Result<TwitchPage<TwitchBannedUser>> result = await api.GetBannedUsersAsync(Tenant, new());

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task GetBannedUsers_WithScope_BuildsPagedGet_MapsPage()
    {
        CapturingHelixTransport transport = new()
        {
            PageResult = new TwitchPage<TwitchBannedUser>(
                [
                    new(
                        TargetId,
                        "target",
                        "Target",
                        null,
                        DateTimeOffset.UnixEpoch,
                        "spam",
                        TwitchId,
                        "mod",
                        "Mod"
                    ),
                ],
                "cursor",
                3
            ),
        };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModerationRead);

        Result<TwitchPage<TwitchBannedUser>> result = await api.GetBannedUsersAsync(
            Tenant,
            new(After: "abc", PageSize: 50)
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Total.Should().Be(3);
        result.Value.NextCursor.Should().Be("cursor");
        result.Value.Items.Should().ContainSingle().Which.Reason.Should().Be("spam");
        transport.LastRequest!.Method.Should().Be(HttpMethod.Get);
        transport.LastRequest.Path.Should().Be("moderation/banned");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == TwitchId);
        transport.LastRequest.Query.Should().Contain(q => q.Key == "first" && q.Value == "50");
        transport.LastRequest.Query.Should().Contain(q => q.Key == "after" && q.Value == "abc");
    }

    [Fact]
    public async Task GetUnbanRequests_WithScope_BuildsGet_WithStatusAndModeratorId()
    {
        CapturingHelixTransport transport = new()
        {
            PageResult = new TwitchPage<TwitchUnbanRequest>([], null, 0),
        };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorReadUnbanRequests);

        Result<TwitchPage<TwitchUnbanRequest>> result = await api.GetUnbanRequestsAsync(
            Tenant,
            "pending",
            new(PageSize: 25)
        );

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Get);
        transport.LastRequest.Path.Should().Be("moderation/unban_requests");
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == TwitchId);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "status" && q.Value == "pending");
        transport.LastRequest.Query.Should().Contain(q => q.Key == "first" && q.Value == "25");
    }

    [Fact]
    public async Task GetUnbanRequests_MissingScope_ShortCircuits()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport);

        Result<TwitchPage<TwitchUnbanRequest>> result = await api.GetUnbanRequestsAsync(
            Tenant,
            "pending",
            new()
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task ResolveUnbanRequest_WithScope_BuildsPatch_WithResolutionTextAndModeratorId()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchUnbanRequest(
                "ubr-1",
                TwitchId,
                "login",
                "Name",
                TwitchId,
                "mod",
                "Mod",
                TargetId,
                "target",
                "Target",
                "please",
                "approved",
                DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch,
                "ok"
            ),
        };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageUnbanRequests);

        Result<TwitchUnbanRequest> result = await api.ResolveUnbanRequestAsync(
            Tenant,
            "ubr-1",
            "approved",
            "ok"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Status.Should().Be("approved");
        transport.LastRequest!.Method.Should().Be(HttpMethod.Patch);
        transport.LastRequest.Path.Should().Be("moderation/unban_requests");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "unban_request_id" && q.Value == "ubr-1");
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "status" && q.Value == "approved");
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "resolution_text" && q.Value == "ok");
    }

    [Fact]
    public async Task ResolveUnbanRequest_NoResolutionText_OmitsThatQuery()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchUnbanRequest(
                "ubr-1",
                TwitchId,
                "login",
                "Name",
                TwitchId,
                "mod",
                "Mod",
                TargetId,
                "target",
                "Target",
                "please",
                "denied",
                DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch,
                ""
            ),
        };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageUnbanRequests);

        Result<TwitchUnbanRequest> result = await api.ResolveUnbanRequestAsync(
            Tenant,
            "ubr-1",
            "denied",
            null
        );

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Query.Should().NotContain(q => q.Key == "resolution_text");
    }

    // ── Blocked terms ──

    [Fact]
    public async Task GetBlockedTerms_WithScope_BuildsPagedGet_WithModeratorId()
    {
        CapturingHelixTransport transport = new()
        {
            PageResult = new TwitchPage<TwitchBlockedTerm>([], null, 0),
        };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorReadBlockedTerms);

        Result<TwitchPage<TwitchBlockedTerm>> result = await api.GetBlockedTermsAsync(
            Tenant,
            new(After: "c", PageSize: 10)
        );

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Get);
        transport.LastRequest.Path.Should().Be("moderation/blocked_terms");
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
        transport.LastRequest.Query.Should().Contain(q => q.Key == "after" && q.Value == "c");
    }

    [Fact]
    public async Task AddBlockedTerm_MissingScope_ShortCircuits()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport);

        Result<TwitchBlockedTerm> result = await api.AddBlockedTermAsync(Tenant, "bad word");

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task AddBlockedTerm_WithScope_BuildsUserTokenPost_WithBody_MapsTerm()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchBlockedTerm(
                TwitchId,
                TwitchId,
                "term-1",
                "bad word",
                DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch,
                null
            ),
        };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageBlockedTerms);

        Result<TwitchBlockedTerm> result = await api.AddBlockedTermAsync(Tenant, "bad word");

        result.IsSuccess.Should().BeTrue();
        result.Value.Id.Should().Be("term-1");
        result.Value.Text.Should().Be("bad word");
        transport.LastRequest!.Method.Should().Be(HttpMethod.Post);
        transport.LastRequest.Path.Should().Be("moderation/blocked_terms");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport.LastRequest.Priority.Should().Be(TwitchCallPriority.UserInteractive);
        transport.LastRequest.Body.Should().NotBeNull();
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task RemoveBlockedTerm_WithScope_BuildsUserTokenDelete_WithIdAndModeratorId()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageBlockedTerms);

        Result result = await api.RemoveBlockedTermAsync(Tenant, "term-1");

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Delete);
        transport.LastRequest.Path.Should().Be("moderation/blocked_terms");
        transport.LastRequest.Query.Should().Contain(q => q.Key == "id" && q.Value == "term-1");
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    // ── Chat deletion ──

    [Fact]
    public async Task DeleteChatMessage_WithScope_BuildsDelete_WithMessageIdAndModeratorId()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageChatMessages);

        Result result = await api.DeleteChatMessageAsync(Tenant, "msg-1");

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Delete);
        transport.LastRequest.Path.Should().Be("moderation/chat");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "message_id" && q.Value == "msg-1");
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task DeleteAllChatMessages_WithScope_OmitsMessageId()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageChatMessages);

        Result result = await api.DeleteAllChatMessagesAsync(Tenant);

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Path.Should().Be("moderation/chat");
        transport.LastRequest.Query.Should().NotContain(q => q.Key == "message_id");
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == TwitchId);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task DeleteChatMessage_MissingScope_ShortCircuits()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport);

        Result result = await api.DeleteChatMessageAsync(Tenant, "msg-1");

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task DeleteChatMessageAsOperator_BuildsOperatorTokenDelete_WithOperatorAsModeratorId()
    {
        CapturingHelixTransport transport = new();
        // No scope pre-check (the operator rides their OWN token, not the tenant's), so an empty scope set is fine.
        // The stub resolver maps the operator's user Guid (Tenant) to their own Twitch id — the moderator_id.
        TwitchModerationApi api = Build(transport);

        // The channel being moderated is a DIFFERENT raw Twitch id than the operator's — proving broadcaster_id is
        // passed straight through (never resolved from a Guid) and that moderator_id is the operator, not the channel.
        Result result = await api.DeleteChatMessageAsOperatorAsync(Tenant, "55443322", "msg-7");

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Delete);
        transport.LastRequest.Path.Should().Be("moderation/chat");
        // Rides the OPERATOR's own token (keyed by OperatorUserId) — NOT the broadcaster's user token.
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.Operator);
        transport.LastRequest.OperatorUserId.Should().Be(Tenant);
        transport.LastRequest.Priority.Should().Be(TwitchCallPriority.UserInteractive);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == "55443322");
        // moderator_id is the operator's OWN Twitch id — so Twitch attributes the deletion to the moderator.
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "message_id" && q.Value == "msg-7");
    }

    [Fact]
    public async Task DeleteChatMessageAsOperator_NoLinkedIdentity_FailsNoToken_WithoutCallingTransport()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport);
        // A user the stub identity resolver doesn't know → no Twitch id to act as.
        Guid unknownOperator = Guid.Parse("0195e0d2-9999-7999-8999-000000000099");

        Result result = await api.DeleteChatMessageAsOperatorAsync(
            unknownOperator,
            "55443322",
            "msg-7"
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.NoToken);
        transport.CallCount.Should().Be(0);
    }

    // ── Shield mode ──

    [Fact]
    public async Task GetShieldModeStatus_WithScope_BuildsGet_MapsStatus()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchShieldModeStatus(
                true,
                TwitchId,
                "mod",
                "Mod",
                DateTimeOffset.UnixEpoch
            ),
        };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorReadShieldMode);

        Result<TwitchShieldModeStatus> result = await api.GetShieldModeStatusAsync(Tenant);

        result.IsSuccess.Should().BeTrue();
        result.Value.IsActive.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Get);
        transport.LastRequest.Path.Should().Be("moderation/shield_mode");
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task UpdateShieldModeStatus_WithScope_BuildsPut_WithBody_MapsStatus()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchShieldModeStatus(
                false,
                TwitchId,
                "mod",
                "Mod",
                DateTimeOffset.UnixEpoch
            ),
        };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageShieldMode);

        Result<TwitchShieldModeStatus> result = await api.UpdateShieldModeStatusAsync(
            Tenant,
            false
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.IsActive.Should().BeFalse();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Put);
        transport.LastRequest.Path.Should().Be("moderation/shield_mode");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport.LastRequest.Priority.Should().Be(TwitchCallPriority.UserInteractive);
        transport.LastRequest.Body.Should().NotBeNull();
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task UpdateShieldModeStatus_MissingScope_ShortCircuits()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport);

        Result<TwitchShieldModeStatus> result = await api.UpdateShieldModeStatusAsync(Tenant, true);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    // ── Warnings ──

    [Fact]
    public async Task WarnChatUser_WithScope_BuildsPost_WithBody_AndModeratorId_MapsResult()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchWarningResult(TwitchId, TargetId, TwitchId, "be nice"),
        };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageWarnings);

        Result<TwitchWarningResult> result = await api.WarnChatUserAsync(
            Tenant,
            TargetId,
            "be nice"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.UserId.Should().Be(TargetId);
        result.Value.Reason.Should().Be("be nice");
        transport.LastRequest!.Method.Should().Be(HttpMethod.Post);
        transport.LastRequest.Path.Should().Be("moderation/warnings");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport.LastRequest.Body.Should().NotBeNull();
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task WarnChatUser_MissingScope_ShortCircuits()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport);

        Result<TwitchWarningResult> result = await api.WarnChatUserAsync(
            Tenant,
            TargetId,
            "be nice"
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    // ── Suspicious users ──

    [Fact]
    public async Task AddSuspiciousStatus_WithScope_BuildsPost_WithBody_AndModeratorId()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchSuspiciousUserStatus(
                TargetId,
                TwitchId,
                TwitchId,
                DateTimeOffset.UnixEpoch,
                "RESTRICTED",
                ["manually_added"]
            ),
        };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageSuspiciousUsers);

        Result<TwitchSuspiciousUserStatus> result = await api.AddSuspiciousStatusAsync(
            Tenant,
            TargetId,
            "RESTRICTED"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Status.Should().Be("RESTRICTED");
        transport.LastRequest!.Method.Should().Be(HttpMethod.Post);
        transport.LastRequest.Path.Should().Be("moderation/suspicious_users");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport.LastRequest.Body.Should().NotBeNull();
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task RemoveSuspiciousStatus_WithScope_BuildsDelete_WithUserIdAndModeratorId()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchSuspiciousUserStatus(
                TargetId,
                TwitchId,
                TwitchId,
                DateTimeOffset.UnixEpoch,
                "NO_TREATMENT",
                []
            ),
        };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageSuspiciousUsers);

        Result<TwitchSuspiciousUserStatus> result = await api.RemoveSuspiciousStatusAsync(
            Tenant,
            TargetId
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Status.Should().Be("NO_TREATMENT");
        transport.LastRequest!.Method.Should().Be(HttpMethod.Delete);
        transport.LastRequest.Path.Should().Be("moderation/suspicious_users");
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "user_id" && q.Value == TargetId);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task AddSuspiciousStatus_MissingScope_ShortCircuits()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport);

        Result<TwitchSuspiciousUserStatus> result = await api.AddSuspiciousStatusAsync(
            Tenant,
            TargetId,
            "RESTRICTED"
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    // ── AutoMod ──

    [Fact]
    public async Task CheckAutoModStatus_WithScope_BuildsPost_WithBroadcasterOnly_MapsList()
    {
        CapturingHelixTransport transport = new()
        {
            ListResult = new List<TwitchAutoModStatus> { new("m1", true), new("m2", false) },
        };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModerationRead);

        Result<IReadOnlyList<TwitchAutoModStatus>> result = await api.CheckAutoModStatusAsync(
            Tenant,
            [("m1", "hello"), ("m2", "bad")]
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(2);
        result.Value[0].IsPermitted.Should().BeTrue();
        result.Value[1].IsPermitted.Should().BeFalse();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Post);
        transport.LastRequest.Path.Should().Be("moderation/enforcements/status");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport.LastRequest.Body.Should().NotBeNull();
        transport
            .LastRequest.Query.Should()
            .ContainSingle(q => q.Key == "broadcaster_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task CheckAutoModStatus_MissingScope_ShortCircuits()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport);

        Result<IReadOnlyList<TwitchAutoModStatus>> result = await api.CheckAutoModStatusAsync(
            Tenant,
            [("m1", "hi")]
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task ManageHeldAutoModMessage_Approve_BuildsPost_WithBody()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageAutoMod);

        Result result = await api.ManageHeldAutoModMessageAsync(Tenant, "msg-1", approve: true);

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Post);
        transport.LastRequest.Path.Should().Be("moderation/automod/message");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport.LastRequest.Priority.Should().Be(TwitchCallPriority.UserInteractive);
        transport.LastRequest.Body.Should().NotBeNull();
    }

    [Fact]
    public async Task ManageHeldAutoModMessage_MissingScope_ShortCircuits()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport);

        Result result = await api.ManageHeldAutoModMessageAsync(Tenant, "msg-1", approve: false);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task GetAutoModSettings_WithScope_BuildsGet_WithModeratorId_MapsSettings()
    {
        CapturingHelixTransport transport = new() { SingleResult = SampleSettings(overall: 3) };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorReadAutoModSettings);

        Result<TwitchAutoModSettings> result = await api.GetAutoModSettingsAsync(Tenant);

        result.IsSuccess.Should().BeTrue();
        result.Value.OverallLevel.Should().Be(3);
        transport.LastRequest!.Method.Should().Be(HttpMethod.Get);
        transport.LastRequest.Path.Should().Be("moderation/automod/settings");
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task UpdateAutoModSettings_WithScope_BuildsPut_WithBody_AndModeratorId_MapsSettings()
    {
        CapturingHelixTransport transport = new() { SingleResult = SampleSettings(overall: 1) };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageAutoModSettings);
        UpdateAutoModSettingsRequest request = new(OverallLevel: 1);

        Result<TwitchAutoModSettings> result = await api.UpdateAutoModSettingsAsync(
            Tenant,
            request
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.OverallLevel.Should().Be(1);
        transport.LastRequest!.Method.Should().Be(HttpMethod.Put);
        transport.LastRequest.Path.Should().Be("moderation/automod/settings");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport.LastRequest.Priority.Should().Be(TwitchCallPriority.UserInteractive);
        transport.LastRequest.Body.Should().BeSameAs(request);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task GetAutoModSettings_WithScope_MapsEveryDocumentedField()
    {
        // Every field Twitch's real Get AutoMod Settings response carries (overall_level plus all eight
        // per-category levels) — proves the mapping is not silently dropping any of them, not merely the
        // OverallLevel the older test checked.
        TwitchAutoModSettings settings = new(
            BroadcasterId: TwitchId,
            ModeratorId: TwitchId,
            OverallLevel: 3,
            Disability: 1,
            Aggression: 2,
            SexualitySexOrGender: 3,
            Misogyny: 4,
            Bullying: 1,
            Swearing: 2,
            RaceEthnicityOrReligion: 3,
            SexBasedTerms: 4
        );
        CapturingHelixTransport transport = new() { SingleResult = settings };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorReadAutoModSettings);

        Result<TwitchAutoModSettings> result = await api.GetAutoModSettingsAsync(Tenant);

        result.IsSuccess.Should().BeTrue();
        result.Value.BroadcasterId.Should().Be(TwitchId);
        result.Value.ModeratorId.Should().Be(TwitchId);
        result.Value.OverallLevel.Should().Be(3);
        result.Value.Disability.Should().Be(1);
        result.Value.Aggression.Should().Be(2);
        result.Value.SexualitySexOrGender.Should().Be(3);
        result.Value.Misogyny.Should().Be(4);
        result.Value.Bullying.Should().Be(1);
        result.Value.Swearing.Should().Be(2);
        result.Value.RaceEthnicityOrReligion.Should().Be(3);
        result.Value.SexBasedTerms.Should().Be(4);
    }

    [Fact]
    public async Task UpdateAutoModSettings_WithScope_SendsAndMapsEveryDocumentedField()
    {
        // Round-trips a request that sets every per-category level (no OverallLevel dial) and asserts the
        // response carries every field back — the full real Helix AutoMod Settings surface, not a subset.
        UpdateAutoModSettingsRequest request = new(
            OverallLevel: null,
            Aggression: 1,
            Bullying: 2,
            Disability: 3,
            Misogyny: 4,
            RaceEthnicityOrReligion: 1,
            SexBasedTerms: 2,
            SexualitySexOrGender: 3,
            Swearing: 4
        );
        TwitchAutoModSettings echoedSettings = new(
            BroadcasterId: TwitchId,
            ModeratorId: TwitchId,
            OverallLevel: null,
            Disability: 3,
            Aggression: 1,
            SexualitySexOrGender: 3,
            Misogyny: 4,
            Bullying: 2,
            Swearing: 4,
            RaceEthnicityOrReligion: 1,
            SexBasedTerms: 2
        );
        CapturingHelixTransport transport = new() { SingleResult = echoedSettings };
        TwitchModerationApi api = Build(transport, TwitchScopes.ModeratorManageAutoModSettings);

        Result<TwitchAutoModSettings> result = await api.UpdateAutoModSettingsAsync(
            Tenant,
            request
        );

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Body.Should().BeSameAs(request);
        request.OverallLevel.Should().BeNull();
        request.Aggression.Should().Be(1);
        request.Bullying.Should().Be(2);
        request.Disability.Should().Be(3);
        request.Misogyny.Should().Be(4);
        request.RaceEthnicityOrReligion.Should().Be(1);
        request.SexBasedTerms.Should().Be(2);
        request.SexualitySexOrGender.Should().Be(3);
        request.Swearing.Should().Be(4);
        result.Value.OverallLevel.Should().BeNull();
        result.Value.Disability.Should().Be(3);
        result.Value.Aggression.Should().Be(1);
        result.Value.SexualitySexOrGender.Should().Be(3);
        result.Value.Misogyny.Should().Be(4);
        result.Value.Bullying.Should().Be(2);
        result.Value.Swearing.Should().Be(4);
        result.Value.RaceEthnicityOrReligion.Should().Be(1);
        result.Value.SexBasedTerms.Should().Be(2);
    }

    [Fact]
    public async Task UpdateAutoModSettings_MissingScope_ShortCircuits()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport);

        Result<TwitchAutoModSettings> result = await api.UpdateAutoModSettingsAsync(
            Tenant,
            new(OverallLevel: 2)
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    // ── Operator variants (dashboard moderation path) ──
    // Each asserts the built request rides the OPERATOR's own token: Auth.Operator, OperatorUserId set, broadcaster_id
    // = the RAW channel id passed straight through, and (where the endpoint takes one) moderator_id = the operator's
    // OWN resolved Twitch id. No scope pre-check runs — Twitch is the authority the operator moderates the channel —
    // so an empty scope set is fine.

    [Fact]
    public async Task TimeoutAsOperator_BuildsOperatorTokenPost_WithOperatorAsModeratorId_AndDuration()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchBanResult(
                OperatorChannel,
                TwitchId,
                TargetId,
                DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch.AddSeconds(600)
            ),
        };
        TwitchModerationApi api = Build(transport);

        Result<TwitchBanResult> result = await api.TimeoutAsOperatorAsync(
            Tenant,
            OperatorChannel,
            TargetId,
            600,
            "cool off"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.EndTime.Should().NotBeNull();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Post);
        transport.LastRequest.Path.Should().Be("moderation/bans");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.Operator);
        transport.LastRequest.OperatorUserId.Should().Be(Tenant);
        transport.LastRequest.Priority.Should().Be(TwitchCallPriority.UserInteractive);
        transport.LastRequest.Body.Should().NotBeNull();
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == OperatorChannel);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task TimeoutAsOperator_NoLinkedIdentity_FailsNoToken_WithoutCallingTransport()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport);
        // A user the stub identity resolver doesn't know → no Twitch id to act as.
        Guid unknownOperator = Guid.Parse("0195e0d2-9999-7999-8999-000000000099");

        Result<TwitchBanResult> result = await api.TimeoutAsOperatorAsync(
            unknownOperator,
            OperatorChannel,
            TargetId,
            600,
            "cool off"
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.NoToken);
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task GetUnbanRequestsAsOperator_BuildsOperatorTokenGet_WithOperatorAsModeratorId_AndStatus()
    {
        CapturingHelixTransport transport = new()
        {
            PageResult = new TwitchPage<TwitchUnbanRequest>([], null, 0),
        };
        TwitchModerationApi api = Build(transport);

        Result<TwitchPage<TwitchUnbanRequest>> result = await api.GetUnbanRequestsAsOperatorAsync(
            Tenant,
            OperatorChannel,
            "pending",
            new(PageSize: 25)
        );

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Get);
        transport.LastRequest.Path.Should().Be("moderation/unban_requests");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.Operator);
        transport.LastRequest.OperatorUserId.Should().Be(Tenant);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == OperatorChannel);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "status" && q.Value == "pending");
    }

    [Fact]
    public async Task ResolveUnbanRequestAsOperator_BuildsOperatorTokenPatch_WithOperatorAsModeratorId()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchUnbanRequest(
                "ubr-1",
                OperatorChannel,
                "login",
                "Name",
                TwitchId,
                "mod",
                "Mod",
                TargetId,
                "target",
                "Target",
                "please",
                "approved",
                DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch,
                "ok"
            ),
        };
        TwitchModerationApi api = Build(transport);

        Result<TwitchUnbanRequest> result = await api.ResolveUnbanRequestAsOperatorAsync(
            Tenant,
            OperatorChannel,
            "ubr-1",
            "approved",
            "ok"
        );

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Patch);
        transport.LastRequest.Path.Should().Be("moderation/unban_requests");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.Operator);
        transport.LastRequest.OperatorUserId.Should().Be(Tenant);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == OperatorChannel);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "unban_request_id" && q.Value == "ubr-1");
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "resolution_text" && q.Value == "ok");
    }

    [Fact]
    public async Task GetBlockedTermsAsOperator_BuildsOperatorTokenGet_WithOperatorAsModeratorId()
    {
        CapturingHelixTransport transport = new()
        {
            PageResult = new TwitchPage<TwitchBlockedTerm>([], null, 0),
        };
        TwitchModerationApi api = Build(transport);

        Result<TwitchPage<TwitchBlockedTerm>> result = await api.GetBlockedTermsAsOperatorAsync(
            Tenant,
            OperatorChannel,
            new(After: "c", PageSize: 10)
        );

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Get);
        transport.LastRequest.Path.Should().Be("moderation/blocked_terms");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.Operator);
        transport.LastRequest.OperatorUserId.Should().Be(Tenant);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == OperatorChannel);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task AddBlockedTermAsOperator_BuildsOperatorTokenPost_WithBody_AndOperatorAsModeratorId()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchBlockedTerm(
                OperatorChannel,
                TwitchId,
                "term-1",
                "bad word",
                DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch,
                null
            ),
        };
        TwitchModerationApi api = Build(transport);

        Result<TwitchBlockedTerm> result = await api.AddBlockedTermAsOperatorAsync(
            Tenant,
            OperatorChannel,
            "bad word"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Id.Should().Be("term-1");
        transport.LastRequest!.Method.Should().Be(HttpMethod.Post);
        transport.LastRequest.Path.Should().Be("moderation/blocked_terms");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.Operator);
        transport.LastRequest.OperatorUserId.Should().Be(Tenant);
        transport.LastRequest.Body.Should().NotBeNull();
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == OperatorChannel);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task RemoveBlockedTermAsOperator_BuildsOperatorTokenDelete_WithIdAndOperatorAsModeratorId()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport);

        Result result = await api.RemoveBlockedTermAsOperatorAsync(
            Tenant,
            OperatorChannel,
            "term-1"
        );

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Delete);
        transport.LastRequest.Path.Should().Be("moderation/blocked_terms");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.Operator);
        transport.LastRequest.OperatorUserId.Should().Be(Tenant);
        transport.LastRequest.Query.Should().Contain(q => q.Key == "id" && q.Value == "term-1");
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == OperatorChannel);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task GetShieldModeStatusAsOperator_BuildsOperatorTokenGet_WithOperatorAsModeratorId()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchShieldModeStatus(
                true,
                TwitchId,
                "mod",
                "Mod",
                DateTimeOffset.UnixEpoch
            ),
        };
        TwitchModerationApi api = Build(transport);

        Result<TwitchShieldModeStatus> result = await api.GetShieldModeStatusAsOperatorAsync(
            Tenant,
            OperatorChannel
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.IsActive.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Get);
        transport.LastRequest.Path.Should().Be("moderation/shield_mode");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.Operator);
        transport.LastRequest.OperatorUserId.Should().Be(Tenant);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == OperatorChannel);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task UpdateShieldModeStatusAsOperator_BuildsOperatorTokenPut_WithBody_AndOperatorAsModeratorId()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchShieldModeStatus(
                false,
                TwitchId,
                "mod",
                "Mod",
                DateTimeOffset.UnixEpoch
            ),
        };
        TwitchModerationApi api = Build(transport);

        Result<TwitchShieldModeStatus> result = await api.UpdateShieldModeStatusAsOperatorAsync(
            Tenant,
            OperatorChannel,
            false
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.IsActive.Should().BeFalse();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Put);
        transport.LastRequest.Path.Should().Be("moderation/shield_mode");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.Operator);
        transport.LastRequest.OperatorUserId.Should().Be(Tenant);
        transport.LastRequest.Body.Should().NotBeNull();
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == OperatorChannel);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task WarnChatUserAsOperator_BuildsOperatorTokenPost_WithBody_AndOperatorAsModeratorId()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchWarningResult(OperatorChannel, TargetId, TwitchId, "be nice"),
        };
        TwitchModerationApi api = Build(transport);

        Result<TwitchWarningResult> result = await api.WarnChatUserAsOperatorAsync(
            Tenant,
            OperatorChannel,
            TargetId,
            "be nice"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.UserId.Should().Be(TargetId);
        transport.LastRequest!.Method.Should().Be(HttpMethod.Post);
        transport.LastRequest.Path.Should().Be("moderation/warnings");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.Operator);
        transport.LastRequest.OperatorUserId.Should().Be(Tenant);
        transport.LastRequest.Body.Should().NotBeNull();
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == OperatorChannel);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task AddSuspiciousStatusAsOperator_BuildsOperatorTokenPost_WithBody_AndOperatorAsModeratorId()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchSuspiciousUserStatus(
                TargetId,
                OperatorChannel,
                TwitchId,
                DateTimeOffset.UnixEpoch,
                "RESTRICTED",
                ["manually_added"]
            ),
        };
        TwitchModerationApi api = Build(transport);

        Result<TwitchSuspiciousUserStatus> result = await api.AddSuspiciousStatusAsOperatorAsync(
            Tenant,
            OperatorChannel,
            TargetId,
            "RESTRICTED"
        );

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Post);
        transport.LastRequest.Path.Should().Be("moderation/suspicious_users");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.Operator);
        transport.LastRequest.OperatorUserId.Should().Be(Tenant);
        transport.LastRequest.Body.Should().NotBeNull();
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == OperatorChannel);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task RemoveSuspiciousStatusAsOperator_BuildsOperatorTokenDelete_WithUserIdAndOperatorAsModeratorId()
    {
        CapturingHelixTransport transport = new()
        {
            SingleResult = new TwitchSuspiciousUserStatus(
                TargetId,
                OperatorChannel,
                TwitchId,
                DateTimeOffset.UnixEpoch,
                "NO_TREATMENT",
                []
            ),
        };
        TwitchModerationApi api = Build(transport);

        Result<TwitchSuspiciousUserStatus> result = await api.RemoveSuspiciousStatusAsOperatorAsync(
            Tenant,
            OperatorChannel,
            TargetId
        );

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Delete);
        transport.LastRequest.Path.Should().Be("moderation/suspicious_users");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.Operator);
        transport.LastRequest.OperatorUserId.Should().Be(Tenant);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "user_id" && q.Value == TargetId);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == OperatorChannel);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "moderator_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task Every_call_made_as_the_operator_names_the_permission_twitch_asks_for()
    {
        CapturingHelixTransport transport = new();
        TwitchModerationApi api = Build(transport);
        TwitchPageRequest page = new();

        await api.BanAsOperatorAsync(Tenant, OperatorChannel, TargetId, "spam");
        await api.TimeoutAsOperatorAsync(Tenant, OperatorChannel, TargetId, 60, "spam");
        await api.UnbanAsOperatorAsync(Tenant, OperatorChannel, TargetId);
        await api.GetUnbanRequestsAsOperatorAsync(Tenant, OperatorChannel, "pending", page);
        await api.ResolveUnbanRequestAsOperatorAsync(
            Tenant,
            OperatorChannel,
            "request-1",
            "approved",
            null
        );
        await api.GetBlockedTermsAsOperatorAsync(Tenant, OperatorChannel, page);
        await api.AddBlockedTermAsOperatorAsync(Tenant, OperatorChannel, "term");
        await api.RemoveBlockedTermAsOperatorAsync(Tenant, OperatorChannel, "term-1");
        await api.DeleteChatMessageAsOperatorAsync(Tenant, OperatorChannel, "message-1");
        await api.GetShieldModeStatusAsOperatorAsync(Tenant, OperatorChannel);
        await api.UpdateShieldModeStatusAsOperatorAsync(Tenant, OperatorChannel, true);
        await api.WarnChatUserAsOperatorAsync(Tenant, OperatorChannel, TargetId, "spam");
        await api.AddSuspiciousStatusAsOperatorAsync(
            Tenant,
            OperatorChannel,
            TargetId,
            "RESTRICTED"
        );
        await api.RemoveSuspiciousStatusAsOperatorAsync(Tenant, OperatorChannel, TargetId);

        transport
            .Requests.Select(request => request.OperatorScope)
            .Should()
            .Equal(
                "moderator:manage:banned_users",
                "moderator:manage:banned_users",
                "moderator:manage:banned_users",
                "moderator:read:unban_requests",
                "moderator:manage:unban_requests",
                "moderator:read:blocked_terms",
                "moderator:manage:blocked_terms",
                "moderator:manage:blocked_terms",
                "moderator:manage:chat_messages",
                "moderator:read:shield_mode",
                "moderator:manage:shield_mode",
                "moderator:manage:warnings",
                "moderator:manage:suspicious_users",
                "moderator:manage:suspicious_users"
            );
    }
}
