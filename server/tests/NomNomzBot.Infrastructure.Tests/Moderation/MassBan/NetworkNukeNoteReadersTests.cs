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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Trust.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Trust;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// WP-DOC-233: a nuke that met an account a list already holds only notes it. No reader shows that note as a new
/// restriction, also not after the nuke took the account over.
/// </summary>
public sealed class NetworkNukeNoteReadersTests : IDisposable
{
    private const string Target = "1001";

    private readonly MassBanTestWorld _world = new();
    private readonly Guid _ownId;

    public NetworkNukeNoteReadersTests()
    {
        _ownId = _world.OwnChannel("9001", "stoney");
        _world.ServedChannel("5001", "opted_in");
    }

    public void Dispose() => _world.Db.Dispose();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_action_log_and_its_total_hold_only_the_ban(bool takenOver)
    {
        await NoteAsync(takenOver);

        Result<PagedList<ModerationActionLog>> log = await Moderation()
            .GetActionsAsync(_ownId.ToString(), new PaginationParams(1, 25));

        log.Value.Items.Select(action => action.Action).Should().Equal("nuke");
        log.Value.TotalCount.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_person_card_names_the_ban_as_the_last_action(bool takenOver)
    {
        await NoteAsync(takenOver);

        Result<UserModerationContextDto> card = await Moderation()
            .GetUserContextAsync(_ownId.ToString(), Target);

        card.Value.RecentActions.Select(action => action.Action).Should().Equal("nuke");
        card.Value.LastActionType.Should().Be("nuke");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_rebuilt_history_names_the_ban_as_the_last_action(bool takenOver)
    {
        Guid person = Guid.NewGuid();
        _world.Db.Users.Add(
            new()
            {
                Id = person,
                TwitchUserId = Target,
                Username = "troll",
                UsernameNormalized = "troll",
                DisplayName = "Troll",
            }
        );
        _world.Db.UserIdentities.Add(
            new()
            {
                UserId = person,
                Provider = AuthEnums.Platform.Twitch,
                ProviderUserId = Target,
                ProviderUsername = "troll",
            }
        );
        await NoteAsync(takenOver);

        await Projection().RebuildAsync(_ownId);

        UserModerationHistory history = await _world.Db.UserModerationHistories.SingleAsync();
        history.LastActionType.Should().Be("nuke");
    }

    // A list restricts the account in the other channel, then a nuke bans it here and notes it there.
    private async Task NoteAsync(bool takenOver)
    {
        await _world.RunListAsync(Target);
        _world.Clock.Advance(TimeSpan.FromHours(1));
        await _world.RunNukeAsync(_world.Nuke(), Target);
        if (takenOver)
            await _world.TakeListBackAsync(
                await _world.Db.MassBanBatches.Select(batch => batch.Id).FirstAsync()
            );
    }

    private ModerationService Moderation() =>
        new(
            _world.Db,
            _world.Moderation,
            _world.Moderators,
            Substitute.For<IChannelRegistry>(),
            _world.Clock,
            NullLogger<ModerationService>.Instance,
            new RecordingEventBus(),
            Substitute.For<IChannelPlatformModerator>(),
            _world.Flags()
        );

    private ModerationProjectionService Projection()
    {
        ITrustPolicyService trustPolicy = Substitute.For<ITrustPolicyService>();
        trustPolicy
            .GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(TrustScoreCalculator.DefaultPolicy);
        RecordingEventBus events = new();
        return new(
            _world.Db,
            Moderation(),
            trustPolicy,
            events,
            _world.Clock,
            NullLogger<ModerationProjectionService>.Instance,
            new UserIdentityService(
                _world.Db,
                Substitute.For<IServiceScopeFactory>(),
                _world.Clock,
                events
            )
        );
    }
}
