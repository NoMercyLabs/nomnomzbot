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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Content;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Content.Identity;

/// <summary>
/// Seeds the global <c>ActionDefinitions</c> catalogue (roles-permissions §7.1, schema B.3) — the gateable
/// action keys with their default/floor levels, danger tier, and permit-grantability. Without these Gate 2
/// fails closed (403) on every gated route. GLOBAL reference data, no FK dependencies (Order 5). Idempotent:
/// upserts by the natural key <see cref="ActionDefinition.ActionKey"/>, so a re-run adds nothing.
/// <para>
/// Convention: a management-plane row's <c>DefaultLevel</c> is its Twitch base role and equals
/// <c>FloorLevel</c> (<c>Tier = Low</c>, <c>Grant = true</c>) UNLESS the two-level <c>M</c> overload sets a
/// lower floor. For non-destructive reads and reversible, non-destructive writes the default stays at the
/// base role (a lower-standing viewer gets nothing extra out of the box) but the floor drops to
/// <c>Vip(4)</c>, so the broadcaster MAY choose to lower the requirement to a trusted VIP — the override is
/// clamped to <c>[FloorLevel, Broadcaster]</c>. Destructive, irreversible, Twitch-mutating, currency, or
/// role/IAM actions keep <c>Floor = Default</c> at Moderator+. Community-plane rows are
/// <c>Default = Floor = Everyone(0)</c>, <c>Low</c>, grantable. The one row with a HIGHER default than floor
/// (<c>permit:issue</c>) is added explicitly. These rows are the source for the per-spec §5 controller gates.
/// </para>
/// </summary>
public sealed class ActionDefinitionSeeder : ISeeder
{
    private const int Everyone = 0;

    // Unified-ladder rungs below Moderator (AuthorizationLadder: Subscriber=2, Vip=4, Artist=6). Vip(4) is
    // used as the FLOOR for non-destructive reads and reversible writes: the action still DEFAULTS to its
    // Twitch base role, but the broadcaster MAY lower the requirement as far as Vip so a trusted VIP can be
    // let in — abusing these actions cannot cause irreversible harm. Kept in sync with
    // PermissionLevel.Vip.ToLevelValue().
    private const int Subscriber = 2;
    private const int Vip = 4;
    private const int Mod = 10;
    private const int LeadModerator = 20;
    private const int Editor = 30;
    private const int Broadcaster = 40;

    private readonly IApplicationDbContext _db;

    public ActionDefinitionSeeder(IApplicationDbContext db) => _db = db;

    public int Order => 5;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        Dictionary<string, ActionDefinition> existing =
            await _db.ActionDefinitions.ToDictionaryAsync(
                a => a.ActionKey,
                StringComparer.Ordinal,
                ct
            );

