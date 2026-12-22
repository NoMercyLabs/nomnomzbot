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
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch.WebApi;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Notifications.Sources;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;
using NomNomzBot.Infrastructure.Twitch.WebApi;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Twitch.WebApi;

/// <summary>
/// The fail-safe around Twitch's web API: the real gateway, token store (over the real vault), health store,
/// re-check service, badge service and attention source run together; only the web API itself is faked.
/// </summary>
public sealed class TwitchWebApiGatewayTests
{
    private static readonly Guid Channel = Guid.Parse("0197c000-0000-7000-8000-0000000000d1");
    private static readonly Guid Owner = Guid.Parse("0197c000-0000-7000-8000-0000000000d2");
    private const string ChannelTwitchId = "4401";
    private const string SessionToken = "abcdefghijklmnopqrstuvwxyz012345";

    private const string BadgeAnswer = """
        {"data":{"user":{"self":{
          "availableBadges":[
            {"setID":"subscriber","version":"12","title":"1-Year Subscriber","imageURL":"https://x/sub.png"},
            {"setID":"premium","version":"1","title":"Prime Gaming","imageURL":"https://x/prime.png"}
          ],
          "selectedBadge":{"setID":"premium","version":"1"}
        }}}}
        """;

    [Fact]
    public async Task Saving_a_token_probes_each_capability_and_the_badge_choice_reads_through_the_web_api()
    {
        Harness harness = await Harness.CreateAsync(Ok(BadgeAnswer), Ok(BadgeAnswer));

        Result<TwitchWebAccessDto> saved = await harness.Access.SaveTokenAsync(
            Channel,
            Owner,
            $"  {SessionToken}  "
        );
        Result<TwitchBadgeChoiceDto> choice = await harness.Badges.GetAsync(Channel);

        saved.Value.HasToken.Should().BeTrue();
        saved
            .Value.Capabilities.Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(
                new
                {
                    Name = TwitchWebCapabilities.WornBadge,
                    State = TwitchWebHealthStates.Working,
                }
            );
        choice.Value.Badges.Select(badge => badge.SetId).Should().Equal("subscriber", "premium");
        choice.Value.SelectedSetId.Should().Be("premium");
        harness.Wire.Requests.Should().HaveCount(2);
        RecordedRequest first = harness.Wire.Requests[0];
        first.Uri.Should().Be(TwitchWebApiGateway.Endpoint);
        first.AuthorizationParameter.Should().Be(SessionToken, "the trimmed token signs the call");
        first.ClientId.Should().Be(TwitchWebApiGateway.WebClientId);
        first.Body.Should().Contain($"\"channelID\":\"{ChannelTwitchId}\"");
    }

    [Fact]
    public async Task A_refused_sign_in_hides_the_feature_with_one_notice_to_enter_the_token_again_and_no_timed_recheck()
    {
        Harness harness = await Harness.CreateAsync(
            Ok(BadgeAnswer),
            Status(HttpStatusCode.Unauthorized)
        );
        await harness.Access.SaveTokenAsync(Channel, Owner, SessionToken);

        Result<TwitchBadgeChoiceDto> choice = await harness.Badges.GetAsync(Channel);

        choice.IsSuccess.Should().BeFalse();
        choice.ErrorCode.Should().Be("FEATURE_DISABLED");
        TwitchWebCapabilityDto state = await harness.StateAsync();
        state.State.Should().Be(TwitchWebHealthStates.Broken);
        state.Reason.Should().Be(TwitchWebBrokenReasons.SignInEnded);
        (await harness.DueChecksAtAsync(TimeSpan.FromHours(2))).Should().BeEmpty();
        ActionRequiredItemDto notice = (await harness.NoticesAsync())
            .Should()
            .ContainSingle()
            .Subject;
        notice.TitleKey.Should().Be("attention_twitch_web_worn_badge_title");
        notice.MessageKey.Should().Be("attention_twitch_web_sign_in_ended_message");
    }

