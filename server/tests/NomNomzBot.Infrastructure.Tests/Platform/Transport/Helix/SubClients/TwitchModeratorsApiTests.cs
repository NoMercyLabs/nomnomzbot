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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Infrastructure.Platform.Transport.Helix.SubClients;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix.SubClients.Fakes;

namespace NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix.SubClients;

/// <summary>
/// Behavioural tests for the Moderators &amp; VIPs sub-client: each method resolves the tenant Guid to the
/// Twitch id, gates on the required scope, and builds the exact Helix request (verb / path / auth / query).
/// The capturing transport lets us assert the request shape and the short-circuit paths with no HTTP.
/// </summary>
public class TwitchModeratorsApiTests
{
    private static readonly Guid Tenant = Guid.Parse("0195e0d2-2222-7222-8222-000000000002");
    private const string TwitchId = "44322889";
    private const string TargetUserId = "98765432";

    private static TwitchModeratorsApi Build(
        CapturingHelixTransport transport,
        params string[] scopes
    ) =>
        new(
            transport,
            new StubIdentityResolver(Tenant, TwitchId),
            new StubScopeTokenResolver(scopes)
        );

    [Fact]
    public async Task GetModerators_MissingScope_ShortCircuits_WithoutCallingTransport()
    {
        CapturingHelixTransport transport = new();
        TwitchModeratorsApi api = Build(transport); // no scopes granted

        Result<TwitchPage<TwitchModerator>> result = await api.GetModeratorsAsync(Tenant, new());

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task GetModerators_WithScope_BuildsPagedUserTokenQuery_MapsDto()
    {
        CapturingHelixTransport transport = new()
        {
            PageResult = new TwitchPage<TwitchModerator>(
                [new("1", "modlogin", "ModName")],
                "cursor",
                0
            ),
        };
        TwitchModeratorsApi api = Build(transport, TwitchScopes.ModerationRead);

        Result<TwitchPage<TwitchModerator>> result = await api.GetModeratorsAsync(
            Tenant,
            new(After: "abc", PageSize: 50)
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.NextCursor.Should().Be("cursor");
        result.Value.Items.Should().ContainSingle().Which.UserName.Should().Be("ModName");
        transport.LastRequest!.Method.Should().Be(HttpMethod.Get);
        transport.LastRequest.Path.Should().Be("moderation/moderators");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport.LastRequest.Query.Should().Contain(q => q.Key == "first" && q.Value == "50");
        transport.LastRequest.Query.Should().Contain(q => q.Key == "after" && q.Value == "abc");
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task GetModerators_UnknownTenant_ReturnsNotFound_WithoutCallingTransport()
    {
        CapturingHelixTransport transport = new();
        TwitchModeratorsApi api = new(
            transport,
            new StubIdentityResolver(Guid.NewGuid(), "other"),
            new StubScopeTokenResolver(TwitchScopes.ModerationRead)
        );

        Result<TwitchPage<TwitchModerator>> result = await api.GetModeratorsAsync(Tenant, new());

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.NotFound);
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task GetModeratorsByUserId_SendsOneUserIdFilterPerUser_OnTheModeratorsEndpoint()
    {
        CapturingHelixTransport transport = new()
        {
            PageResult = new TwitchPage<TwitchModerator>([new("1", "botlogin", "Bot")], null, 0),
        };
        TwitchModeratorsApi api = Build(transport, TwitchScopes.ModerationRead);

        Result<TwitchPage<TwitchModerator>> result = await api.GetModeratorsByUserIdAsync(
            Tenant,
            ["1", "2"]
        );

        result.Value.Items.Should().ContainSingle().Which.UserId.Should().Be("1");
        transport.LastRequest!.Method.Should().Be(HttpMethod.Get);
        transport.LastRequest.Path.Should().Be("moderation/moderators");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport
            .LastRequest.Query.Should()
            .BeEquivalentTo(
                new List<KeyValuePair<string, string>>
                {
                    new("broadcaster_id", TwitchId),
                    new("user_id", "1"),
                    new("user_id", "2"),
                }
            );
    }

    [Fact]
    public async Task GetModeratorsByUserId_RejectsAnEmptyOrOversizedFilter_WithoutCallingTransport()
    {
        CapturingHelixTransport transport = new();
        TwitchModeratorsApi api = Build(transport, TwitchScopes.ModerationRead);

        Result<TwitchPage<TwitchModerator>> empty = await api.GetModeratorsByUserIdAsync(
            Tenant,
            []
        );
        Result<TwitchPage<TwitchModerator>> oversized = await api.GetModeratorsByUserIdAsync(
            Tenant,
            [.. Enumerable.Range(1, 101).Select(i => i.ToString())]
        );

        empty.ErrorCode.Should().Be("VALIDATION_FAILED");
        oversized.ErrorCode.Should().Be("VALIDATION_FAILED");
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task GetVipsByUserId_SendsOneUserIdFilterPerUser_OnTheVipsEndpoint()
    {
        CapturingHelixTransport transport = new()
        {
            PageResult = new TwitchPage<TwitchVip>([new("1", "VipName", "viplogin")], null, 0),
        };
        TwitchModeratorsApi api = Build(transport, TwitchScopes.ChannelReadVips);

        Result<TwitchPage<TwitchVip>> result = await api.GetVipsByUserIdAsync(Tenant, ["1", "2"]);

        result.Value.Items.Should().ContainSingle().Which.UserId.Should().Be("1");
        transport.LastRequest!.Method.Should().Be(HttpMethod.Get);
        transport.LastRequest.Path.Should().Be("channels/vips");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport
            .LastRequest.Query.Should()
            .BeEquivalentTo(
                new List<KeyValuePair<string, string>>
                {
                    new("broadcaster_id", TwitchId),
                    new("user_id", "1"),
                    new("user_id", "2"),
                }
            );
    }

    [Fact]
    public async Task GetVipsByUserId_RejectsEmptyOrOversizedFilter_AndMissingScope_WithoutCallingTransport()
    {
        CapturingHelixTransport transport = new();
        TwitchModeratorsApi api = Build(transport, TwitchScopes.ChannelReadVips);
        TwitchModeratorsApi noScope = Build(transport);

        Result<TwitchPage<TwitchVip>> empty = await api.GetVipsByUserIdAsync(Tenant, []);
        Result<TwitchPage<TwitchVip>> oversized = await api.GetVipsByUserIdAsync(
            Tenant,
            [.. Enumerable.Range(1, 101).Select(i => i.ToString())]
        );
        Result<TwitchPage<TwitchVip>> denied = await noScope.GetVipsByUserIdAsync(Tenant, ["1"]);

        empty.ErrorCode.Should().Be("VALIDATION_FAILED");
        oversized.ErrorCode.Should().Be("VALIDATION_FAILED");
        denied.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task AddModerator_MissingScope_ShortCircuits_WithoutCallingTransport()
    {
        CapturingHelixTransport transport = new();
        TwitchModeratorsApi api = Build(transport);

        Result result = await api.AddModeratorAsync(Tenant, TargetUserId);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task AddModerator_WithScope_BuildsUserTokenPost_WithBroadcasterAndUserQuery()
    {
        CapturingHelixTransport transport = new();
        TwitchModeratorsApi api = Build(transport, TwitchScopes.ChannelManageModerators);

        Result result = await api.AddModeratorAsync(Tenant, TargetUserId);

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Post);
        transport.LastRequest.Path.Should().Be("moderation/moderators");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport.LastRequest.Priority.Should().Be(TwitchCallPriority.UserInteractive);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == TwitchId);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "user_id" && q.Value == TargetUserId);
    }

    [Fact]
    public async Task RemoveModerator_WithScope_BuildsUserTokenDelete_WithBroadcasterAndUserQuery()
    {
        CapturingHelixTransport transport = new();
        TwitchModeratorsApi api = Build(transport, TwitchScopes.ChannelManageModerators);

        Result result = await api.RemoveModeratorAsync(Tenant, TargetUserId);

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Delete);
        transport.LastRequest.Path.Should().Be("moderation/moderators");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == TwitchId);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "user_id" && q.Value == TargetUserId);
    }

