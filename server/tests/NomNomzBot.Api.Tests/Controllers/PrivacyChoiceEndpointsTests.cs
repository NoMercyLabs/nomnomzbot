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
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Analytics;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// A withdrawn consent or an opt-out is believed at once: the endpoints run over the real services and a
/// real SQLite database, and the refusal, the board answer and the stored rows are what is asserted.
/// </summary>
public sealed class PrivacyChoiceEndpointsTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000ee001");
    private static readonly Guid OtherChannel = Guid.Parse("0192a000-0000-7000-8000-0000000ee002");
    private static readonly Guid Viewer = Guid.Parse("0192a000-0000-7000-8000-0000000ee101");
    private static readonly Guid Bystander = Guid.Parse("0192a000-0000-7000-8000-0000000ee102");
    private const string ViewerExternalId = "4242";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly FakeTimeProvider _clock = new(new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero));
    private readonly GdprController _gdpr;

    public PrivacyChoiceEndpointsTests()
    {
        _connection.Open();
        _db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
        _db.Users.Add(
            new()
            {
                Id = Viewer,
                TwitchUserId = ViewerExternalId,
                Username = "viewer",
                UsernameNormalized = "viewer",
                DisplayName = "Viewer",
            }
        );
        _db.SaveChanges();

        ICurrentUserService currentUser = Substitute.For<ICurrentUserService>();
        currentUser.UserId.Returns(Viewer.ToString());
        currentUser.IsAuthenticated.Returns(true);
        ICurrentTenantService currentTenant = Substitute.For<ICurrentTenantService>();
        currentTenant.BroadcasterId.Returns(Channel);

        IEventBus events = Substitute.For<IEventBus>();
        ConsentService consents = new(_db, events, _clock, NullLogger<ConsentService>.Instance);
        ErasureService erasure = new(
            _db,
            new UnitOfWork(_db),
            Substitute.For<IIntegrationTokenVault>(),
            Substitute.For<ISubjectKeyService>(),
            consents,
            Substitute.For<ISessionRevocationService>(),
            events,
            [],
            Substitute.For<IRunOnceGuard>(),
            _clock,
            NullLogger<ErasureService>.Instance
        );
        _gdpr = new(erasure, consents, currentUser, currentTenant);
    }

    [Fact]
    public async Task Withdrawing_the_age_consent_closes_gambling()
    {
        AgeConsentService ageConsent = new(_db, Substitute.For<IEventBus>(), _clock);
        (
            await ageConsent.GrantAsync(
                Channel,
                new GrantAgeConsentRequest(Viewer, "self_confirm", null, null)
            )
        )
            .IsSuccess.Should()
            .BeTrue();
        (await ageConsent.HasGrantedAsync(Channel, Viewer)).Value.Should().BeTrue();

        await _gdpr.WithdrawConsent("age_18_gambling", Channel, CancellationToken.None);

        (await ageConsent.HasGrantedAsync(Channel, Viewer)).Value.Should().BeFalse();
    }

    [Fact]
    public async Task Opting_out_in_a_channel_takes_the_person_off_its_leaderboard()
    {
        LeaderboardConfig config = new()
        {
            BroadcasterId = Channel,
            Metric = "balance",
            Scope = "channel",
            Period = "alltime",
            TopN = 10,
        };
        _db.LeaderboardConfigs.Add(config);
        _db.CurrencyAccounts.Add(Account(Viewer, ViewerExternalId, 500));
        _db.CurrencyAccounts.Add(Account(Bystander, "7", 100));
        await _db.SaveChangesAsync();

        await _gdpr.RequestOptOut(everyChannel: false, CancellationToken.None);

        EconomyLeaderboardService boards = new(_db, _clock);
        (await boards.GetRankingAsync(Channel, config.Id, null))
            .Value.Select(entry => entry.SubjectUserId)
            .Should()
            .Equal(Bystander);
        LeaderboardOptOut row = await _db.LeaderboardOptOuts.IgnoreQueryFilters().SingleAsync();
        row.HeldByPrivacy.Should().BeTrue();

        await _gdpr.OptBackIn(everyChannel: false, CancellationToken.None);

        (await boards.GetRankingAsync(Channel, config.Id, null))
            .Value.Select(entry => entry.SubjectUserId)
            .Should()
            .Equal(Viewer, Bystander);
    }

    [Fact]
    public async Task Opting_back_in_keeps_the_leaderboard_opt_out_the_person_made_themselves()
    {
        EconomyLeaderboardService boards = new(_db, _clock);
        await boards.OptOutAsync(Channel, Viewer);
        await _gdpr.RequestOptOut(everyChannel: false, CancellationToken.None);

        await _gdpr.OptBackIn(everyChannel: false, CancellationToken.None);

        (await boards.GetConsentAsync(Channel, Viewer)).Value.OptedIn.Should().BeFalse();
    }

    [Fact]
    public async Task A_profile_made_after_an_every_channel_opt_out_is_opted_out()
    {
        await _gdpr.RequestOptOut(everyChannel: true, CancellationToken.None);

        IUserService users = Substitute.For<IUserService>();
        users
            .GetOrCreateAsync(
                ViewerExternalId,
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Person(Viewer)));
        await new ViewerResolver(_db, users).ResolveAsync(
            OtherChannel,
            "twitch",
            ViewerExternalId,
            "viewer",
            "Viewer"
        );
        await _db.SaveChangesAsync();

        ViewerProfile profile = await _db
            .ViewerProfiles.IgnoreQueryFilters()
            .SingleAsync(p => p.BroadcasterId == OtherChannel && p.ViewerUserId == Viewer);
        profile.IsAnalyticsOptedOut.Should().BeTrue();

        await _gdpr.OptBackIn(everyChannel: true, CancellationToken.None);

        profile.IsAnalyticsOptedOut.Should().BeFalse();
    }

    [Fact]
    public async Task The_state_says_which_opt_outs_the_caller_has()
    {
        (await StateAsync()).Should().Be(new PrivacyOptOutStateDto(false, false));

        await _gdpr.RequestOptOut(everyChannel: false, CancellationToken.None);
        (await StateAsync()).Should().Be(new PrivacyOptOutStateDto(true, false));

        await _gdpr.RequestOptOut(everyChannel: true, CancellationToken.None);
        (await StateAsync()).Should().Be(new PrivacyOptOutStateDto(true, true));

        await _gdpr.OptBackIn(everyChannel: false, CancellationToken.None);
        (await StateAsync()).Should().Be(new PrivacyOptOutStateDto(false, true));

        await _gdpr.OptBackIn(everyChannel: true, CancellationToken.None);
        (await StateAsync()).Should().Be(new PrivacyOptOutStateDto(false, false));
    }

    [Fact]
    public async Task A_leaderboard_left_without_privacy_is_not_reported_as_an_opt_out()
    {
        await new EconomyLeaderboardService(_db, _clock).OptOutAsync(Channel, Viewer);

        (await StateAsync()).Should().Be(new PrivacyOptOutStateDto(false, false));
    }

    [Fact]
    public async Task Requests_are_listed_newest_first()
    {
        await _gdpr.RequestOptOut(everyChannel: false, CancellationToken.None);
        _clock.Advance(TimeSpan.FromDays(1));
        await _gdpr.RequestOptOut(everyChannel: true, CancellationToken.None);

        IActionResult result = await _gdpr.ListRequests(
            new PageRequestDto(),
            CancellationToken.None
        );

        PaginatedResponse<ErasureRequestDto> page = ((OkObjectResult)result)
            .Value.Should()
            .BeOfType<PaginatedResponse<ErasureRequestDto>>()
            .Subject;
        page.Data.Select(request => request.RequestedAt)
            .Should()
            .HaveCount(2)
            .And.BeInDescendingOrder();
    }

    private async Task<PrivacyOptOutStateDto> StateAsync()
    {
        IActionResult result = await _gdpr.GetOptOutState(CancellationToken.None);
        return ((OkObjectResult)result)
            .Value.Should()
            .BeOfType<StatusResponseDto<PrivacyOptOutStateDto>>()
            .Subject.Data!;
    }

    private static CurrencyAccount Account(Guid viewer, string externalId, long balance) =>
        new()
        {
            BroadcasterId = Channel,
            ViewerUserId = viewer,
            ViewerTwitchUserId = externalId,
            Balance = balance,
        };

    private static UserDto Person(Guid id) =>
        new(
            id.ToString(),
            "viewer",
            "Viewer",
            ProfileImageUrl: null,
            Email: null,
            CreatedAt: DateTime.UnixEpoch,
            LastLoginAt: DateTime.UnixEpoch
        );

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