        foreach (ActionSeed seed in Catalogue)
        {
            if (existing.TryGetValue(seed.Key, out ActionDefinition? row))
            {
                // The catalogue is authoritative: re-sync plane/floor/tier so a CORRECTED default (e.g. a key that
                // should be Moderator-floored rather than Everyone) takes effect on existing installs, not only on
                // a fresh DB. Channel-specific customisations live in ChannelActionOverrides and are untouched,
                // and so is the platform admin's runtime default (PlatformDefaultLevel): the seeder owns only the
                // SHIPPED default, so an admin edit survives every redeploy.
                row.Plane = seed.Plane;
                row.DefaultLevel = seed.DefaultLevel;
                row.FloorLevel = seed.FloorLevel;
                row.FloorTier = seed.Tier;
                row.IsGrantableViaPermit = seed.Grant;
                row.Description = seed.Description ?? row.Description;
            }
            else
            {
                ActionDefinition added = new()
                {
                    ActionKey = seed.Key,
                    Plane = seed.Plane,
                    DefaultLevel = seed.DefaultLevel,
                    FloorLevel = seed.FloorLevel,
                    FloorTier = seed.Tier,
                    IsGrantableViaPermit = seed.Grant,
                    Description = seed.Description,
                };
                _db.ActionDefinitions.Add(added);

                if (
                    seed.Key == SpotifyRequestKey
                    && existing.TryGetValue(LegacyRequestKey, out ActionDefinition? legacy)
                )
                    await CopyLegacyOverridesAsync(legacy, added, ct);
            }
        }
    }

    private const string LegacyRequestKey = "music:request:submit";
    private const string SpotifyRequestKey = "music:request:spotify";

    /// <summary>
    /// One-time upgrade copy: a channel that customized the single request level keeps that level for Spotify.
    /// It runs only when the Spotify row is first created, so a channel that later resets its Spotify level is
    /// not given the old level back. YouTube starts at its safe default (opt-in).
    /// </summary>
    private async Task CopyLegacyOverridesAsync(
        ActionDefinition legacy,
        ActionDefinition spotify,
        CancellationToken ct
    )
    {
        List<ChannelActionOverride> customized = await _db
            .ChannelActionOverrides.IgnoreQueryFilters()
            .Where(o => o.ActionDefinitionId == legacy.Id && o.DeletedAt == null)
            .ToListAsync(ct);

        foreach (ChannelActionOverride source in customized)
            _db.ChannelActionOverrides.Add(
                new()
                {
                    BroadcasterId = source.BroadcasterId,
                    ActionDefinitionId = spotify.Id,
                    OverrideLevel = source.OverrideLevel,
                    SetByUserId = source.SetByUserId,
                }
            );
    }

    private static readonly IReadOnlyList<ActionSeed> Catalogue = Build();

    private static List<ActionSeed> Build()
    {
        List<ActionSeed> s = [];

        // ── Management plane (Default = Floor, Tier = Low, Grant = true unless noted; the
        //    M(key, default, floor) overload lowers the floor below the default for actions the broadcaster
        //    may choose to open to a trusted VIP/Sub) ──

        // Default == floor: the action requires `level` and can never be lowered below it.
        void M(string key, int level, DangerTier tier = DangerTier.Low, bool grant = true) =>
            s.Add(new(key, level, level, tier, grant, AuthPlane.Management));

        // Default ≠ floor: the action DEFAULTS to `defaultLevel` (its Twitch base role — nothing extra is
        // granted out of the box) but the broadcaster MAY lower the per-action requirement as far as
        // `floorLevel` via ChannelActionOverride. Used ONLY where abusing the action cannot cause
        // irreversible or serious harm: non-destructive reads and reversible, non-destructive writes.
        void MFloor(
            string key,
            int defaultLevel,
            int floorLevel,
            DangerTier tier = DangerTier.Low,
            bool grant = true
        ) => s.Add(new(key, defaultLevel, floorLevel, tier, grant, AuthPlane.Management));

        // Commands / pipelines / responses / timers — reads (and non-mutating pipeline validation) default to
        // the Moderator base but the broadcaster may lower them to Vip.
        //
        // CUSTOM COMMAND management (add/edit/DELETE) defaults to MODERATOR to match the dominant incumbent
        // convention (StreamElements, Nightbot, Streamlabs Cloudbot and Fossabot all let a Twitch mod manage
        // commands out of the box). It uses the Default==Floor form: the write bundles DELETE, so like
        // quotes:delete / timers:write it stays a "protected" action that CANNOT be lowered to Vip — a deleted
        // command is recoverable content, but wiping the command set is not something to hand a VIP by override.
        // The broadcaster may still RAISE the requirement via a ChannelActionOverride. The automation writes
        // below (pipelines / event responses / chat triggers / timers) are bot-internal tooling — reversible
        // and auditable, not Twitch-account-mutating — so they also default to Moderator (S-MOD-PERMS): the
        // moderator's job includes building/adjusting the bot's automation on the channel they moderate.
        MFloor("commands:read", Mod, Vip);
        M("commands:write", Mod);
        MFloor("commands:builtin:read", Mod, Vip);
        M("commands:builtin:write", Mod);
        MFloor("pipelines:read", Mod, Vip);
        // Pipelines, code scripts and overlays run as the streamer, so editing them starts at Editor. A
        // broadcaster may open each to moderators, or grant it to one named user.
        MFloor("pipelines:write", Editor, Mod);
        MFloor("pipelines:validate", Mod, Vip);
        MFloor("eventresponses:read", Mod, Vip);
        M("eventresponses:write", Mod);
        MFloor("chattriggers:read", Mod, Vip);
        M("chattriggers:write", Mod);
        MFloor("voicetriggers:read", Mod, Vip);
        M("voicetriggers:write", Mod);
        MFloor("chatpolls:read", Mod, Vip);
        MFloor("chatpolls:write", Mod, Vip);
        MFloor("timers:read", Mod, Vip);
        M("timers:write", Mod);

        // Bundles (marketplace.md §5) — export/import at Editor (imported code is sandboxed + disabled,
        // destructive actions bound by the importer's own runtime roles, D4); publish is Broadcaster-only.
        // `bundles:publish` is seeded now; its route ships with the marketplace-client slice.
        M("bundles:read", Mod);
        M("bundles:export", Mod);
        M("bundles:import", Mod);
        M("bundles:publish", Broadcaster);

        // Developer SDK (dev-platform.md §8) — the reflection-generated TS types + event catalog. A
        // non-destructive read of type metadata: DEFAULTS to the Moderator base but the broadcaster MAY lower
        // it to Vip so a trusted VIP building widgets/scripts can pull types. Any authenticated caller on their
        // own channel clears it out of the box.
        MFloor("sdk:read", Mod, Vip);

        // Roles & permits & code
        M("roles:read", Mod);
        M("roles:manage", Broadcaster, DangerTier.Critical, grant: false);
        s.Add(new("permit:issue", Broadcaster, Editor, DangerTier.Low, true, AuthPlane.Management));
        // Same rule as pipelines:write. Stays Critical tier and grantable to a named user (roles-permissions
        // §0.3), directly or through the Bot manager bundle.
        MFloor("code:script:author", Editor, Mod, DangerTier.Critical);
        // Bot manager bundle key (§0.3): expands to BotManagerBundle.Members, granted to one named user.
        M(BotManagerBundle.Key, Broadcaster, DangerTier.Critical);

        // Discord (not permit-grantable)
        M("discord:connection:read", Mod, grant: false);
        M("discord:connection:write", Broadcaster, grant: false);
        M("discord:config:read", Mod, grant: false);
        M("discord:config:write", LeadModerator, grant: false);
        M("discord:role:read", Mod, grant: false);
        M("discord:role:write", LeadModerator, grant: false);
        M("discord:optin:write", LeadModerator, grant: false);
        M("discord:dispatch:read", Mod, grant: false);

        // Bot identity — per-channel white-label bot connect/status/disconnect (identity-auth §5). Connecting
        // or severing a bot identity is owner-level and not permit-delegable; reading status is.
        M("channelbot:connect", Broadcaster, grant: false);
        M("channelbot:read", Broadcaster);
        M("channelbot:disconnect", Broadcaster, grant: false);

        // Moderation
        M("moderation:read", Mod);
        M("moderation:queue:read", Mod);
        M("moderation:queue:resolve", Mod);
        M("moderation:action:read", Mod);
        M("moderation:timeout", Mod);
        M("moderation:ban", Mod);
        // Mass ban reaches many accounts and channels: its own Critical row (audit and second check), but a
        // moderator of the channel may still start a batch there (S-MOD-MASSBAN-FLOOR).
        M("moderation:massban", Mod, DangerTier.Critical, grant: false);
        M("moderation:unban", Mod);
        M("moderation:delete_message", Mod);
        M("moderation:warn", Mod);
        M("moderation:note:write", Mod);
        M("moderation:history:read", Mod);
        M("moderation:history:write", Mod);
        M("moderation:automod:read", Mod);
        M("moderation:automod:write", LeadModerator);
        M("moderation:filter:read", Mod);
        M("moderation:filter:write", LeadModerator);
        M("moderation:nuke", LeadModerator, DangerTier.Critical, grant: false);
        M("moderation:nuke:read", LeadModerator);
        M("moderation:sharedban:read", LeadModerator);
        M("moderation:sharedban:write", LeadModerator, DangerTier.Critical, grant: false);
        M("moderation:escalation:read", Mod);
        M("moderation:escalation:write", LeadModerator);
        M("moderation:report:read", Mod);
        M("moderation:report:triage", LeadModerator);
        M("moderation:evidence:build", Mod);
        M("moderation:usercontext:read", Mod);
        M("moderation:chat:settings:read", Mod);
        M("moderation:chat:settings:write", Mod);
        M("moderation:shieldmode:read", Mod);
        M("moderation:shieldmode:write", LeadModerator);
        M("chat:announce", Mod);
        // Dashboard chat page (frontend-ia.md §Chat): chat-history read + read chat and send as the operator (or bot) (REST and
        // DashboardHub). chat:read DEFAULTS to Moderator but is broadcaster-lowerable to Vip (reading chat is
        // non-destructive); chat:send stays Moderator — sending as the bot is not something a VIP should do.
        MFloor("chat:read", Mod, Vip);
        M("chat:send", Mod);
        M("moderation:shoutout", Mod);
        M("moderation:chatcolor:write", Mod);
        M("moderation:vip", Broadcaster);
        M("moderation:moderator:write", Broadcaster, DangerTier.Critical, grant: false);
        // Whether moderators' mass bans across their channels also reach this channel: the owner's call alone.
        M("moderation:massban:optout", Broadcaster);
        // Whether an admin network block reaches this channel: the owner's call alone, off until they say so.
        M("moderation:networkblock:optin", Broadcaster);
        M("moderation:unbanrequest:read", Mod);
        M("moderation:unbanrequest:resolve", LeadModerator);
        // Twitch Guest Star (beta), run with the channel's own Twitch token.
        M("guest-star:read", Mod);
        M("guest-star:write", LeadModerator);
        M("moderation:blocklist:write", LeadModerator);
        M("moderation:suspicioususer:write", LeadModerator);

        // TTS
        // Reads default to the Moderator base, floor Vip (broadcaster may open the presentation config /
        // voice list to a VIP — non-destructive). tts:voice:test triggers audio (spammable) so it stays Mod.
        MFloor("tts:config:read", Mod, Vip);
        M("tts:config:write", Mod);
        MFloor("tts:voice:read", Mod, Vip);
        M("tts:voice:test", Mod);
        M("tts:uservoice:write", Mod);
        M("tts:queue:review", Mod);
        M("tts:playback:control", Mod);

        // EventSub / diagnostics / event store
        M("eventsub:read", Mod);
        M("eventsub:subscribe", Editor);
        M("eventsub:unsubscribe", Editor);
        M("twitch:diagnostics:read", Mod);
        M("eventstore:journal:read", Broadcaster);
        M("eventstore:projection:read", Mod);
        M("eventstore:projection:rebuild", Broadcaster);
        M("eventstore:replay:write", Broadcaster);
        M("eventstore:replay:republish", Broadcaster);
        // Portable journal export/import — exporting reads the entire journal; importing mutates it. Both are
        // owner-level and not permit-delegable below Broadcaster.
        M("eventstore:export", Broadcaster, grant: false);
        M("eventstore:import", Broadcaster, DangerTier.Critical, grant: false);
        // One-shot legacy backfill — reads the legacy bot's database and appends its channel history to the journal.
        // Mutates the journal, so it is owner-level and danger-tier Critical, like the portable import.
        M("eventstore:import:legacy", Broadcaster, DangerTier.Critical, grant: false);

        // Music
        M("music:config:write", Mod);
        // music-sr.md §5.1 floors GET config at management/Moderator with no named key; the read key follows
        // the catalogue's *:config:read convention (cf. economy:config:read). Default Moderator, floor Vip —
        // reading config is non-destructive so the broadcaster may open it to a VIP.
        MFloor("music:config:read", Mod, Vip);
        M("music:queue:moderate", Mod);
        M("music:token:read", Broadcaster);
        M("music:token:rotate", Broadcaster, DangerTier.Critical, grant: false);
        M("music:remote:control", Mod);
        M("music:library:write", Mod);
        // music-automation-controls.md D5 — gates which AllowedPipelineIds an automation token mint may
        // grant invoke rights over: every music_* pipeline action operates the broadcaster's own connected
        // Spotify/YouTube account, so it is Critical, not permit-delegable below Moderator.
        M("music:control:write", Mod, DangerTier.Critical, grant: false);

        // Stream / channel / live-ops
        // stream-admin.md §5 floors the stream-info/status/category reads at management entry (i.e. Moderator);
        // stream:read carries that DEFAULT now that Gate 1 is pure entry. Reading stream info is non-destructive,
        // so its floor drops to Vip and the broadcaster may open it to a VIP.
        MFloor("stream:read", Mod, Vip);
        M("stream:preset:write", Mod);
        M("stream:schedule:write", Mod);
        M("channel:title:write", Mod);
        M("channel:game:write", Mod);
        M("channel:tags:write", Mod);
        M("channel:ccl:write", Editor);
        M("channel:language:write", Mod);
        M("channel:brandedcontent:write", Editor);
        M("channel:extensions:write", Mod);
        M("chat:whisper:send", Editor);
        M("live-ops:polls:read", Mod);
        // Owner policy: moderators may run polls (a broadcaster-delegated action on the broadcaster's token) by
        // default, matching the platform's expectation — a broadcaster can still raise it via a channel override.
        M("live-ops:polls:write", Mod);
        M("live-ops:predictions:read", Mod);
        M("live-ops:predictions:write", Mod);
        M("live-ops:raids:read", Mod);
        M("live-ops:raids:write", Editor);
        M("live-ops:ads:read", Mod);
        M("live-ops:ads:write", Editor);
        M("live-ops:schedule:read", Mod);
        M("live-ops:schedule:write", Mod);
        M("live-ops:marker:create", Mod);
        M("live-ops:clips:write", Mod);

        // Automation API tokens (automation-api.md §5) — external credentials, so the write bundle
        // (create/rotate/revoke) is broadcaster-only Critical and never grantable.
        M("automation:tokens:read", Editor);
        M("automation:tokens:write", Broadcaster, DangerTier.Critical, grant: false);

        // OBS control (obs-control.md §7): config carries a vaulted secret + the bridge credential
        // (write = Critical, never grantable); scene/source control is the Moderator floor while the
        // broadcast bundle (start/stop stream & recording, raw requests) stays broadcaster-only.
        M("obs:config:read", Broadcaster);
        M("obs:config:write", Broadcaster, DangerTier.Critical, grant: false);
        // roles-permissions §0.3: OBS writes default to Editor; the broadcaster may lower them to
        // Moderator, or grant one named user. Listing the live scenes and sources is the separate
        // Moderator-level read key.
        MFloor("obs:control", Editor, Mod, DangerTier.Critical);
        M("obs:scene:read", Mod);
        M("obs:control:broadcast", Broadcaster, DangerTier.Critical);

        // VTube Studio (vtube-studio.md §5): the plugin token is minted by the in-VTS approval, never
        // typed into a form, so the write bundle stays plain (unlike obs:config:write).
        M("vts:config:read", Mod);
        M("vts:config:write", Broadcaster);
        M("vts:control", Mod);

        // Webhooks / widgets / integrations / dashboard / community / setup / analytics
        M("webhooks:inbound:read", Mod);
        M("webhooks:inbound:write", Editor);
        M("webhooks:outbound:read", Mod);
        M("webhooks:outbound:write", Editor);
        M("egress:allowlist:read", Mod);
        M("egress:allowlist:write", Editor);
        MFloor("widget:read", Mod, Vip);
        MFloor("widget:write", Editor, Mod);
        MFloor("widget:compile", Editor, Mod);
        MFloor("widget:version:read", Mod, Vip);
        MFloor("widget:rollback", Editor, Mod);
        MFloor("widget:install", Editor, Mod);
        M("integration:read", Mod);
        M("integration:write", Editor);
        // The kill switch takes back every stored token of the channel at once: the broadcaster's call alone.
        M("integration:revoke-all", Broadcaster, DangerTier.Critical);
        M("community:read", Mod);
        // Managing a viewer's trust level is a per-viewer moderation-tier community write.
        M("community:trust:write", Mod);
        MFloor("dashboard:read", Mod, Vip);
        // Dismissing an action-required inbox item is a mod-surface act on moderation signals (held
        // messages, dead tokens) — reversible bot-internal tooling, Moderator default (S-OWN22 T2).
        M("notifications:dismiss", Mod);
        // Trust tuning (S-OWN23): reading the numbers is a moderator-level diagnostic, but CHANGING
        // them retunes who the bot trusts and who it auto-actions channel-wide — an owner-shaped
        // decision, so the manage floor is the broadcaster, not a moderator.
        M("trust:policy:read", Mod);
        M("trust:policy:manage", Broadcaster);
        // Twitch's own AutoMod levels are the platform's pre-publish hold — the only lever that stops a
        // message before chat sees it. Reading is moderator-level; raising or lowering what Twitch holds
        // for the whole channel is the broadcaster's call.
        M("moderation:automod:twitch:read", Mod);
        M("moderation:automod:twitch:manage", Broadcaster);
        // Spam defence (spam-defense.md §6). Reading the detection log is a moderator's core review
        // work — it IS the review queue. Changing the weights retunes who the bot auto-actions
        // channel-wide and is where enforcement gets switched on at all, so like trust tuning the
        // manage floor is the broadcaster. Overturning a single verdict stays with moderators: it is
        // the correction path, and making it owner-only would leave mods watching false positives they
        // cannot fix.
        M("spam:policy:read", Mod);
        M("spam:policy:manage", Broadcaster);

        // Ad scheduler: moderators may look at the policy and what it did; changing it decides when the
        // bot snoozes or starts ads on the channel, which costs the streamer money, so the floor is the broadcaster.
        M("ads:policy:read", Mod);
        M("ads:policy:manage", Broadcaster);
        M("spam:detections:read", Mod);
        M("spam:detections:manage", Mod);
        M("spam:lockdown:read", Mod);
        M("spam:lockdown:manage", LeadModerator);
        // Re-broadcasting a past alert to overlays is presentation-only (no currency/loyalty/reward
        // side effect), same moderator floor as the other widget/dashboard write actions.
        M("dashboard:replay", Mod);
        // Building the kept recap of a past stream rewrites that stream's saved end credits: owner-shaped.
        M("dashboard:recap:build", Broadcaster);
        M("setup:write", Broadcaster, grant: false);
        // Per-channel feature enablement (FeaturesController): read + toggle both default to Moderator —
        // reversible bot-internal tooling (S-MOD-PERMS).
        M("feature:read", Mod);
        M("feature:write", Mod);
        M("analytics:read", Mod);
        M("analytics:viewer:read", Mod);

        // Economy (management)
        M("economy:config:read", Mod);
        M("economy:config:write", Mod);
        M("economy:earning-rules:read", Mod);
        M("economy:earning-rules:write", Mod);
        M("economy:earning-rules:delete", Mod);
        M("economy:accounts:read", Mod);
        M("economy:games:write", Mod);

        // Live games (live-games.md §5): starting/cancelling an overlay round is Moderator live-ops;
        // the per-game config (odds/bets/enable) is Moderator too (economy:games:write above).
        M("games:session:read", Mod);
        M("games:session:start", Mod);
        M("games:session:cancel", Mod);
        M("economy:catalog:create", Mod);
        M("economy:catalog:update", Mod);
        M("economy:catalog:delete", Mod);
        M("economy:catalog:refund", LeadModerator);
        M("economy:catalog:purchases:read", Mod);
        M("economy:account:freeze", Mod);
        M("economy:account:adjust", Mod);
        M("economy:ledger:read", Mod);
        M("economy:leaderboards:config:read", Mod);
        M("economy:leaderboards:config:write", Mod);
        M("economy:leaderboards:config:delete", Mod);
        // Jar update/delete affects every member channel's shared pool, not just the caller's own — the
        // service also enforces owner-only regardless of floor, matching the catalog/leaderboard-config
        // CRUD floor above rather than the jar's own create/invite/contribute actions (community plane).
        M("economy:jars:update", Mod);
        M("economy:jars:delete", Mod);

        // Billing (owner-level control — reads included; mods/editors never see or touch billing)
        M("billing:read", Broadcaster);
        M("billing:manage", Broadcaster);

        // Federation opt-ins (cross-instance sharing — default-deny, LeadModerator gated)
        M("federation:optin:read", LeadModerator);
        M("federation:optin:write", LeadModerator);
        M("federation:optin:delete", LeadModerator);

        // Rewards — reading the reward list defaults to Moderator, floor Vip (non-destructive). Managing rewards
        // is Editor, as on Twitch, where a channel editor manages channel point rewards. Syncing stays owner-level.
        MFloor("reward:read", Mod, Vip);
        M("reward:manage", Editor);
        M("reward:sync", Broadcaster);
        M("reward:redemption:read", Mod);
        M("reward:redemption:fulfill", Mod);
        M("reward:redemption:refund", Mod);

        // Quotes (quotes.md §5) — reading + curating (add/edit, including a `!quote` reply) are VIP and up out
        // of the box. Deleting is low-but-real data loss, so quotes:delete stays Moderator with a Moderator
        // FLOOR — it can never be lowered to VIP. The DELETE route carries quotes:delete; POST/PUT carry
        // quotes:write.
        M("quotes:read", Vip);
        M("quotes:write", Vip);
        M("quotes:delete", Mod);

        // Pick-lists (the generic {list.pick.<name>} primitive) — mirrors Quotes: reading + curating
        // (create/edit) DEFAULT to Moderator but the broadcaster MAY lower them to Vip (floor Vip) so a trusted
        // VIP can help build lists; deleting is low-but-real data loss, so picklists:delete stays Moderator with
        // a Moderator floor. The DELETE route carries picklists:delete; POST/PUT carry picklists:write.
        MFloor("picklists:read", Mod, Vip);
        MFloor("picklists:write", Mod, Vip);
        M("picklists:delete", Mod);

        // Giveaways (giveaways.md §6) — running a giveaway (open/close/draw/redraw) is live-ops work, so
        // read + write sit at Moderator. The code pools hold VALUABLE SECRETS (game keys), so
        // giveaways:codes:write is Broadcaster with a Broadcaster floor — never delegable below the owner.
        M("giveaways:read", Mod);
        M("giveaways:write", Mod);
        M("giveaways:codes:write", Broadcaster);

        // Custom data sources (custom-events.md §5) — the pipeline-facing external data feeds (HypeRate,
        // Pulsoid, webhooks). Read + write (create/update/delete/test) both default to Moderator — bot-internal
        // tooling, reversible (S-MOD-PERMS).
        M("customdata:read", Mod);
        M("customdata:write", Mod);

        // Per-viewer data store (per-viewer-data.md §5) — a viewer's custom key/values (death counters,
        // quest flags). Browsing and hand-editing what pipelines wrote both default to Moderator (S-MOD-PERMS).
        M("viewerdata:read", Mod);
        M("viewerdata:write", Mod);

        // Engagement triggers (engagement.md §5) — auto-greet/loyalty config. Read at Moderator, toggling
        // the triggers (write) both default to Moderator (S-MOD-PERMS).
        M("engagement:read", Mod);
        M("engagement:write", Mod);

        // Media share (media-share.md §5) — the viewer clip/video queue. Reading + moderating the queue
        // (approve/reject/skip/reorder) is Moderator work; changing the config (enable/cost/caps) also
        // defaults to Moderator now (S-MOD-PERMS) — reversible bot-internal tooling.
        M("media:read", Mod);
        M("media:moderate", Mod);
        M("media:write", Mod);

        // Supporter events (supporter-events.md §5) — monetization ingest (tips/memberships/merch/charity).
        // Reading connections + recorded events is Moderator work; connecting a payout/identity-bearing money
        // source is Broadcaster-only, Critical, and NOT permit-delegable.
        M("supporters:read", Mod);
        M("supporters:config:write", Broadcaster, DangerTier.Critical, grant: false);

        // Sound clips (sound-system.md §5) — audio clip library for pipeline SendSound actions. Read
        // (including preview playback, non-mutating) DEFAULTS to Moderator, floor Vip (broadcaster may open it
        // to a VIP); write (upload/update/delete) defaults to Moderator (S-MOD-PERMS).
        MFloor("sounds:read", Mod, Vip);
        M("sounds:write", Mod);

        // ── Community plane (Default = Floor = Everyone(0), Tier = Low, Grant = true) ──
        void C(string key) =>
            s.Add(new(key, Everyone, Everyone, DangerTier.Low, true, AuthPlane.Community));

        // music:request:submit is the umbrella "may request a song at all" gate of the dashboard endpoint. The
        // per-service keys below decide the rest: Spotify is safe by default (Everyone), YouTube is opt-in
        // (Broadcaster by default, floor Everyone, so the channel raises its reach to Mods, Subs or Everyone).
        C("music:request:submit");
        C("music:request:spotify");
        s.Add(
            new(
                "music:request:youtube",
                Broadcaster,
                Everyone,
                DangerTier.Low,
                true,
                AuthPlane.Community
            )
        );
        // Reading the queue and the now-playing track: the public song-request page, the music widget and
        // every signed-in viewer read it (music-sr.md §5.1 community / Everyone). A broadcaster may raise it.
        C("music:queue:read");
        C("moderation:report:file");
        C("economy:catalog:read");
        C("economy:catalog:purchase");
        C("economy:games:read");
        C("economy:games:play");
        C("economy:games:history:read");
        C("economy:jars:read");
        C("economy:jars:create");
        C("economy:jars:membership:accept");
        C("economy:jars:membership:revoke");
        C("economy:jars:invite");
        C("economy:jars:contribute");
        C("economy:jars:withdraw");
        C("economy:jars:history:read");
        C("economy:leaderboards:read");
        C("economy:leaderboards:opt-in");
        C("economy:leaderboards:opt-out");
        // Reading ANOTHER member's wallet is a Moderator action (community plane, "self-or-Gate-2" per economy.md
        // §5): a participant reads their OWN wallet via the self-bound GET /accounts/me (Everyone), so the keyed
        // GET /accounts/{viewerUserId} route floors at Moderator. Seeding it at Everyone leaked every viewer's
        // balance to every other viewer.
        s.Add(new("economy:account:read", Mod, Mod, DangerTier.Low, true, AuthPlane.Community));
        C("economy:consent:read");
        C("economy:consent:write");
        C("economy:consent:revoke");
        C("economy:transfer:write");
        C("economy:earning");

        // Chat decoration standing (chat-decoration spec §3.5 / step 90): rendering a viewer's inline HTML and
        // fetching a link preview DEFAULT to the Subscriber rung — the live badge the legacy bot keyed on — but
        // are permittable (a !permit grant unlocks them) and the broadcaster may lower the floor to Everyone.
        // Not Twitch-gated: a resolved Subscriber level counts as much as the badge.
        s.Add(
            new(
                ChatDecorationCapabilities.RenderHtml,
                Subscriber,
                Everyone,
                DangerTier.Low,
                true,
                AuthPlane.Community
            )
        );
        s.Add(
            new(
                ChatDecorationCapabilities.PreviewLinks,
                Subscriber,
                Everyone,
                DangerTier.Low,
                true,
                AuthPlane.Community
            )
        );
        // A viewer's own template text in a reward input or after a chat command (on the use_viewer_templates feature): text and read-only
        // info helpers only. It defaults to the Subscriber rung, is permittable to one viewer, and the broadcaster
        // may lower the floor to Everyone or raise the rung.
        s.Add(
            new(
                ViewerTemplateCapabilities.RewardInput,
                Subscriber,
                Everyone,
                DangerTier.Low,
                true,
                AuthPlane.Community
            )
        );
        // A link in chat HTML to a host off the channel's link allowlist. It defaults to the Moderator rung: a link
        // can lead viewers to phishing or malware, so only people the channel already trusts get it by default. A
        // broadcaster grants it to one person, or lowers the rung, when they trust them; without it the link is
        // unwrapped to its text.
        s.Add(
            new(
                ChatDecorationCapabilities.LinkExternally,
                Mod,
                Everyone,
                DangerTier.Low,
                true,
                AuthPlane.Community,
                "Keep links to sites that are not on the channel's link allowlist in chat HTML. Without it, such a link shows as plain text."
            )
        );

        // Pronouns (pronouns.md §5) — a viewer setting their OWN pronoun/override. The special-category
        // consent gate is enforced in the service layer, not the role floor.
        C("pronouns:self:write");

        // Viewer chat (chat-client.md §9a): any signed-in viewer reads live chat and sends in their OWN voice. The
        // owner switches it off by raising the key with a ChannelActionOverride.
        C("chat:viewer:read");
        C("chat:viewer:send");

        return s;
    }

    private readonly record struct ActionSeed(
        string Key,
        int DefaultLevel,
        int FloorLevel,
        DangerTier Tier,
        bool Grant,
        AuthPlane Plane,
        string? Description = null
    );
}
