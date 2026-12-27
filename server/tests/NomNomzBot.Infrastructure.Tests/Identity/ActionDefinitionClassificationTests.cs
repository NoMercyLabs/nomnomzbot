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
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Content.Identity;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// S-MOD-PERMS — proves the owner's classification rule for moderator permissions holds for EVERY
/// management-plane action key in the live seeder catalogue, not a hand-picked sample:
/// <list type="number">
/// <item>Category 1 (Twitch-native) — mirrors Twitch's own role rules; not asserted numerically here
/// (that is a per-action Twitch-parity fact), but every such key must be accounted for below.</item>
/// <item>Category 2 (bot-internal tooling: commands, event responses, timers, chat triggers, quotes,
/// pick-lists, music/song-request control, sound clips, custom data sources, per-viewer data,
/// engagement, media share, giveaways, dashboard/community reads) — MUST default to Moderator (10) or
/// lower so a moderator is not blocked from the bot tooling that is their day-to-day job on a channel
/// they do not own.</item>
/// <item>Automation editing (pipelines, code scripts, overlays) — these run as the streamer, so they
/// default to Editor (30) and the broadcaster may lower each to Moderator (10).</item>
/// <item>Category 3 (money, identity/credentials, privilege, destructive-irreversible, platform admin) —
/// MUST default to Broadcaster (40); a moderator must never spend the streamer's money, take over their
/// accounts, or escalate their own privileges.</item>
/// </list>
/// The key lists below are asserted, together, to be in EXACT bijection with every management-plane
/// key the seeder produces (<see cref="Every_seeded_management_key_is_classified"/>) — a brand-new
/// <c>[RequireAction]</c> key added to a controller without an entry here fails the catalogue-count guard
/// in <see cref="ActionDefinitionSeederTests"/> first, and once seeded, fails THIS test's bijection check,
/// so it cannot silently ship unclassified.
/// </summary>
public sealed class ActionDefinitionClassificationTests
{
    // ── Category 2 — bot-internal tooling. Every key here MUST default to Moderator(10) or lower. ──
    private static readonly string[] Category2Keys =
    [
        "commands:read",
        "commands:write",
        "commands:builtin:read",
        "commands:builtin:write",
        "pipelines:read",
        "pipelines:validate",
        "eventresponses:read",
        "eventresponses:write",
        "chattriggers:read",
        "chattriggers:write",
        "voicetriggers:read",
        "voicetriggers:write",
        "chatpolls:read",
        "chatpolls:write",
        "timers:read",
        "timers:write",
        "quotes:read",
        "quotes:write",
        "quotes:delete",
        "picklists:read",
        "picklists:write",
        "picklists:delete",
        "sounds:read",
        "sounds:write",
        "widget:read",
        "widget:version:read",
        "tts:config:read",
        "tts:config:write",
        "tts:voice:read",
        "tts:voice:test",
        "tts:uservoice:write",
        "tts:queue:review",
        "tts:playback:control",
        "music:config:read",
        "music:queue:moderate",
        "music:remote:control",
        "music:library:read",
        "music:library:write",
        "music:control:write",
        "customdata:read",
        "customdata:write",
        "viewerdata:read",
        "viewerdata:write",
        "engagement:read",
        "engagement:write",
        "media:read",
        "media:moderate",
        "media:write",
        "giveaways:read",
        "giveaways:write",
        "feature:read",
        "feature:write",
        "bundles:read",
        "sdk:read",
        "dashboard:read",
        "dashboard:replay",
        "notifications:dismiss",
        // Reading the trust tuning and Twitch's AutoMod levels is diagnostic — a moderator needs to see
        // why the bot scored someone the way it did, and what the platform is holding.
        "trust:policy:read",
        "moderation:automod:twitch:read",
        // Reading spam verdicts IS the review queue, and overturning a wrong one is the correction path.
        // Both are a moderator's day-to-day work — making the correction owner-only would leave mods
        // watching false positives they cannot fix.
        "spam:policy:read",
        "spam:detections:read",
        "spam:detections:manage",
        // Seeing the ad policy and what it did helps a moderator answer chat about ads.
        "ads:policy:read",
        "spam:lockdown:read",
        "community:read",
        "community:trust:write",
        "integration:read",
        "analytics:read",
        "analytics:viewer:read",
        "economy:config:read",
        "economy:earning-rules:read",
        "economy:accounts:read",
        "economy:catalog:purchases:read",
        "economy:account:freeze",
        "economy:account:adjust",
        "economy:ledger:read",
        "economy:leaderboards:config:read",
        "games:session:read",
        "games:session:start",
        "games:session:cancel",
        "reward:read",
        "reward:redemption:read",
        "reward:redemption:fulfill",
        "reward:redemption:refund",
        "webhooks:inbound:read",
        "webhooks:outbound:read",
        "egress:allowlist:read",
        "eventsub:read",
        "eventstore:projection:read",
        "twitch:diagnostics:read",
        "obs:scene:read",
        "vts:config:read",
        "vts:control",
        "discord:connection:read",
        "discord:dispatch:read",
        "chat:read",
        "chat:send",
        // S-IA-MOD-FLOORS: moderators manage stream and channel behaviors.
        "bundles:export",
        "bundles:import",
        "moderation:chatcolor:write",
        "music:config:write",
        "stream:preset:write",
        "stream:schedule:write",
        "channel:title:write",
        "channel:game:write",
        "channel:tags:write",
        "channel:language:write",
        "channel:extensions:write",
        "live-ops:predictions:write",
        "live-ops:schedule:write",
        "economy:config:write",
        "economy:earning-rules:write",
        "economy:earning-rules:delete",
        "economy:games:write",
        "economy:catalog:create",
        "economy:catalog:update",
        "economy:catalog:delete",
        "economy:leaderboards:config:write",
        "economy:leaderboards:config:delete",
        "economy:jars:update",
        "economy:jars:delete",
    ];