    [Fact]
    public async Task GetVips_MissingScope_ShortCircuits_WithoutCallingTransport()
    {
        CapturingHelixTransport transport = new();
        TwitchModeratorsApi api = Build(transport);

        Result<TwitchPage<TwitchVip>> result = await api.GetVipsAsync(Tenant, new());

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task GetVips_WithScope_BuildsPagedUserTokenQuery_MapsDto()
    {
        CapturingHelixTransport transport = new()
        {
            PageResult = new TwitchPage<TwitchVip>([new("7", "VipName", "viplogin")], "next", 0),
        };
        TwitchModeratorsApi api = Build(transport, TwitchScopes.ChannelReadVips);

        Result<TwitchPage<TwitchVip>> result = await api.GetVipsAsync(
            Tenant,
            new(After: "cur", PageSize: 25)
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.NextCursor.Should().Be("next");
        result.Value.Items.Should().ContainSingle().Which.UserLogin.Should().Be("viplogin");
        transport.LastRequest!.Method.Should().Be(HttpMethod.Get);
        transport.LastRequest.Path.Should().Be("channels/vips");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport.LastRequest.Query.Should().Contain(q => q.Key == "first" && q.Value == "25");
        transport.LastRequest.Query.Should().Contain(q => q.Key == "after" && q.Value == "cur");
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == TwitchId);
    }

    [Fact]
    public async Task AddVip_WithScope_BuildsUserTokenPost_WithBroadcasterAndUserQuery()
    {
        CapturingHelixTransport transport = new();
        TwitchModeratorsApi api = Build(transport, TwitchScopes.ChannelManageVips);

        Result result = await api.AddVipAsync(Tenant, TargetUserId);

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Post);
        transport.LastRequest.Path.Should().Be("channels/vips");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport.LastRequest.Priority.Should().Be(TwitchCallPriority.UserInteractive);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == TwitchId);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "user_id" && q.Value == TargetUserId);
    }

    [Fact]
    public async Task RemoveVip_MissingScope_ShortCircuits_WithoutCallingTransport()
    {
        CapturingHelixTransport transport = new();
        TwitchModeratorsApi api = Build(transport);

        Result result = await api.RemoveVipAsync(Tenant, TargetUserId);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task RemoveVip_WithScope_BuildsUserTokenDelete_WithBroadcasterAndUserQuery()
    {
        CapturingHelixTransport transport = new();
        TwitchModeratorsApi api = Build(transport, TwitchScopes.ChannelManageVips);

        Result result = await api.RemoveVipAsync(Tenant, TargetUserId);

        result.IsSuccess.Should().BeTrue();
        transport.LastRequest!.Method.Should().Be(HttpMethod.Delete);
        transport.LastRequest.Path.Should().Be("channels/vips");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "broadcaster_id" && q.Value == TwitchId);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "user_id" && q.Value == TargetUserId);
    }

    [Fact]
    public async Task GetModeratedChannels_MissingScope_ShortCircuits_WithoutCallingTransport()
    {
        CapturingHelixTransport transport = new();
        TwitchModeratorsApi api = Build(transport);

        Result<TwitchPage<TwitchModeratedChannel>> result = await api.GetModeratedChannelsAsync(
            Tenant,
            new()
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        transport.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task GetModeratedChannels_WithScope_ResolvesUserId_BuildsPagedUserTokenQuery_MapsDto()
    {
        CapturingHelixTransport transport = new()
        {
            PageResult = new TwitchPage<TwitchModeratedChannel>(
                [new("11", "chanlogin", "ChanName")],
                "cur2",
                0
            ),
        };
        TwitchModeratorsApi api = Build(transport, TwitchScopes.UserReadModeratedChannels);

        Result<TwitchPage<TwitchModeratedChannel>> result = await api.GetModeratedChannelsAsync(
            Tenant,
            new(After: "p", PageSize: 100)
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.NextCursor.Should().Be("cur2");
        result.Value.Items.Should().ContainSingle().Which.BroadcasterName.Should().Be("ChanName");
        transport.LastRequest!.Method.Should().Be(HttpMethod.Get);
        transport.LastRequest.Path.Should().Be("moderation/channels");
        transport.LastRequest.Auth.Should().Be(TwitchHelixAuth.User);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "user_id" && q.Value == TwitchId);
        transport.LastRequest.Query.Should().Contain(q => q.Key == "first" && q.Value == "100");
        transport.LastRequest.Query.Should().Contain(q => q.Key == "after" && q.Value == "p");
    }

    [Fact]
    public async Task GetModeratedChannelsAsPerson_is_signed_by_that_person_and_not_by_a_channel()
    {
        CapturingHelixTransport transport = new()
        {
            PageResult = new TwitchPage<TwitchModeratedChannel>([], NextCursor: null, Total: 0),
        };
        TwitchModeratorsApi api = Build(transport);

        await api.GetModeratedChannelsAsPersonAsync(Tenant, new());

        transport.LastRequest!.Auth.Should().Be(TwitchHelixAuth.Operator);
        transport.LastRequest.OperatorUserId.Should().Be(Tenant);
        transport.LastRequest.OperatorScope.Should().Be(TwitchScopes.UserReadModeratedChannels);
        transport
            .LastRequest.Query.Should()
            .Contain(q => q.Key == "user_id" && q.Value == TwitchId);
    }
}
