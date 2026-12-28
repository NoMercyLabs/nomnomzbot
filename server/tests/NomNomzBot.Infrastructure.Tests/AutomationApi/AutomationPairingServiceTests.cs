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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Automation.Entities;
using NomNomzBot.Infrastructure.AutomationApi;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.AutomationApi;

/// <summary>
/// Proves device pairing end to end (stream-deck.md §3/§5): a minted code redeems into a REAL
/// automation token row (hash-only, named as the operator typed it, carrying exactly the minted scopes —
/// never <c>chat</c> unless the operator asked at mint time) and hands back the one-time secret;
/// the code is single-use (a second redeem fails and mints nothing); an unknown code mints nothing;
/// a brute-force-guard denial carries the Retry-After hint and neither consumes the code nor mints;
/// and codes are cached with the 5-minute TTL.
/// </summary>
public sealed class AutomationPairingServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f501");
    private static readonly Guid Operator = Guid.Parse("0192a000-0000-7000-8000-00000000f502");
    private static readonly DateTime T0 = new(2026, 7, 17, 12, 0, 0, DateTimeKind.Utc);
    private const string Backend = "https://bot-dev-api.nomercy.tv";

    /// <summary>Dictionary-backed cache that records each key's TTL and drops the key when it runs out.</summary>
    private sealed class FakeCache(TimeProvider clock) : ICacheService
    {
        private readonly Dictionary<string, object> _store = [];
        private readonly Dictionary<string, DateTimeOffset> _expiries = [];
        public Dictionary<string, TimeSpan?> Ttls { get; } = [];

        public Task<T?> GetAsync<T>(string key, CancellationToken ct = default)
        {
            if (
                _expiries.TryGetValue(key, out DateTimeOffset expiry)
                && clock.GetUtcNow() >= expiry
            )
                _store.Remove(key);
            return Task.FromResult(
                _store.TryGetValue(key, out object? value) ? (T?)value : default
            );
        }

        public Task SetAsync<T>(
            string key,
            T value,
            TimeSpan? expiry = null,
            CancellationToken ct = default
        )
        {
            _store[key] = value!;
            Ttls[key] = expiry;
            _expiries[key] = expiry switch
            {
                { } lifetime => clock.GetUtcNow().Add(lifetime),
                null => DateTimeOffset.MaxValue,
            };
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken ct = default)
        {
            _store.Remove(key);
            return Task.CompletedTask;
        }

        public Task<bool> ExistsAsync(string key, CancellationToken ct = default) =>
            Task.FromResult(_store.ContainsKey(key));
    }

    private sealed class Harness
    {
        public required AutomationPairingService Service { get; init; }
        public required AutomationTestDbContext Db { get; init; }
        public required FakeCache Cache { get; init; }
        public required FakeTimeProvider Clock { get; init; }
        public required IRateLimiterPartitionStore Limiter { get; init; }
        public required StepAccessRig Steps { get; init; }
    }

    private static Harness Build(bool rateLimited = false)
    {
        AutomationTestDbContext db = AutomationTestDbContext.New();
        FakeTimeProvider clock = new(new(T0));
        FakeCache cache = new(clock);
        StepAccessRig steps = new();

        AutomationApiTokenService tokens = new(
            db,
            new RecordingEventBus(),
            clock,
            new Infrastructure.AutomationApi.Events.AutomationEventRegistry([]),
            steps.Access
        );

        IRateLimiterPartitionStore limiter = Substitute.For<IRateLimiterPartitionStore>();
        limiter
            .AcquireAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<TimeSpan>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                rateLimited switch
                {
                    true => new(false, 0, TimeSpan.FromSeconds(42)),
                    false => new RateLimitLease(true, 4, TimeSpan.Zero),
                }
            );

        return new()
        {
            Service = new(cache, tokens, limiter, db, clock, steps.Access),
            Steps = steps,
            Db = db,
            Cache = cache,
            Clock = clock,
            Limiter = limiter,
        };
    }

    private static DeviceInfo StreamDeckPlugin() =>
        new() { Kind = "streamdeck", Name = "Office Deck" };

    [Fact]
    public async Task A_minted_code_redeems_into_a_real_scoped_token_exactly_once()
    {
        Harness h = Build();

        Result<PairingCodeDto> minted = await h.Service.MintCodeAsync(
            Channel,
            Operator,
            new() { DeviceLabel = "Studio Deck" }
        );
        minted.IsSuccess.Should().BeTrue(minted.ErrorMessage);
        minted.Value.Code.Should().HaveLength(8);
        minted.Value.ExpiresAt.Should().Be(T0.AddMinutes(5));
        h.Cache.Ttls[$"pair:{minted.Value.Code}"].Should().Be(TimeSpan.FromMinutes(5));

        Result<PairingRedemptionDto> redeemed = await h.Service.RedeemCodeAsync(
            minted.Value.Code,
            "203.0.113.7",
            Backend
        );

        redeemed.IsSuccess.Should().BeTrue(redeemed.ErrorMessage);
        redeemed.Value.BackendUrl.Should().Be(Backend);
        redeemed.Value.Token.Should().StartWith("nnzb_ak_");
        redeemed
            .Value.Scopes.Should()
            .BeEquivalentTo(["invoke", "events", "read"], "the safe default excludes chat");

        // The credential is a REAL token row: hash-only, named as the operator typed it, exact scopes.
        AutomationApiToken row = await h.Db.AutomationApiTokens.SingleAsync();
        row.BroadcasterId.Should().Be(Channel);
        row.CreatedByUserId.Should().Be(Operator);
        row.Name.Should().Be("Studio Deck");
        row.TokenHash.Should().Be(AutomationApiTokenService.HashSecret(redeemed.Value.Token));
        row.ScopesJson.Should().NotContain("chat");

        // Single-use: the same code never yields a second credential.
        Result<PairingRedemptionDto> replay = await h.Service.RedeemCodeAsync(
            minted.Value.Code,
            "203.0.113.7",
            Backend
        );
        replay.IsFailure.Should().BeTrue();
        replay.ErrorCode.Should().Be("UNAUTHENTICATED");
        (await h.Db.AutomationApiTokens.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task A_key_has_exactly_the_name_typed_for_its_code_and_a_taken_name_gets_a_suffix()
    {
        Harness harness = Build();
        List<string> codes = [];
        for (int pairing = 0; pairing < 2; pairing++)
        {
            Result<PairingCodeDto> minted = await harness.Service.MintCodeAsync(
                Channel,
                Operator,
                new() { DeviceLabel = "Desk deck" }
            );
            codes.Add(minted.Value.Code);
            await harness.Service.RedeemCodeAsync(minted.Value.Code, "203.0.113.7", Backend);
        }

        List<string> names = await harness
            .Db.AutomationApiTokens.Select(token => token.Name)
            .ToListAsync();

        names.Should().BeEquivalentTo("Desk deck", $"Desk deck ({codes[1][^4..]})");
    }

    [Fact]
    public async Task Chat_is_granted_only_when_the_operator_asked_at_mint_time()
    {
        Harness h = Build();
        Result<PairingCodeDto> minted = await h.Service.MintCodeAsync(
            Channel,
            Operator,
            new() { DeviceLabel = "Chatty Deck", Scopes = ["invoke", "chat"] }
        );

        Result<PairingRedemptionDto> redeemed = await h.Service.RedeemCodeAsync(
            minted.Value.Code,
            "203.0.113.7",
            Backend
        );

        redeemed.Value.Scopes.Should().BeEquivalentTo(["invoke", "chat"]);
        (await h.Db.AutomationApiTokens.SingleAsync()).ScopesJson.Should().Contain("chat");
    }

    [Fact]
    public async Task An_unknown_code_mints_nothing()
    {
        Harness h = Build();

        Result<PairingRedemptionDto> result = await h.Service.RedeemCodeAsync(
            "WRONGCOD",
            "203.0.113.7",
            Backend
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("UNAUTHENTICATED");
        (await h.Db.AutomationApiTokens.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task A_guard_denial_carries_RetryAfter_and_consumes_nothing()
    {
        Harness h = Build(rateLimited: true);
        Result<PairingCodeDto> minted = await h.Service.MintCodeAsync(
            Channel,
            Operator,
            new() { DeviceLabel = "Deck" }
        );

        Result<PairingRedemptionDto> denied = await h.Service.RedeemCodeAsync(
            minted.Value.Code,
            "203.0.113.7",
            Backend
        );

        denied.IsFailure.Should().BeTrue();
        denied.ErrorCode.Should().Be("RATE_LIMITED");
        denied.ErrorDetail.Should().Be("42", "the Retry-After seconds ride the error detail");
        (await h.Db.AutomationApiTokens.CountAsync()).Should().Be(0);
        (await h.Cache.ExistsAsync($"pair:{minted.Value.Code}"))
            .Should()
            .BeTrue("a denied attempt must not burn the code");
    }

    [Fact]
    public async Task Mint_rejects_an_unknown_scope_and_a_blank_label()
    {
        Harness h = Build();

        Result<PairingCodeDto> badScope = await h.Service.MintCodeAsync(
            Channel,
            Operator,
            new() { DeviceLabel = "Deck", Scopes = ["admin"] }
        );
        badScope.IsFailure.Should().BeTrue();
        badScope.ErrorCode.Should().Be("VALIDATION_FAILED");

        Result<PairingCodeDto> blankLabel = await h.Service.MintCodeAsync(
            Channel,
            Operator,
            new() { DeviceLabel = "  " }
        );
        blankLabel.IsFailure.Should().BeTrue();
        h.Cache.Ttls.Should().BeEmpty("nothing was cached for rejected mints");
    }

    /// <summary>
    /// Stoney decision Q3: a Stream Deck key runs its action as a binding target, so pairing leaves
    /// no wrapper pipeline behind. The keys that ran through a wrapper before still resolve by name.
    /// </summary>
    [Fact]
    public async Task Pairing_a_stream_deck_creates_no_pipeline_rows()
    {
        Harness h = Build();
        Result<PairingCodeDto> minted = await h.Service.MintCodeAsync(
            Channel,
            Operator,
            new() { DeviceLabel = "Studio Deck" }
        );

        Result<PairingRedemptionDto> redeemed = await h.Service.RedeemCodeAsync(
            minted.Value.Code,
            "203.0.113.7",
            Backend
        );

        redeemed.IsSuccess.Should().BeTrue(redeemed.ErrorMessage);
        (await h.Db.Pipelines.CountAsync()).Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_device_paired_by_code_gets_the_picked_steps_or_no_list_at_all(bool picks)
    {
        Harness harness = Build();
        Result<PairingCodeDto> minted = await harness.Service.MintCodeAsync(
            Channel,
            Operator,
            new()
            {
                DeviceLabel = "Studio Deck",
                AllowedSteps = picks ? [StepAccessRig.Chat] : null,
            }
        );

        Result<PairingRedemptionDto> redeemed = await harness.Service.RedeemCodeAsync(
            minted.Value.Code,
            "203.0.113.7",
            Backend
        );

        redeemed.IsSuccess.Should().BeTrue(redeemed.ErrorMessage);
        AutomationApiToken row = await harness.Db.AutomationApiTokens.SingleAsync();
        row.GetAllowedSteps().Should().BeEquivalentTo(picks ? new[] { StepAccessRig.Chat } : null);
        row.ExpiresAt.Should().Be(T0.AddDays(30));
    }

    [Fact]
    public async Task A_code_with_a_step_the_operator_may_not_run_is_refused_before_a_device_sees_it()
    {
        Harness harness = Build();
        harness.Steps.Take(Operator, StepAccessRig.Stream);

        Result<PairingCodeDto> minted = await harness.Service.MintCodeAsync(
            Channel,
            Operator,
            new() { DeviceLabel = "Studio Deck", AllowedSteps = [StepAccessRig.Stream] }
        );

        minted.ErrorCode.Should().Be("FORBIDDEN");
        minted.ErrorMessage.Should().Contain(StepAccessRig.Stream);
        harness.Cache.Ttls.Should().BeEmpty("no code was made");
    }

    [Fact]
    public async Task Approving_with_a_step_the_operator_may_not_run_is_refused_and_the_code_still_works()
    {
        Harness harness = Build();
        harness.Steps.Take(Operator, StepAccessRig.Stream);
        Result<DeviceInitDto> pairing = await harness.Service.InitDeviceAsync(
            StreamDeckPlugin(),
            Backend,
            scopes: null
        );

        Result refused = await harness.Service.ApproveDeviceAsync(
            Channel,
            Operator,
            pairing.Value.UserCode,
            allowedSteps: [StepAccessRig.Stream]
        );
        Result<DevicePollDto> waiting = await harness.Service.PollDeviceAsync(
            pairing.Value.DeviceCode
        );
        Result approved = await harness.Service.ApproveDeviceAsync(
            Channel,
            Operator,
            pairing.Value.UserCode,
            allowedSteps: [StepAccessRig.Music]
        );
        Result<DevicePollDto> paired = await harness.Service.PollDeviceAsync(
            pairing.Value.DeviceCode
        );

        refused.ErrorCode.Should().Be("FORBIDDEN");
        waiting.Value.Status.Should().Be("pending");
        approved.IsSuccess.Should().BeTrue(approved.ErrorMessage);
        paired.Value.Status.Should().Be("approved");
        AutomationApiToken row = await harness.Db.AutomationApiTokens.SingleAsync();
        row.GetAllowedSteps().Should().Equal(StepAccessRig.Music);
    }

    [Fact]
    public async Task Device_init_then_approve_then_poll_yields_a_real_scoped_token()
    {
        Harness h = Build();

        Result<DeviceInitDto> init = await h.Service.InitDeviceAsync(
            StreamDeckPlugin(),
            Backend,
            scopes: null,
            CancellationToken.None
        );
        init.IsSuccess.Should().BeTrue(init.ErrorMessage);
        init.Value.UserCode.Should().HaveLength(8);
        init.Value.VerificationUri.Should()
            .Be($"{Backend}/api/v1/automation/pair/device/approve?code={init.Value.UserCode}");

        // Not approved yet — poll must stay pending and mint nothing.
        Result<DevicePollDto> pendingPoll = await h.Service.PollDeviceAsync(init.Value.DeviceCode);
        pendingPoll.IsSuccess.Should().BeTrue();
        pendingPoll.Value.Status.Should().Be("pending");
        pendingPoll.Value.Token.Should().BeNull();

        Result approved = await h.Service.ApproveDeviceAsync(
            Channel,
            Operator,
            init.Value.UserCode
        );
        approved.IsSuccess.Should().BeTrue(approved.ErrorMessage);

        Result<DevicePollDto> approvedPoll = await h.Service.PollDeviceAsync(init.Value.DeviceCode);
        approvedPoll.IsSuccess.Should().BeTrue(approvedPoll.ErrorMessage);
        approvedPoll.Value.Status.Should().Be("approved");
        approvedPoll.Value.Token.Should().NotBeNullOrEmpty();
        approvedPoll.Value.BackendUrl.Should().Be(Backend);

        AutomationApiToken row = await h.Db.AutomationApiTokens.SingleAsync();
        row.BroadcasterId.Should().Be(Channel);
        row.CreatedByUserId.Should().Be(Operator);
        row.Name.Should().Be("streamdeck: Office Deck");
        row.TokenHash.Should().Be(AutomationApiTokenService.HashSecret(approvedPoll.Value.Token!));

        // The mint is one-shot: polling again after a successful mint finds nothing left to give out.
        Result<DevicePollDto> replay = await h.Service.PollDeviceAsync(init.Value.DeviceCode);
        replay.IsFailure.Should().BeTrue();
        replay.ErrorCode.Should().Be("NOT_FOUND");
        (await h.Db.AutomationApiTokens.CountAsync())
            .Should()
            .Be(1, "the replayed poll must not mint a second token");
    }

    [Fact]
    public async Task Approving_a_stream_deck_device_creates_no_pipeline_rows_either()
    {
        Harness h = Build();
        Result<DeviceInitDto> init = await h.Service.InitDeviceAsync(
            StreamDeckPlugin(),
            Backend,
            scopes: null,
            CancellationToken.None
        );
        await h.Service.ApproveDeviceAsync(Channel, Operator, init.Value.UserCode);
        Result<DevicePollDto> polled = await h.Service.PollDeviceAsync(init.Value.DeviceCode);

        polled.IsSuccess.Should().BeTrue(polled.ErrorMessage);
        (await h.Db.Pipelines.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task An_unknown_or_expired_user_code_is_rejected_by_approve()
    {
        Harness h = Build();

        Result approved = await h.Service.ApproveDeviceAsync(Channel, Operator, "WRONGCOD");

        approved.IsFailure.Should().BeTrue();
        approved.ErrorCode.Should().Be("UNAUTHENTICATED");
    }

    [Fact]
    public async Task A_pending_device_can_be_read_until_its_code_expires_and_is_then_refused_like_approve()
    {
        Harness harness = Build();
        Result<DeviceInitDto> init = await harness.Service.InitDeviceAsync(
            StreamDeckPlugin(),
            Backend,
            ["invoke", "chat"],
            CancellationToken.None
        );
        string userCode = init.Value.UserCode;

        harness.Clock.Advance(TimeSpan.FromMinutes(9));
        Result<PendingDeviceDto> pending = await harness.Service.GetPendingDeviceAsync(
            Operator,
            userCode
        );
        harness.Clock.Advance(TimeSpan.FromMinutes(1));
        Result<PendingDeviceDto> expired = await harness.Service.GetPendingDeviceAsync(
            Operator,
            userCode
        );
        Result approve = await harness.Service.ApproveDeviceAsync(Channel, Operator, userCode);

        pending
            .Value.Should()
            .BeEquivalentTo(
                new PendingDeviceDto(
                    "streamdeck",
                    "Office Deck",
                    ["invoke", "chat"],
                    T0.AddMinutes(10)
                )
            );
        approve.ErrorCode.Should().Be("UNAUTHENTICATED");
        expired.ErrorCode.Should().Be(approve.ErrorCode);
        expired.ErrorMessage.Should().Be(approve.ErrorMessage);
    }

    [Fact]
    public async Task A_user_code_can_only_ever_be_approved_once()
    {
        Harness h = Build();
        Result<DeviceInitDto> init = await h.Service.InitDeviceAsync(
            StreamDeckPlugin(),
            Backend,
            scopes: null,
            CancellationToken.None
        );

        Result first = await h.Service.ApproveDeviceAsync(Channel, Operator, init.Value.UserCode);
        first.IsSuccess.Should().BeTrue();

        Result second = await h.Service.ApproveDeviceAsync(Channel, Operator, init.Value.UserCode);
        second.IsFailure.Should().BeTrue("the user-code index is consumed on first approval");
    }

    [Fact]
    public async Task Polling_an_unknown_device_code_fails_without_minting()
    {
        Harness h = Build();

        Result<DevicePollDto> poll = await h.Service.PollDeviceAsync("not-a-real-device-code");

        poll.IsFailure.Should().BeTrue();
        poll.ErrorCode.Should().Be("NOT_FOUND");
        (await h.Db.AutomationApiTokens.CountAsync()).Should().Be(0);
    }
}