    // ── Automation editing — runs as the streamer. Editor by default, can be lowered to Moderator. ──
    private static readonly string[] AutomationEditingKeys =
    [
        "pipelines:write",
        "code:script:author",
        "widget:write",
        "widget:compile",
        "widget:rollback",
        "widget:install",
    ];

    // ── Category 3 — restricted regardless of convenience. Every key here MUST default to Broadcaster(40). ──
    private static readonly string[] Category3Keys =
    [
        // Money / billing
        "billing:read",
        "billing:manage",
        // Changing the ad policy decides when ads run, which is the streamer's money.
        "ads:policy:manage",
        // Identity / credentials
        "discord:connection:write",
        "channelbot:connect",
        "channelbot:read",
        "channelbot:disconnect",
        "music:token:read",
        "music:token:rotate",
        "obs:config:read",
        "obs:config:write",
        "vts:config:write",
        "supporters:config:write",
        // Privilege
        "roles:manage",
        "permit:issue",
        "automation:tokens:write",
        "moderation:moderator:write",
        "moderation:vip",
        "moderation:massban:optout",
        "moderation:networkblock:optin",
        // Destructive-irreversible / journal integrity
        "eventstore:journal:read",
        "eventstore:projection:rebuild",
        "eventstore:replay:write",
        "eventstore:replay:republish",
        "eventstore:export",
        "eventstore:import",
        "eventstore:import:legacy",
        "giveaways:codes:read",
        "giveaways:codes:write",
        // Owner-only onboarding / platform-admin-adjacent
        "setup:write",
        "obs:control:broadcast",
        "integration:revoke-all",
    ];

    // ── Category 1 (Twitch-native) + other pre-existing, deliberately-researched rows this slice does not
    //    touch (escalated internal moderation tiers, ambiguous economy/integration config, Twitch channel
    //    settings). Listed here ONLY so the bijection check proves completeness; no numeric rule is
    //    asserted beyond "the key exists and is accounted for" — see the class doc.
    private static readonly string[] OtherKeys =
    [
        "bundles:publish",
        // roles-permissions §0.3: OBS writes sit at the Editor floor; the Bot manager bundle key is Broadcaster-issued.
        "obs:control",
        "bot:manager:author",
        "roles:read",
        "discord:config:read",
        "discord:config:write",
        "discord:role:read",
        "discord:role:write",
        "discord:optin:write",
        "moderation:read",
        "moderation:queue:read",
        "moderation:queue:resolve",
        // Retuning the trust weights changes who the bot auto-actions channel-wide, and the Twitch
        // AutoMod levels decide what the platform holds for everyone — owner-shaped decisions, not a
        // moderator's day-to-day tooling, so both sit at the Broadcaster floor.
        "trust:policy:manage",
        "dashboard:recap:build",
        "moderation:automod:twitch:manage",
        // Same reasoning as the trust weights, and the same floor: these decide who the bot auto-actions
        // channel-wide, and they are where enforcement gets switched on at all.
        "spam:policy:manage",
        "spam:lockdown:manage",
        "moderation:action:read",
        "moderation:timeout",
        "moderation:ban",
        "moderation:massban",
        "moderation:unban",
        "moderation:delete_message",
        "moderation:warn",
        "moderation:note:write",
        "moderation:history:read",
        "moderation:history:write",
        "moderation:automod:read",
        "moderation:automod:write",
        "moderation:filter:read",
        "moderation:filter:write",
        "moderation:nuke",
        "moderation:nuke:read",
        "moderation:sharedban:read",
        "moderation:sharedban:write",
        "moderation:escalation:read",
        "moderation:escalation:write",
        "moderation:report:read",
        "moderation:report:triage",
        "moderation:evidence:build",
        "moderation:usercontext:read",
        "moderation:chat:settings:read",
        "moderation:chat:settings:write",
        "moderation:shieldmode:read",
        "moderation:shieldmode:write",
        "chat:announce",
        "moderation:shoutout",
        "moderation:unbanrequest:read",
        "moderation:unbanrequest:resolve",
        "guest-star:read",
        "guest-star:write",
        "moderation:blocklist:write",
        "moderation:suspicioususer:read",
        "moderation:suspicioususer:write",
        "eventsub:subscribe",
        "eventsub:unsubscribe",
        "stream:read",
        "channel:ccl:write",
        "channel:brandedcontent:write",
        "chat:whisper:send",
        "live-ops:polls:read",
        "live-ops:polls:write",
        "live-ops:predictions:read",
        "live-ops:raids:read",
        "live-ops:raids:write",
        "live-ops:ads:read",
        "live-ops:ads:write",
        "live-ops:schedule:read",
        "live-ops:marker:create",
        "live-ops:clips:read",
        "live-ops:clips:write",
        "automation:tokens:read",
        "webhooks:inbound:write",
        "webhooks:outbound:write",
        "egress:allowlist:write",
        "integration:write",
        "economy:catalog:refund",
        "federation:optin:read",
        "federation:optin:write",
        "federation:optin:delete",
        "reward:manage",
        "reward:sync",
        "supporters:read",
    ];