    [Fact]
    public async Task A_changed_answer_shape_breaks_the_capability_and_repeated_failures_keep_one_notice_with_backoff()
    {
        const string missingSelected = """
            {"data":{"user":{"self":{"availableBadges":[],"extraField":1}}}}
            """;
        Harness harness = await Harness.CreateAsync(
            Ok(BadgeAnswer),
            Ok(missingSelected),
            Ok(missingSelected)
        );
        await harness.Access.SaveTokenAsync(Channel, Owner, SessionToken);

        await harness.Badges.GetAsync(Channel);
        List<ActionRequiredItemDto> afterFirst = await harness.NoticesAsync();
        harness.Clock.Advance(TimeSpan.FromMinutes(15));
        await harness.Recheck.RecheckDueAsync(CancellationToken.None);
        List<ActionRequiredItemDto> afterSecond = await harness.NoticesAsync();

        (await harness.StateAsync()).Reason.Should().Be(TwitchWebBrokenReasons.ShapeChanged);
        afterFirst.Should().ContainSingle();
        afterSecond.Select(item => item.Id).Should().Equal(afterFirst.Select(item => item.Id));
        (await harness.DueChecksAtAsync(TimeSpan.FromMinutes(29)))
            .Should()
            .BeEmpty("the second failure waits 30 minutes");
        (await harness.DueChecksAtAsync(TimeSpan.FromMinutes(30))).Should().ContainSingle();
    }

    [Fact]
    public async Task An_integrity_error_marks_the_capability_blocked_by_the_browser_check()
    {
        const string integrity = """
            {"errors":[{"message":"failed integrity check","path":["selectChannelBadge"]}],"data":null}
            """;
        Harness harness = await Harness.CreateAsync(Ok(BadgeAnswer), Ok(integrity));
        await harness.Access.SaveTokenAsync(Channel, Owner, SessionToken);

        Result<TwitchBadgeChoiceDto> selected = await harness.Badges.SelectAsync(
            Channel,
            new SelectTwitchBadgeDto("subscriber", "12")
        );

        selected.IsSuccess.Should().BeFalse();
        (await harness.StateAsync()).Reason.Should().Be(TwitchWebBrokenReasons.BrowserCheck);
        harness.Wire.Requests[1].Body.Should().Contain("\"badgeSetID\":\"subscriber\"");
        (await harness.NoticesAsync())
            .Should()
            .ContainSingle()
            .Which.MessageKey.Should()
            .Be("attention_twitch_web_browser_check_message");
    }

    [Fact]
    public async Task A_web_api_that_throws_on_every_call_never_throws_out_never_leaks_the_token_and_comes_back_after_the_recheck()
    {
        Harness harness = await Harness.CreateAsync(Throws(), Throws(), Ok(BadgeAnswer));

        Result<TwitchWebAccessDto> saved = await harness.Access.SaveTokenAsync(
            Channel,
            Owner,
            SessionToken
        );
        Result<TwitchBadgeChoiceDto> choice = await harness.Badges.GetAsync(Channel);

        saved.Value.HasToken.Should().BeTrue("the token is kept; only the feature is hidden");
        choice.ErrorCode.Should().Be("FEATURE_DISABLED");
        $"{choice.ErrorMessage} {choice.ErrorDetail}".Should().NotContain(SessionToken);
        (await harness.StateAsync()).Reason.Should().Be(TwitchWebBrokenReasons.Network);
        (await harness.NoticesAsync()).Should().ContainSingle();

        harness.Clock.Advance(TimeSpan.FromMinutes(29));
        await harness.Recheck.RecheckDueAsync(CancellationToken.None);
        harness.Wire.Requests.Should().HaveCount(2, "a second failure waits 30 minutes");

        harness.Clock.Advance(TimeSpan.FromMinutes(1));
        await harness.Recheck.RecheckDueAsync(CancellationToken.None);

        (await harness.StateAsync()).State.Should().Be(TwitchWebHealthStates.Working);
        (await harness.NoticesAsync()).Should().BeEmpty();
        harness.Wire.Requests.Should().HaveCount(3);
    }

    [Fact]
    public async Task Removing_the_token_forgets_every_state_and_no_call_leaves_the_process()
    {
        Harness harness = await Harness.CreateAsync(Ok(BadgeAnswer));
        await harness.Access.SaveTokenAsync(Channel, Owner, SessionToken);

        Result<TwitchWebAccessDto> removed = await harness.Access.RemoveTokenAsync(Channel);
        Result<TwitchBadgeChoiceDto> choice = await harness.Badges.GetAsync(Channel);

        removed.Value.HasToken.Should().BeFalse();
        removed.Value.Capabilities.Single().State.Should().Be(TwitchWebHealthStates.Unknown);
        choice.ErrorCode.Should().Be("NOT_FOUND");
        harness
            .Wire.Requests.Should()
            .ContainSingle("only the probe at save time reached the web API");
    }

