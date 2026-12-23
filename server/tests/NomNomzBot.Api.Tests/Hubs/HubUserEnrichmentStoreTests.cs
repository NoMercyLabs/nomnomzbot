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
using NomNomzBot.Api.Hubs;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Proves the uncached DB read behind <see cref="IHubUserEnricher"/> (GAP E3-2): the pronoun display string
/// reuses the exact <c>{{user.pronouns}}</c> formatting (<c>UserPronounDisplay</c>), the community standing is
/// read only when a row exists for this exact (broadcaster, viewer) pair, and a viewer with no internal
/// <c>User</c> row at all resolves to <c>null</c> rather than a partially-populated result.
/// </summary>
public sealed class HubUserEnrichmentStoreTests
{
    [Fact]
    public async Task Known_viewer_with_alt_pronoun_and_standing_returns_every_field()
    {
        HubUserEnrichmentTestDbContext db = HubUserEnrichmentTestDbContext.New();
        Guid broadcasterId = Guid.CreateVersion7();
        Guid userId = Guid.CreateVersion7();

        Pronoun theyThem = new()
        {
            Key = "theythem",
            Name = "they/them",
            Subject = "they",
            Object = "them",
            Possessive = "their",
            GenderedTerm = "person",
        };
        Pronoun sheHer = new()
        {
            Key = "sheher",
            Name = "she/her",
            Subject = "she",
            Object = "her",
            Possessive = "her",
            GenderedTerm = "gal",
            Singular = true,
        };
        db.Pronouns.AddRange(theyThem, sheHer);
        await db.SaveChangesAsync();

        db.Users.Add(
            new()
            {
                Id = userId,
                TwitchUserId = "u1",
                Username = "stoney_eagle",
                UsernameNormalized = "stoney_eagle",
                DisplayName = "Stoney",
                ProfileImageUrl = "https://cdn/avatar.png",
                PronounId = theyThem.Id,
                AltPronounId = sheHer.Id,
            }
        );
        db.ChannelCommunityStandings.Add(
            new()
            {
                BroadcasterId = broadcasterId,
                UserId = userId,
                Standing = CommunityStanding.Vip,
                LevelValue = CommunityStanding.Vip.ToLevel(),
                Source = StandingSource.EventSubBadge,
            }
        );
        await db.SaveChangesAsync();

        HubUserEnrichmentStore store = new(db);
        HubUserEnrichment? result = await store.LoadAsync(broadcasterId, "twitch", "u1");

        result.Should().NotBeNull();
        result.DisplayName.Should().Be("Stoney");
        result.AvatarUrl.Should().Be("https://cdn/avatar.png");
        result
            .Pronouns.Should()
            .Be("they/she", "an alt pronoun renders as a subject/subject badge");
        result.CommunityStanding.Should().Be("Vip");
    }

    [Fact]
    public async Task Viewer_with_no_recorded_standing_in_this_channel_returns_null_standing_not_everyone()
    {
        HubUserEnrichmentTestDbContext db = HubUserEnrichmentTestDbContext.New();
        Guid userId = Guid.CreateVersion7();
        db.Users.Add(
            new()
            {
                Id = userId,
                TwitchUserId = "u2",
                Username = "viewer2",
                UsernameNormalized = "viewer2",
                DisplayName = "Viewer2",
            }
        );
        await db.SaveChangesAsync();

        HubUserEnrichmentStore store = new(db);
        HubUserEnrichment? result = await store.LoadAsync(Guid.CreateVersion7(), "twitch", "u2");

        result.Should().NotBeNull();
        result
            .CommunityStanding.Should()
            .BeNull("no ChannelCommunityStanding row exists for this pair");
        result.Pronouns.Should().BeNull("the viewer has no primary pronoun resolved yet");
    }

    [Fact]
    public async Task A_batch_gives_each_viewer_their_own_fields_and_leaves_out_the_unknown()
    {
        HubUserEnrichmentTestDbContext db = HubUserEnrichmentTestDbContext.New();
        Guid broadcasterId = Guid.CreateVersion7();
        Guid vipId = Guid.CreateVersion7();
        db.Users.AddRange(
            new()
            {
                Id = vipId,
                TwitchUserId = "u1",
                Username = "viewer1",
                UsernameNormalized = "viewer1",
                DisplayName = "Viewer1",
            },
            new()
            {
                Id = Guid.CreateVersion7(),
                TwitchUserId = "u2",
                Username = "viewer2",
                UsernameNormalized = "viewer2",
                DisplayName = "Viewer2",
            }
        );
        db.ChannelCommunityStandings.Add(
            new()
            {
                BroadcasterId = broadcasterId,
                UserId = vipId,
                Standing = CommunityStanding.Vip,
                LevelValue = CommunityStanding.Vip.ToLevel(),
                Source = StandingSource.EventSubBadge,
            }
        );
        await db.SaveChangesAsync();

        HubUserEnrichmentStore store = new(db);
        IReadOnlyDictionary<string, HubUserEnrichment> result = await store.LoadManyAsync(
            broadcasterId,
            "twitch",
            ["u1", "u2", "never-seen"]
        );

        result.Keys.Should().BeEquivalentTo(["u1", "u2"]);
        result["u1"].DisplayName.Should().Be("Viewer1");
        result["u1"].CommunityStanding.Should().Be("Vip");
        result["u2"].DisplayName.Should().Be("Viewer2");
        result["u2"].CommunityStanding.Should().BeNull();
    }

    [Fact]
    public async Task A_kick_chatter_does_not_get_the_twitch_persons_name_for_the_same_number()
    {
        HubUserEnrichmentTestDbContext db = HubUserEnrichmentTestDbContext.New();
        Guid kickPerson = Guid.CreateVersion7();
        db.Users.AddRange(
            new()
            {
                Id = Guid.CreateVersion7(),
                TwitchUserId = "4242",
                Username = "twitch_person",
                UsernameNormalized = "twitch_person",
                DisplayName = "Twitch Person",
            },
            new()
            {
                Id = kickPerson,
                Username = "kick_person",
                UsernameNormalized = "kick_person",
                DisplayName = "Kick Person",
            }
        );
        await db.SaveChangesAsync();
        HubUserEnrichmentStore store = new(db);

        HubUserEnrichment? unknownOnKick = await store.LoadAsync(kickPerson, "kick", "4242");
        db.UserIdentities.Add(
            new()
            {
                UserId = kickPerson,
                Provider = "kick",
                ProviderUserId = "4242",
                ProviderUsername = "kick_person",
            }
        );
        await db.SaveChangesAsync();

        unknownOnKick.Should().BeNull();
        (await store.LoadAsync(kickPerson, "kick", "4242"))!.DisplayName.Should().Be("Kick Person");
        (await store.LoadAsync(kickPerson, "twitch", "4242"))!
            .DisplayName.Should()
            .Be("Twitch Person");
    }

    [Fact]
    public async Task Unknown_twitch_user_id_returns_null()
    {
        HubUserEnrichmentTestDbContext db = HubUserEnrichmentTestDbContext.New();
        HubUserEnrichmentStore store = new(db);

        HubUserEnrichment? result = await store.LoadAsync(
            Guid.CreateVersion7(),
            "twitch",
            "never-seen"
        );

        result.Should().BeNull();
    }
}