    private static async Task<AuthDbContext> SeededAsync()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await new ActionDefinitionSeeder(db).SeedAsync();
        await db.SaveChangesAsync();
        return db;
    }

    [Fact]
    public async Task Every_seeded_management_key_is_classified()
    {
        AuthDbContext db = await SeededAsync();
        List<string> managementKeys = await db
            .ActionDefinitions.Where(a => a.Plane == AuthPlane.Management)
            .Select(a => a.ActionKey)
            .ToListAsync();

        HashSet<string> classified = new(StringComparer.Ordinal);
        classified.UnionWith(Category2Keys);
        classified.UnionWith(Category3Keys);
        classified.UnionWith(AutomationEditingKeys);
        classified.UnionWith(OtherKeys);

        // A management key with no entry in ANY of the three lists — e.g. a newly added [RequireAction]
        // key nobody classified — fails here. This is the guard the owner asked for: sweep the whole
        // surface, not a hand-written sample.
        managementKeys
            .Should()
            .BeEquivalentTo(
                classified,
                "every management-plane action key must be classified into category 1/2/3 (S-MOD-PERMS)"
            );
    }

    [Theory]
    [MemberData(nameof(Category2KeyData))]
    public async Task Category2_key_defaults_to_moderator_or_lower(string key)
    {
        AuthDbContext db = await SeededAsync();
        ActionDefinition row = await db.ActionDefinitions.SingleAsync(a => a.ActionKey == key);
        row.DefaultLevel.Should()
            .BeLessThanOrEqualTo(
                10,
                $"'{key}' is bot-internal tooling — a moderator must not be blocked from it by default"
            );
    }

    [Theory]
    [MemberData(nameof(Category3KeyData))]
    public async Task Category3_key_defaults_to_broadcaster_only(string key)
    {
        AuthDbContext db = await SeededAsync();
        ActionDefinition row = await db.ActionDefinitions.SingleAsync(a => a.ActionKey == key);
        row.DefaultLevel.Should()
            .Be(
                40,
                $"'{key}' touches money, credentials, privilege, or irreversible/admin state — "
                    + "never available to a moderator by default"
            );
    }

    [Theory]
    [MemberData(nameof(AutomationEditingKeyData))]
    public async Task Automation_editing_defaults_to_editor_and_may_be_lowered_to_moderator(
        string key
    )
    {
        AuthDbContext db = await SeededAsync();
        ActionDefinition row = await db.ActionDefinitions.SingleAsync(a => a.ActionKey == key);

        row.DefaultLevel.Should().Be(30);
        row.FloorLevel.Should().Be(10);
    }

    public static IEnumerable<object[]> AutomationEditingKeyData() =>
        AutomationEditingKeys.Select(k => new object[] { k });

    public static IEnumerable<object[]> Category2KeyData() =>
        Category2Keys.Select(k => new object[] { k });

    public static IEnumerable<object[]> Category3KeyData() =>
        Category3Keys.Select(k => new object[] { k });
}