    [Fact]
    public async Task Calls_over_the_per_minute_budget_are_refused_without_reaching_twitch_or_breaking_the_feature()
    {
        Harness harness = await Harness.CreateAsync(
            Enumerable.Repeat(Ok(BadgeAnswer), TwitchWebCallBudget.CallsPerMinute).ToArray()
        );
        await harness.Access.SaveTokenAsync(Channel, Owner, SessionToken);

        List<Result<TwitchBadgeChoiceDto>> reads = [];
        for (int i = 0; i < TwitchWebCallBudget.CallsPerMinute; i++)
            reads.Add(await harness.Badges.GetAsync(Channel));

        reads[^1].ErrorCode.Should().Be("RATE_LIMITED");
        harness.Wire.Requests.Should().HaveCount(TwitchWebCallBudget.CallsPerMinute);
        (await harness.StateAsync()).State.Should().Be(TwitchWebHealthStates.Working);
    }

    private static Func<HttpResponseMessage> Ok(string body) =>
        () => RecordingHelixHandler.Json(HttpStatusCode.OK, body);

    private static Func<HttpResponseMessage> Status(HttpStatusCode status) =>
        () => RecordingHelixHandler.Json(status, "{}");

    private static Func<HttpResponseMessage> Throws() =>
        () => throw new HttpRequestException("connection reset");

    private sealed class Harness
    {
        public required AuthDbContext Db { get; init; }
        public required FakeTimeProvider Clock { get; init; }
        public required RecordingHelixHandler Wire { get; init; }
        public required ITwitchWebAccessService Access { get; init; }
        public required ITwitchBadgeChoiceService Badges { get; init; }
        public required ITwitchWebCapabilityHealth Health { get; init; }
        public required TwitchWebRecheckService Recheck { get; init; }

        public static async Task<Harness> CreateAsync(params Func<HttpResponseMessage>[] answers)
        {
            AuthDbContext db = AuthTestBuilder.NewContext();
            db.Channels.Add(
                new()
                {
                    Id = Channel,
                    OwnerUserId = Owner,
                    TwitchChannelId = ChannelTwitchId,
                    Name = "owner",
                    NameNormalized = "owner",
                }
            );
            await db.SaveChangesAsync();

            FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
            ITokenProtector protector = AuthTestBuilder.RealTokenProtector(
                db,
                out ISubjectKeyService keys
            );
            IntegrationTokenVault vault = new(
                db,
                protector,
                keys,
                Substitute.For<IScopeGrantService>(),
                new RecordingEventBus(),
                clock,
                NullLogger<IntegrationTokenVault>.Instance
            );
            RecordingHelixHandler wire = new(answers);
            TwitchWebTokenStore tokens = new(db, vault);
            TwitchWebCapabilityHealthStore health = new(
                db,
                Substitute.For<IActionRequiredChangeNotifier>(),
                clock
            );
            TwitchWebApiGateway gateway = new(
                new HttpClient(wire),
                db,
                tokens,
                health,
                new TwitchWebCallBudget(),
                NullLogger<TwitchWebApiGateway>.Instance
            );
            ServiceCollection services = new();
            services.AddSingleton<ITwitchWebCapabilityHealth>(health);
            services.AddSingleton<ITwitchWebApiGateway>(gateway);

            return new()
            {
                Db = db,
                Clock = clock,
                Wire = wire,
                Access = new TwitchWebAccessService(tokens, health, gateway),
                Badges = new TwitchBadgeChoiceService(gateway),
                Health = health,
                Recheck = new TwitchWebRecheckService(
                    services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
                    clock
                ),
            };
        }

        public async Task<TwitchWebCapabilityDto> StateAsync() =>
            (await Health.ListAsync(Channel)).Single(capability =>
                capability.Name == TwitchWebCapabilities.WornBadge
            );

        public async Task<List<ActionRequiredItemDto>> NoticesAsync() =>
            (
                await new TwitchWebCapabilitySource(Db).GetItemsAsync(
                    Channel,
                    new HashSet<string>()
                )
            ).Value;

        public Task<IReadOnlyList<TwitchWebDueCheck>> DueChecksAtAsync(TimeSpan later)
        {
            FakeTimeProvider probeClock = new(Clock.GetUtcNow() + later);
            TwitchWebCapabilityHealthStore store = new(
                Db,
                Substitute.For<IActionRequiredChangeNotifier>(),
                probeClock
            );
            return store.ListDueChecksAsync();
        }
    }
}
