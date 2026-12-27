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
using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Content.Identity;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves the ActionDefinitions seed (roles-permissions §7.1) is complete, correct on the rows that deviate
/// from the "default = floor, Low, grantable" convention, and idempotent — re-running adds no duplicate (so
/// the startup seed and any re-run leave exactly one row per action key, and Gate 2 has its catalogue).
/// </summary>
public sealed class ActionDefinitionSeederTests
{
    private static async Task<int> SeedAsync(AuthDbContext db)
    {
        await new ActionDefinitionSeeder(db).SeedAsync();
        return await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Seeds_the_catalogue_with_unique_keys_across_both_planes()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);

        List<ActionDefinition> all = await db.ActionDefinitions.ToListAsync();

        // A substantial catalogue spanning both planes, every key unique.
        all.Should().HaveCountGreaterThan(150);
        all.Select(a => a.ActionKey).Should().OnlyHaveUniqueItems();
        all.Should().Contain(a => a.Plane == AuthPlane.Management);
        all.Should().Contain(a => a.Plane == AuthPlane.Community);
    }

    [Fact]
    public async Task An_install_from_before_the_descriptions_gets_them_on_the_next_start()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);
        ActionDefinition stored = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == "moderation:ban"
        );
        string? written = stored.Description;
        stored.Description = null;
        await db.SaveChangesAsync();

        await SeedAsync(db);

        written.Should().NotBeNullOrWhiteSpace();
        stored.Description.Should().Be(written);
    }

    [Fact]
    public async Task Upgrade_copies_a_customized_request_level_to_spotify_and_leaves_youtube_at_its_default()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);

        // Simulate an install from before the split: only the single request key exists, and one
        // channel raised it to Moderator (10) while another left it alone.
        db.ActionDefinitions.RemoveRange(
            db.ActionDefinitions.Where(a =>
                a.ActionKey == "music:request:spotify" || a.ActionKey == "music:request:youtube"
            )
        );
        Guid submitId = (
            await db.ActionDefinitions.SingleAsync(a => a.ActionKey == "music:request:submit")
        ).Id;
        Guid customizedChannel = Guid.NewGuid();
        db.ChannelActionOverrides.Add(
            new()
            {
                BroadcasterId = customizedChannel,
                ActionDefinitionId = submitId,
                OverrideLevel = 10,
            }
        );
        await db.SaveChangesAsync();

        await SeedAsync(db);

        Guid spotifyId = (
            await db.ActionDefinitions.SingleAsync(a => a.ActionKey == "music:request:spotify")
        ).Id;
        Guid youTubeId = (
            await db.ActionDefinitions.SingleAsync(a => a.ActionKey == "music:request:youtube")
        ).Id;
        List<ChannelActionOverride> spotifyOverrides = await db
            .ChannelActionOverrides.Where(o => o.ActionDefinitionId == spotifyId)
            .ToListAsync();
        spotifyOverrides.Should().ContainSingle();
        spotifyOverrides[0].BroadcasterId.Should().Be(customizedChannel);
        spotifyOverrides[0].OverrideLevel.Should().Be(10);
        (await db.ChannelActionOverrides.AnyAsync(o => o.ActionDefinitionId == youTubeId))
            .Should()
            .BeFalse("YouTube starts at the safe default");

        // A third run adds nothing: the copy happens once, when the Spotify row is created.
        await SeedAsync(db);
        (await db.ChannelActionOverrides.CountAsync(o => o.ActionDefinitionId == spotifyId))
            .Should()
            .Be(1);
    }

    [Theory]
    [InlineData("giveaways:codes")]
    [InlineData("live-ops:clips")]
    [InlineData("moderation:suspicioususer")]
    public async Task Upgrade_lets_everyone_who_read_through_the_write_key_keep_reading(string area)
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);

        // An install from before the split: the write key guarded the reads, with its own levels and permits.
        db.ActionDefinitions.Remove(
            await db.ActionDefinitions.SingleAsync(a => a.ActionKey == $"{area}:read")
        );
        ActionDefinition write = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == $"{area}:write"
        );
        write.PlatformDefaultLevel = 40;
        Guid channel = Guid.NewGuid();
        Guid permitted = Guid.NewGuid();
        DateTime end = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        db.ChannelActionOverrides.Add(
            new()
            {
                BroadcasterId = channel,
                ActionDefinitionId = write.Id,
                OverrideLevel = 30,
            }
        );
        db.PermitGrants.AddRange(
            new PermitGrant
            {
                BroadcasterId = channel,
                UserId = permitted,
                GrantType = PermitGrantType.Capability,
                ActionDefinitionId = write.Id,
                ExpiresAt = end,
            },
            new PermitGrant
            {
                BroadcasterId = channel,
                UserId = Guid.NewGuid(),
                GrantType = PermitGrantType.Capability,
                ActionDefinitionId = write.Id,
                RevokedAt = end,
            }
        );
        await db.SaveChangesAsync();

        // The second start proves the copy happens once.
        await SeedAsync(db);
        await SeedAsync(db);

        ActionDefinition read = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == $"{area}:read"
        );
        read.DefaultLevel.Should().Be(write.DefaultLevel);
        read.FloorLevel.Should().Be(write.FloorLevel);
        read.PlatformDefaultLevel.Should().Be(40);

        ChannelActionOverride level = await db.ChannelActionOverrides.SingleAsync(o =>
            o.ActionDefinitionId == read.Id
        );
        level.BroadcasterId.Should().Be(channel);
        level.OverrideLevel.Should().Be(30);

        PermitGrant permit = await db.PermitGrants.SingleAsync(p =>
            p.ActionDefinitionId == read.Id
        );
        permit.BroadcasterId.Should().Be(channel);
        permit.UserId.Should().Be(permitted);
        permit.GrantType.Should().Be(PermitGrantType.Capability);
        permit.ExpiresAt.Should().Be(end);
    }

    [Theory]
    [InlineData(ChatDecorationCapabilities.RenderHtml)]
    [InlineData(ChatDecorationCapabilities.PreviewLinks)]
    [InlineData(ViewerTemplateCapabilities.RewardInput)]
    public async Task Seeds_chat_decoration_standing_as_a_permittable_subscriber_rung_lowerable_to_everyone(
        string key
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);

        ActionDefinition row = await db.ActionDefinitions.SingleAsync(a => a.ActionKey == key);
        row.Plane.Should().Be(AuthPlane.Community);
        row.DefaultLevel.Should().Be(2);
        row.FloorLevel.Should().Be(0);
        row.FloorTier.Should().Be(DangerTier.Low);
        row.IsGrantableViaPermit.Should().BeTrue();
    }

    [Fact]
    public async Task Seeds_external_chat_html_links_as_a_permittable_moderator_rung()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);

        ActionDefinition row = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == ChatDecorationCapabilities.LinkExternally
        );
        row.ActionKey.Should().Be("chat:html:external-links");
        row.Plane.Should().Be(AuthPlane.Community);
        row.DefaultLevel.Should().Be(10);
        row.FloorLevel.Should().Be(0);
        row.IsGrantableViaPermit.Should().BeTrue();
    }

    [Fact]
    public async Task Reseeding_is_idempotent_and_adds_no_duplicates()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);
        int afterFirst = await db.ActionDefinitions.CountAsync();

        int addedOnReseed = await SeedAsync(db);

        addedOnReseed.Should().Be(0);
        (await db.ActionDefinitions.CountAsync()).Should().Be(afterFirst);
    }

    [Fact]
    public async Task Reseeding_existing_install_adds_missing_moderation_history_actions()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);
        List<ActionDefinition> history = await db
            .ActionDefinitions.Where(action =>
                action.ActionKey == "moderation:history:read"
                || action.ActionKey == "moderation:history:write"
            )
            .ToListAsync();
        db.ActionDefinitions.RemoveRange(history);
        await db.SaveChangesAsync();

        int added = await SeedAsync(db);

        added.Should().Be(2);
        List<ActionDefinition> restored = await db
            .ActionDefinitions.Where(action =>
                action.ActionKey == "moderation:history:read"
                || action.ActionKey == "moderation:history:write"
            )
            .ToListAsync();
        restored
            .Select(action => action.ActionKey)
            .Should()
            .BeEquivalentTo(new[] { "moderation:history:read", "moderation:history:write" });
        restored
            .Should()
            .OnlyContain(action =>
                action.Plane == AuthPlane.Management
                && action.DefaultLevel == 10
                && action.FloorLevel == 10
            );
    }

    [Fact]
    public async Task Seeds_a_plain_management_row_at_default_equals_floor()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);

        ActionDefinition row = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == "economy:config:write"
        );
        row.Plane.Should().Be(AuthPlane.Management);
        row.DefaultLevel.Should().Be(10);
        row.FloorLevel.Should().Be(10);
        row.FloorTier.Should().Be(DangerTier.Low);
        row.IsGrantableViaPermit.Should().BeTrue();
    }

    [Fact]
    public async Task Seeds_critical_rows_as_non_grantable()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);

        ActionDefinition row = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == "roles:manage"
        );
        row.DefaultLevel.Should().Be(40);
        row.FloorLevel.Should().Be(40);
        row.FloorTier.Should().Be(DangerTier.Critical);
        row.IsGrantableViaPermit.Should().BeFalse();
    }

    [Fact]
    public async Task Mass_ban_has_its_own_critical_row_a_channel_moderator_clears()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);

        ActionDefinition massBan = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == "moderation:massban"
        );
        ActionDefinition singleBan = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == "moderation:ban"
        );

        massBan.FloorTier.Should().Be(DangerTier.Critical);
        massBan.IsGrantableViaPermit.Should().BeFalse();
        massBan.DefaultLevel.Should().Be(10, "a moderator of the channel may start a batch there");
        massBan.FloorLevel.Should().Be(10, "a person below Moderator is refused");
        singleBan.FloorTier.Should().Be(DangerTier.Low, "the single ban row stays as it was");
    }

    [Fact]
    public async Task Seeds_the_permit_issue_row_with_default_above_its_floor()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);

        ActionDefinition row = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == "permit:issue"
        );
        // The one row where default (Broadcaster 40) is above the floor (Editor 30).
        row.DefaultLevel.Should().Be(40);
        row.FloorLevel.Should().Be(30);
    }

    [Fact]
    public async Task Seeds_community_rows_at_everyone_zero()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);

        ActionDefinition row = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == "economy:catalog:purchase"
        );
        row.Plane.Should().Be(AuthPlane.Community);
        row.DefaultLevel.Should().Be(0);
        row.FloorLevel.Should().Be(0);
        row.IsGrantableViaPermit.Should().BeTrue();
    }

    [Fact]
    public async Task Seeds_economy_account_read_at_the_moderator_floor_not_everyone()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);

        ActionDefinition row = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == "economy:account:read"
        );
        // Reading ANOTHER member's wallet floors at Moderator (10), not Everyone (0) — Everyone leaked every
        // viewer's balance. Still community-plane: the participant's OWN read is the self-bound /accounts/me.
        row.Plane.Should().Be(AuthPlane.Community);
        row.FloorLevel.Should().Be(10);
        row.DefaultLevel.Should().Be(10);
    }

    [Fact]
    public async Task Reseeding_resyncs_a_drifted_floor_back_to_the_catalogue()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);
        // Simulate a stale install that seeded the key at Everyone (0) under an older catalogue.
        ActionDefinition stale = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == "economy:account:read"
        );
        stale.FloorLevel = 0;
        stale.DefaultLevel = 0;
        await db.SaveChangesAsync();

        await SeedAsync(db); // re-seed must re-sync the row to the catalogue, not skip it

        ActionDefinition corrected = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == "economy:account:read"
        );
        corrected
            .FloorLevel.Should()
            .Be(10, "the catalogue is authoritative and corrects a drifted floor on re-seed");
        corrected.DefaultLevel.Should().Be(10);
    }

    [Theory]
    [InlineData("commands:read")]
    [InlineData("pipelines:read")]
    [InlineData("pipelines:validate")]
    [InlineData("eventresponses:read")]
    [InlineData("timers:read")]
    [InlineData("sounds:read")]
    [InlineData("reward:read")]
    [InlineData("music:config:read")]
    [InlineData("tts:config:read")]
    [InlineData("tts:voice:read")]
    [InlineData("stream:read")]
    [InlineData("widget:read")]
    [InlineData("chat:read")]
    [InlineData("dashboard:read")]
    [InlineData("sdk:read")]
    public async Task Seeds_a_broadcaster_lowerable_action_at_default_moderator_and_floor_vip(
        string key
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);

        ActionDefinition row = await db.ActionDefinitions.SingleAsync(a => a.ActionKey == key);
        // Corrected model: the action DEFAULTS to the Twitch base (Moderator 10) — a VIP gets nothing extra out
        // of the box — but its floor is Vip(4), the lowest the broadcaster MAY lower it to. Default ≠ floor.
        row.Plane.Should().Be(AuthPlane.Management);
        row.DefaultLevel.Should().Be(10, "the default stays at the Moderator base — not lowered");
        row.FloorLevel.Should().Be(4, "the broadcaster may lower it as far as the Vip(4) floor");
        row.FloorTier.Should().Be(DangerTier.Low);
    }

    [Theory]
    [InlineData("quotes:read")]
    [InlineData("quotes:write")]
    public async Task Seeds_quote_read_and_add_at_default_vip_and_floor_vip(string key)
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);

        ActionDefinition row = await db.ActionDefinitions.SingleAsync(a => a.ActionKey == key);
        // "adding a quote credited to the user when i reply with !quote, this is vip and up": a VIP can read and
        // add out of the box. A plain viewer stays below the Vip(4) floor.
        row.Plane.Should().Be(AuthPlane.Management);
        row.DefaultLevel.Should().Be(4, "adding and reading quotes is VIP and up by default");
        row.FloorLevel.Should().Be(4, "the broadcaster cannot open it to a plain viewer");
        row.FloorTier.Should().Be(DangerTier.Low);
    }

    [Fact]
    public async Task Reseed_moves_an_existing_quote_write_row_from_moderator_to_vip()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);
        ActionDefinition row = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == "quotes:write"
        );
        row.DefaultLevel = 10; // the old shipped default
        await db.SaveChangesAsync();

        await SeedAsync(db);

        ActionDefinition resynced = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == "quotes:write"
        );
        resynced
            .DefaultLevel.Should()
            .Be(4, "a re-seed carries the new shipped default to existing installs");
    }

    [Fact]
    public async Task Seeds_quotes_delete_at_default_moderator_and_floor_moderator()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);

        ActionDefinition row = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == "quotes:delete"
        );
        // Deleting a quote is low-but-real data loss: the broadcaster may open add/edit (quotes:write) to a VIP,
        // but delete stays Moderator with a Moderator FLOOR — it can never be lowered to VIP.
        row.Plane.Should().Be(AuthPlane.Management);
        row.DefaultLevel.Should().Be(10);
        row.FloorLevel.Should().Be(10, "delete stays Moderator — never lowerable to VIP");
    }

    [Fact]
    public async Task A_key_that_left_the_catalogue_goes_after_its_readers_moved_over()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);

        // An install from before: the write key still exists and guards the reads, with a level and a permit.
        db.ActionDefinitions.Remove(
            await db.ActionDefinitions.SingleAsync(a => a.ActionKey == "music:library:read")
        );
        ActionDefinition write = new()
        {
            ActionKey = "music:library:write",
            Plane = AuthPlane.Management,
            DefaultLevel = 10,
            FloorLevel = 10,
            FloorTier = DangerTier.Low,
            IsGrantableViaPermit = true,
        };
        db.ActionDefinitions.Add(write);
        Guid channel = Guid.NewGuid();
        Guid permitted = Guid.NewGuid();
        db.ChannelActionOverrides.Add(
            new()
            {
                BroadcasterId = channel,
                ActionDefinitionId = write.Id,
                OverrideLevel = 30,
            }
        );
        db.PermitGrants.Add(
            new()
            {
                BroadcasterId = channel,
                UserId = permitted,
                GrantType = PermitGrantType.Capability,
                ActionDefinitionId = write.Id,
            }
        );
        await db.SaveChangesAsync();

        await SeedAsync(db);
        await SeedAsync(db);

        (await db.ActionDefinitions.AnyAsync(a => a.ActionKey == "music:library:write"))
            .Should()
            .BeFalse();
        ActionDefinition read = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == "music:library:read"
        );
        ChannelActionOverride level = await db.ChannelActionOverrides.SingleAsync();
        level.ActionDefinitionId.Should().Be(read.Id);
        level.BroadcasterId.Should().Be(channel);
        level.OverrideLevel.Should().Be(30);
        PermitGrant permit = await db.PermitGrants.SingleAsync();
        permit.ActionDefinitionId.Should().Be(read.Id);
        permit.UserId.Should().Be(permitted);
    }

    [Fact]
    public async Task A_permit_that_no_gate_reads_is_removed()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await SeedAsync(db);
        ActionDefinition youTube = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == "music:request:youtube"
        );
        ActionDefinition ban = await db.ActionDefinitions.SingleAsync(a =>
            a.ActionKey == "moderation:ban"
        );
        db.PermitGrants.AddRange(
            new PermitGrant
            {
                BroadcasterId = Guid.NewGuid(),
                UserId = Guid.NewGuid(),
                GrantType = PermitGrantType.Capability,
                ActionDefinitionId = youTube.Id,
            },
            new PermitGrant
            {
                BroadcasterId = Guid.NewGuid(),
                UserId = Guid.NewGuid(),
                GrantType = PermitGrantType.Capability,
                ActionDefinitionId = ban.Id,
            }
        );
        await db.SaveChangesAsync();

        await SeedAsync(db);

        PermitGrant kept = await db.PermitGrants.SingleAsync();
        kept.ActionDefinitionId.Should().Be(ban.Id);
        List<ActionDefinition> requests = await db
            .ActionDefinitions.Where(a =>
                a.ActionKey == "music:request:spotify" || a.ActionKey == "music:request:youtube"
            )
            .ToListAsync();
        requests.Should().HaveCount(2).And.OnlyContain(a => !a.IsGrantableViaPermit);
    }
}
