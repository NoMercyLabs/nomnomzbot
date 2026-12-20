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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// On a channel that never onboarded there is no owner token, so the signed-in moderator's OWN Twitch access is
/// the floor (Stoney, 2026-11-06). A dashboard request signs as the moderator who is asking, not only as a
/// moderator who happens to be reading chat; only onboarding raises it to the owner.
/// </summary>
public sealed class ActingModeratorResolverServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192c000-0000-7000-8000-0000000000a1");
    private static readonly Guid Owner = Guid.Parse("0192c000-0000-7000-8000-0000000000a2");
    private static readonly Guid Moderator = Guid.Parse("0192c000-0000-7000-8000-0000000000a3");

    private static AppDbContext Seed(bool onboarded, ManagementRole? moderatorRole)
    {
        AppDbContext db = SqliteAppDbContext.Open();
        db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = Owner,
                Name = "kenku",
                NameNormalized = "kenku",
                TwitchChannelId = "170805317",
                IsOnboarded = onboarded,
            }
        );
        if (moderatorRole is { } role)
            db.ChannelMemberships.Add(
                new()
                {
                    BroadcasterId = Channel,
                    UserId = Moderator,
                    ManagementRole = role,
                    Source = MembershipSource.TwitchBadge,
                }
            );
        db.SaveChanges();
        return db;
    }

    private static ActingModeratorResolverService Resolver(
        AppDbContext db,
        Guid? signedInUser,
        Guid? readingModerator = null,
        Guid? listedModerator = null
    )
    {
        IModeratorChatReaders readers = Substitute.For<IModeratorChatReaders>();
        List<ModeratorChatReaderStatus> reading = readingModerator is { } reader
            ?
            [
                new ModeratorChatReaderStatus(
                    "170805317",
                    ModeratorChatReaderState.Reading,
                    reader,
                    null
                ),
            ]
            : [];
        readers.Snapshot().Returns(_ => reading);
        List<Guid> listed = listedModerator is { } also ? [also] : [];
        readers.ModeratorsOf("170805317").Returns(_ => listed);
        ICurrentUserService currentUser = Substitute.For<ICurrentUserService>();
        currentUser.UserId.Returns(signedInUser?.ToString());
        currentUser.IsAuthenticated.Returns(signedInUser is not null);
        return new(db, readers, currentUser);
    }

    [Fact]
    public async Task A_signed_in_moderator_signs_as_themself_on_a_channel_that_is_not_onboarded()
    {
        AppDbContext db = Seed(onboarded: false, ManagementRole.Moderator);

        Result<ActingModerator> acting = await Resolver(db, Moderator).ResolveAsync(Channel);

        acting.IsSuccess.Should().BeTrue(acting.ErrorMessage);
        acting.Value.OperatorUserId.Should().Be(Moderator);
        acting.Value.BroadcasterTwitchId.Should().Be("170805317");
    }

    [Fact]
    public async Task An_onboarded_channel_still_signs_as_its_owner_even_with_a_moderator_signed_in()
    {
        AppDbContext db = Seed(onboarded: true, ManagementRole.Moderator);

        Result<ActingModerator> acting = await Resolver(db, Moderator).ResolveAsync(Channel);

        acting.Value.OperatorUserId.Should().Be(Owner);
    }

    // Stoney, 2026-11-18: "EVERYTHING IS OPT-IN". With no person asking, the bot acts in a moderator's name
    // on a channel that did not onboard only when that streamer's yes is on record for that moderator.
    [Fact]
    public async Task An_automatic_action_on_a_channel_that_did_not_opt_in_is_refused()
    {
        AppDbContext db = Seed(onboarded: false, ManagementRole.Moderator);

        Result<ActingModerator> acting = await Resolver(db, signedInUser: null, Moderator)
            .ResolveAsync(Channel);

        acting.IsFailure.Should().BeTrue();
        acting.ErrorCode.Should().Be("NOT_OPTED_IN");
    }

    [Fact]
    public async Task An_automatic_action_signs_as_the_reading_moderator_once_the_streamer_opted_in()
    {
        AppDbContext db = Seed(onboarded: false, ManagementRole.Moderator);
        db.ModeratorMassBanOptIns.Add(
            new()
            {
                OperatorUserId = Moderator,
                BroadcasterTwitchId = "170805317",
                BroadcasterLogin = "kenku",
                Note = "asked in Discord",
                RecordedAt = DateTime.UtcNow,
            }
        );
        db.SaveChanges();

        Result<ActingModerator> acting = await Resolver(db, signedInUser: null, Moderator)
            .ResolveAsync(Channel);

        acting.IsSuccess.Should().BeTrue(acting.ErrorMessage);
        acting.Value.OperatorUserId.Should().Be(Moderator);
    }

    // Stoney, 2026-11-19: "Your own yes is enough." A moderator may ban there already, so their own switch
    // lets spam defence act in their name while they read the chat.
    [Fact]
    public async Task An_automatic_action_signs_as_the_reading_moderator_who_said_yes_themself()
    {
        AppDbContext db = Seed(onboarded: false, ManagementRole.Moderator);
        db.ChannelMemberships.Single().RemovesSpamInOwnName = true;
        db.SaveChanges();

        Result<ActingModerator> acting = await Resolver(db, signedInUser: null, Moderator)
            .ResolveAsync(Channel);

        acting.IsSuccess.Should().BeTrue(acting.ErrorMessage);
        acting.Value.OperatorUserId.Should().Be(Moderator);
        acting.Value.BroadcasterTwitchId.Should().Be("170805317");
    }

    // Stoney, 2026-11-28: one switch for every channel they moderate, new ones included. No per-channel yes
    // and no membership row is needed: reading the chat already proves Twitch lists them as its moderator.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_reading_moderator_with_the_account_wide_yes_signs_in_any_channel(
        bool hasMembershipRow
    )
    {
        AppDbContext db = Seed(
            onboarded: false,
            hasMembershipRow ? ManagementRole.Moderator : null
        );
        db.Users.Add(Account(Moderator, everywhere: true));
        db.SaveChanges();

        Result<ActingModerator> acting = await Resolver(db, signedInUser: null, Moderator)
            .ResolveAsync(Channel);

        acting.IsSuccess.Should().BeTrue(acting.ErrorMessage);
        acting.Value.OperatorUserId.Should().Be(Moderator);
    }

    [Fact]
    public async Task One_moderators_account_wide_yes_never_signs_in_another_moderators_name()
    {
        AppDbContext db = Seed(onboarded: false, ManagementRole.Moderator);
        Guid otherReader = Guid.Parse("0192c000-0000-7000-8000-0000000000a4");
        db.Users.AddRange(
            Account(Moderator, everywhere: true),
            Account(otherReader, everywhere: false)
        );
        db.SaveChanges();

        Result<ActingModerator> acting = await Resolver(db, signedInUser: null, otherReader)
            .ResolveAsync(Channel);

        acting.ErrorCode.Should().Be("NOT_OPTED_IN");
    }

    private static User Account(Guid id, bool everywhere) =>
        new()
        {
            Id = id,
            Username = id.ToString("N"),
            UsernameNormalized = id.ToString("N"),
            DisplayName = id.ToString("N"),
            RemovesSpamInOwnNameEverywhere = everywhere,
        };

    // A channel has one chat reader. Another moderator's reader holding it must not hide a listed moderator's yes.
    [Theory]
    [InlineData("own")]
    [InlineData("account")]
    [InlineData("streamer")]
    public async Task A_listed_moderators_yes_counts_while_another_moderators_reader_holds_the_chat(
        string yes
    )
    {
        AppDbContext db = Seed(onboarded: false, ManagementRole.Moderator);
        if (yes == "own")
            db.ChannelMemberships.Single().RemovesSpamInOwnName = true;
        if (yes == "account")
            db.Users.Add(Account(Moderator, everywhere: true));
        if (yes == "streamer")
            db.ModeratorMassBanOptIns.Add(
                new()
                {
                    OperatorUserId = Moderator,
                    BroadcasterTwitchId = "170805317",
                    BroadcasterLogin = "kenku",
                    Note = "asked in Discord",
                    RecordedAt = DateTime.UtcNow,
                }
            );
        db.SaveChanges();
        Guid holder = Guid.Parse("0192c000-0000-7000-8000-0000000000a4");

        Result<ActingModerator> acting = await Resolver(
                db,
                signedInUser: null,
                holder,
                listedModerator: Moderator
            )
            .ResolveAsync(Channel);

        acting.IsSuccess.Should().BeTrue(acting.ErrorMessage);
        acting.Value.OperatorUserId.Should().Be(Moderator);
    }

    [Fact]
    public async Task A_yes_from_someone_neither_reading_nor_listed_there_signs_nothing()
    {
        AppDbContext db = Seed(onboarded: false, ManagementRole.Moderator);
        db.ChannelMemberships.Single().RemovesSpamInOwnName = true;
        db.SaveChanges();
        Guid otherReader = Guid.Parse("0192c000-0000-7000-8000-0000000000a4");

        Result<ActingModerator> acting = await Resolver(db, signedInUser: null, otherReader)
            .ResolveAsync(Channel);

        acting.IsFailure.Should().BeTrue();
        acting.ErrorCode.Should().Be("NOT_OPTED_IN");
    }

    [Fact]
    public async Task A_yes_on_a_removed_moderator_role_signs_nothing()
    {
        AppDbContext db = Seed(onboarded: false, ManagementRole.Moderator);
        ChannelMembership membership = db.ChannelMemberships.Single();
        membership.RemovesSpamInOwnName = true;
        membership.DeletedAt = DateTime.UtcNow;
        db.SaveChanges();

        Result<ActingModerator> acting = await Resolver(db, signedInUser: null, Moderator)
            .ResolveAsync(Channel);

        acting.IsFailure.Should().BeTrue();
        acting.ErrorCode.Should().Be("NOT_OPTED_IN");
    }

    // Decision (Arc, 2026-12-20): on a channel that is not signed up the owner never signs, whatever their token
    // can do. N1: an owner who once signed in, with only base scopes, took the spam removal from the moderator.
    [Theory]
    [InlineData(TwitchLoginRole.Viewer)]
    [InlineData(TwitchLoginRole.Broadcaster)]
    [InlineData(TwitchLoginRole.Moderator)]
    public async Task An_owner_token_never_signs_spam_removal_on_a_channel_that_is_not_signed_up(
        TwitchLoginRole ownerGrant
    )
    {
        AppDbContext db = Seed(onboarded: false, ManagementRole.Moderator);
        db.ChannelMemberships.Single().RemovesSpamInOwnName = true;
        OwnerTwitchTokenSeed.Add(db, Owner, "170805317", ownerGrant);
        db.SaveChanges();

        Result<ActingModerator> acting = await Resolver(db, signedInUser: null, Moderator)
            .ResolveAsync(Channel);

        acting.IsSuccess.Should().BeTrue(acting.ErrorMessage);
        acting.Value.OperatorUserId.Should().Be(Moderator);
        acting.Value.BroadcasterTwitchId.Should().Be("170805317");
    }

    // The spam undo and the trust review overturn: the asking moderator signs, not the owner with full scopes.
    [Fact]
    public async Task The_asking_moderator_signs_on_a_not_signed_up_channel_whose_owner_has_a_moderator_token()
    {
        AppDbContext db = Seed(onboarded: false, ManagementRole.Moderator);
        OwnerTwitchTokenSeed.Add(db, Owner, "170805317", TwitchLoginRole.Moderator);
        db.SaveChanges();

        Result<ActingModerator> acting = await Resolver(db, Moderator).ResolveAsync(Channel);

        acting.IsSuccess.Should().BeTrue(acting.ErrorMessage);
        acting.Value.OperatorUserId.Should().Be(Moderator);
    }

    [Fact]
    public async Task No_moderator_on_a_not_signed_up_channel_fails_even_with_an_owner_token()
    {
        AppDbContext db = Seed(onboarded: false, ManagementRole.Moderator);
        OwnerTwitchTokenSeed.Add(db, Owner, "170805317", TwitchLoginRole.Moderator);
        db.SaveChanges();

        Result<ActingModerator> acting = await Resolver(db, signedInUser: null)
            .ResolveAsync(Channel);

        acting.IsFailure.Should().BeTrue();
        acting.ErrorCode.Should().Be("NO_ACTING_IDENTITY");
    }

    [Fact]
    public async Task The_owner_identity_is_the_owner_on_a_signed_up_channel()
    {
        AppDbContext db = Seed(onboarded: true, ManagementRole.Moderator);

        Result<ActingModerator> acting = await Resolver(db, Moderator).ResolveOwnerAsync(Channel);

        acting.IsSuccess.Should().BeTrue(acting.ErrorMessage);
        acting.Value.OperatorUserId.Should().Be(Owner);
        acting.Value.BroadcasterTwitchId.Should().Be("170805317");
    }

    [Fact]
    public async Task The_owner_identity_fails_on_a_not_signed_up_channel_even_with_a_full_owner_token()
    {
        AppDbContext db = Seed(onboarded: false, ManagementRole.Moderator);
        OwnerTwitchTokenSeed.Add(db, Owner, "170805317", TwitchLoginRole.Moderator);
        db.SaveChanges();

        Result<ActingModerator> acting = await Resolver(db, signedInUser: null)
            .ResolveOwnerAsync(Channel);

        acting.IsFailure.Should().BeTrue();
        acting.ErrorCode.Should().Be("CHANNEL_NOT_SIGNED_UP");
    }

    // A pipeline action is not spam removal: no moderator's opt-in, and no asking moderator, signs it.
    [Fact]
    public async Task The_owner_identity_never_borrows_a_moderator_on_a_channel_that_is_not_signed_up()
    {
        AppDbContext db = Seed(onboarded: false, ManagementRole.Moderator);
        db.ChannelMemberships.Single().RemovesSpamInOwnName = true;
        db.SaveChanges();

        Result<ActingModerator> acting = await Resolver(db, Moderator, Moderator)
            .ResolveOwnerAsync(Channel);

        acting.IsFailure.Should().BeTrue();
        acting.ErrorCode.Should().Be("CHANNEL_NOT_SIGNED_UP");
    }

    [Fact]
    public async Task A_signed_in_user_without_a_management_role_is_not_used()
    {
        AppDbContext db = Seed(onboarded: false, moderatorRole: null);

        Result<ActingModerator> acting = await Resolver(db, Moderator).ResolveAsync(Channel);

        acting.IsFailure.Should().BeTrue();
        acting.ErrorCode.Should().Be("NO_ACTING_IDENTITY");
    }
}
