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
/// <para>
/// Every row carries one plain sentence saying what a person with it can do. The dashboard shows the same
/// sentence in its own language (<c>dashboard.settings.permissions.about</c>).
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
                row.Description = seed.Description;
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
                    await CopyOverridesAsync(legacy, added, ct);

                if (
                    WriteKeyBeforeReadKey.TryGetValue(seed.Key, out string? writeKey)
                    && existing.TryGetValue(writeKey, out ActionDefinition? write)
                )
                    await CopyReadersAsync(write, added, ct);
            }
        }

        await RemoveUnreadAsync(existing.Values, ct);
    }

    /// <summary>
    /// Removes what no gate reads: every stored key that left the catalogue, with the levels channels chose for
    /// it, and every live permit on such a key or on a <see cref="LevelOnlyKeys">level-only key</see>. It runs
    /// after the upgrade copies, so a key that was split or renamed first hands over its levels and permits.
    /// </summary>
    private async Task RemoveUnreadAsync(
        IReadOnlyCollection<ActionDefinition> stored,
        CancellationToken ct
    )
    {
        HashSet<string> shipped = new(Catalogue.Select(seed => seed.Key), StringComparer.Ordinal);
        List<ActionDefinition> retired = [.. stored.Where(row => !shipped.Contains(row.ActionKey))];
        List<Guid> retiredIds = [.. retired.Select(row => row.Id)];
        List<Guid?> permitlessIds =
        [
            .. stored
                .Where(row =>
                    !shipped.Contains(row.ActionKey) || LevelOnlyKeys.Contains(row.ActionKey)
                )
                .Select(row => (Guid?)row.Id),
        ];

        _db.ChannelActionOverrides.RemoveRange(
            await _db
                .ChannelActionOverrides.IgnoreQueryFilters()
                .Where(o => retiredIds.Contains(o.ActionDefinitionId) && o.DeletedAt == null)
                .ToListAsync(ct)
        );
        _db.PermitGrants.RemoveRange(
            await _db
                .PermitGrants.IgnoreQueryFilters()
                .Where(p =>
                    permitlessIds.Contains(p.ActionDefinitionId)
                    && p.RevokedAt == null
                    && p.DeletedAt == null
                )
                .ToListAsync(ct)
        );
        _db.ActionDefinitions.RemoveRange(retired);
    }

    private const string LegacyRequestKey = "music:request:submit";
    private const string SpotifyRequestKey = "music:request:spotify";
    private const string YouTubeRequestKey = "music:request:youtube";

    // SongRequestSourceAccess compares the requester's role only, so a permit for one person does nothing here.
    private static readonly string[] LevelOnlyKeys = [SpotifyRequestKey, YouTubeRequestKey];

    // Each read key that was split off, with the write key that guarded its routes until then.
    private static readonly IReadOnlyDictionary<string, string> WriteKeyBeforeReadKey =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["giveaways:codes:read"] = "giveaways:codes:write",
            ["live-ops:clips:read"] = "live-ops:clips:write",
            ["moderation:suspicioususer:read"] = "moderation:suspicioususer:write",
            ["music:library:read"] = "music:library:write",
        };

    /// <summary>
    /// One-time upgrade copy: whoever could read through the write key can still read. The platform default, the
    /// levels channels chose and the permits of single persons go along, each permit with its own end.
    /// It runs only when the read row is first created, so a later change to it is never undone.
    /// </summary>
    private async Task CopyReadersAsync(
        ActionDefinition write,
        ActionDefinition read,
        CancellationToken ct
    )
    {
        read.PlatformDefaultLevel = write.PlatformDefaultLevel;
        read.PlatformDefaultSetByUserId = write.PlatformDefaultSetByUserId;
        read.PlatformDefaultSetAt = write.PlatformDefaultSetAt;

        await CopyOverridesAsync(write, read, ct);

        List<PermitGrant> permits = await _db
            .PermitGrants.IgnoreQueryFilters()
            .Where(p =>
                p.ActionDefinitionId == write.Id && p.RevokedAt == null && p.DeletedAt == null
            )
            .ToListAsync(ct);

        foreach (PermitGrant source in permits)
            _db.PermitGrants.Add(
                new()
                {
                    BroadcasterId = source.BroadcasterId,
                    UserId = source.UserId,
                    GrantType = source.GrantType,
                    ActionDefinitionId = read.Id,
                    GrantedByUserId = source.GrantedByUserId,
                    ExpiresAt = source.ExpiresAt,
                    Reason = source.Reason,
                }
            );
    }

    /// <summary>
    /// One-time upgrade copy: a channel that customized the level of <paramref name="from"/> keeps that level
    /// for <paramref name="to"/>. It runs only when the new row is first created, so a channel that later resets
    /// its level is not given the old one back. YouTube requests get no copy: they start at their safe default.
    /// </summary>
    private async Task CopyOverridesAsync(
        ActionDefinition from,
        ActionDefinition to,
        CancellationToken ct
    )
    {
        List<ChannelActionOverride> customized = await _db
            .ChannelActionOverrides.IgnoreQueryFilters()
            .Where(o => o.ActionDefinitionId == from.Id && o.DeletedAt == null)
            .ToListAsync(ct);

        foreach (ChannelActionOverride source in customized)
            _db.ChannelActionOverrides.Add(
                new()
                {
                    BroadcasterId = source.BroadcasterId,
                    ActionDefinitionId = to.Id,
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
        void M(
            string key,
            string description,
            int level,
            DangerTier tier = DangerTier.Low,
            bool grant = true
        ) => s.Add(new(key, level, level, tier, grant, AuthPlane.Management, description));

        // Default ≠ floor: the action DEFAULTS to `defaultLevel` (its Twitch base role — nothing extra is
        // granted out of the box) but the broadcaster MAY lower the per-action requirement as far as
        // `floorLevel` via ChannelActionOverride. Used ONLY where abusing the action cannot cause
        // irreversible or serious harm: non-destructive reads and reversible, non-destructive writes.
        void MFloor(
            string key,
            string description,
            int defaultLevel,
            int floorLevel,
            DangerTier tier = DangerTier.Low,
            bool grant = true
        ) =>
            s.Add(
                new(key, defaultLevel, floorLevel, tier, grant, AuthPlane.Management, description)
            );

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
        MFloor(
            "commands:read",
            "See every command, its replies and the ready-made presets.",
            Mod,
            Vip
        );
        M(
            "commands:write",
            "Create, change and delete commands, and switch built-in commands on or off.",
            Mod
        );
        MFloor(
            "pipelines:read",
            "See the pipelines and what happened on their past runs.",
            Mod,
            Vip
        );
        // Pipelines, code scripts and overlays run as the streamer, so editing them starts at Editor. A
        // broadcaster may open each to moderators, or grant it to one named user.
        MFloor(
            "pipelines:write",
            "Create, change, delete and run pipelines, which act as the streamer.",
            Editor,
            Mod
        );
        MFloor("pipelines:validate", "Check a pipeline for mistakes without saving it.", Mod, Vip);
        MFloor(
            "eventresponses:read",
            "See what the bot does on follows, subs, raids and other Twitch events.",
            Mod,
            Vip
        );
        M("eventresponses:write", "Change, test and reset what the bot does on an event.", Mod);
        MFloor("chattriggers:read", "See the chat words that make the bot reply.", Mod, Vip);
        M(
            "chattriggers:write",
            "Create, change and delete chat words that make the bot reply.",
            Mod
        );
        MFloor(
            "voicetriggers:read",
            "See the spoken phrases the bot listens for and the listener link.",
            Mod,
            Vip
        );
        M(
            "voicetriggers:write",
            "Create, change and delete spoken phrases the bot listens for.",
            Mod
        );
        MFloor("chatpolls:read", "See the chat polls with their choices and results.", Mod, Vip);
        MFloor("chatpolls:write", "Open and close a poll in chat.", Mod, Vip);
        MFloor("timers:read", "See the messages the bot posts on a timer.", Mod, Vip);
        M("timers:write", "Create, change, delete, pause and bring back timed messages.", Mod);

        // Bundles (marketplace.md §5) — export/import at Editor (imported code is sandboxed + disabled,
        // destructive actions bound by the importer's own runtime roles, D4); publish is Broadcaster-only.
        // `bundles:publish` is seeded now; its route ships with the marketplace-client slice.
        M("bundles:read", "See the installed bundles and browse the marketplace.", Mod);
        M("bundles:export", "Save parts of the bot setup as a bundle file.", Mod);
        M(
            "bundles:import",
            "Check, install and remove bundles from a file or the marketplace.",
            Mod
        );
        M(
            "bundles:publish",
            "Publish bundles to the marketplace under the channel's name.",
            Broadcaster
        );

        // Developer SDK (dev-platform.md §8) — the reflection-generated TS types + event catalog. A
        // non-destructive read of type metadata: DEFAULTS to the Moderator base but the broadcaster MAY lower
        // it to Vip so a trusted VIP building widgets/scripts can pull types.
        MFloor("sdk:read", "Download the files needed to build widgets and scripts.", Mod, Vip);

        // Roles & permits & code
        M("roles:read", "See who has which role and what each person may do.", Mod);
        M(
            "roles:manage",
            "Give and take roles, and decide which role each action needs.",
            Broadcaster,
            DangerTier.Critical,
            grant: false
        );
        s.Add(
            new(
                "permit:issue",
                Broadcaster,
                Editor,
                DangerTier.Low,
                true,
                AuthPlane.Management,
                "Give one person a temporary role or permission, and take it back."
            )
        );
        // Same rule as pipelines:write. Stays Critical tier and grantable to a named user (roles-permissions
        // §0.3), directly or through the Bot manager bundle.
        MFloor(
            "code:script:author",
            "Write and run code scripts, which act as the streamer.",
            Editor,
            Mod,
            DangerTier.Critical
        );
        // Bot manager bundle key (§0.3): expands to BotManagerBundle.Members, granted to one named user.
        M(
            BotManagerBundle.Key,
            "Build commands, timers, pipelines, widgets, sounds and voices for the channel.",
            Broadcaster,
            DangerTier.Critical
        );

        // Discord (not permit-grantable)
        M(
            "discord:connection:read",
            "See which Discord server is linked and its status.",
            Mod,
            grant: false
        );
        M(
            "discord:connection:write",
            "Disconnect Discord and switch the live posts on or off.",
            Broadcaster,
            grant: false
        );
        M(
            "discord:config:read",
            "See the messages the bot posts on Discord and the live role.",
            Mod,
            grant: false
        );
        M(
            "discord:config:write",
            "Create, change and delete the Discord messages and the live role.",
            LeadModerator,
            grant: false
        );
        M("discord:role:read", "See the Discord roles the bot can hand out.", Mod, grant: false);
        M(
            "discord:role:write",
            "Change the Discord roles the bot hands out and post the sign-up button.",
            LeadModerator,
            grant: false
        );
        M(
            "discord:optin:write",
            "Add a person to a Discord role or remove them from it.",
            LeadModerator,
            grant: false
        );
        M(
            "discord:dispatch:read",
            "See the history of what the bot posted on Discord.",
            Mod,
            grant: false
        );

        // Bot identity — per-channel white-label bot connect/status/disconnect (identity-auth §5). Connecting
        // or severing a bot identity is owner-level and not permit-delegable; reading status is.
        M(
            "channelbot:connect",
            "Let the bot chat under the channel's own bot name.",
            Broadcaster,
            grant: false
        );
        M(
            "channelbot:read",
            "See the status of the channel's bot account and its Twitch access.",
            Broadcaster
        );
        M(
            "channelbot:disconnect",
            "Stop the bot from chatting under the channel's own bot name.",
            Broadcaster,
            grant: false
        );

        // Moderation
        M("moderation:read", "See bans, moderators, safety status and shoutout ideas.", Mod);
        M("moderation:queue:read", "See the messages held for review and the raid checks.", Mod);
        M("moderation:queue:resolve", "Approve or deny a message that is held for review.", Mod);
        M("moderation:action:read", "See the log of what moderators and the bot did.", Mod);
        M("moderation:ban", "Ban viewers from chat and clean up spam copies of their names.", Mod);
        // Mass ban reaches many accounts and channels: its own Critical row (audit and second check), but a
        // moderator of the channel may still start a batch there (S-MOD-MASSBAN-FLOOR).
        M(
            "moderation:massban",
            "Ban a list of accounts, such as a follow-bot wave, in every channel the person moderates.",
            Mod,
            DangerTier.Critical,
            grant: false
        );
        M("moderation:unban", "Lift a ban so the viewer can chat again.", Mod);
        M("moderation:delete_message", "Delete one chat message or clear the whole chat.", Mod);
        M(
            "moderation:warn",
            "Send a viewer a warning they must accept before they chat again.",
            Mod
        );
        M("moderation:note:write", "Create, change and delete private notes about a viewer.", Mod);
        M(
            "moderation:history:read",
            "See earlier actions such as bans, for the channel or one viewer.",
            Mod
        );
        M("moderation:history:write", "Add a note to the moderation history of a viewer.", Mod);
        M("moderation:automod:read", "See how the bot's own automatic moderation is set.", Mod);
        M(
            "moderation:automod:write",
            "Change how the bot's own automatic moderation works.",
            LeadModerator
        );
        M(
            "moderation:filter:read",
            "See the chat filters and blocked words, and test a filter.",
            Mod
        );
        M(
            "moderation:filter:write",
            "Create, change and delete chat filters and rules.",
            LeadModerator
        );
        M(
            "moderation:nuke",
            "Remove a whole wave of messages or accounts at once, and undo it.",
            LeadModerator,
            DangerTier.Critical,
            grant: false
        );
        M("moderation:nuke:read", "See the past mass cleanups of chat.", LeadModerator);
        M(
            "moderation:sharedban:read",
            "See which other channels share bans with this one.",
            LeadModerator
        );
        M(
            "moderation:sharedban:write",
            "Change ban sharing and which channels are trusted for it.",
            LeadModerator,
            DangerTier.Critical,
            grant: false
        );
        M("moderation:escalation:read", "See what happens when a viewer breaks a rule again.", Mod);
        M(
            "moderation:escalation:write",
            "Change the steps for repeat offenses and reset a viewer's count.",
            LeadModerator
        );
        M("moderation:report:read", "See the reports viewers sent in.", Mod);
        M("moderation:report:triage", "Close a viewer report with a decision.", LeadModerator);
        M(
            "moderation:usercontext:read",
            "See the full picture of one viewer, with the private notes.",
            Mod
        );
        M(
            "moderation:chat:settings:read",
            "See chat rules such as slow mode and followers only.",
            Mod
        );
        M(
            "moderation:chat:settings:write",
            "Change chat rules such as slow mode and followers only.",
            Mod
        );
        M(
            "moderation:shieldmode:read",
            "See whether Shield Mode, Twitch's emergency chat lock, is on.",
            Mod
        );
        M(
            "moderation:shieldmode:write",
            "Switch Shield Mode on or off to lock chat down.",
            LeadModerator
        );
        M("chat:announce", "Post a chat message that stands out in a colored box.", Mod);
        // Dashboard chat page (frontend-ia.md §Chat): chat-history read + read chat and send as the operator (or bot) (REST and
        // DashboardHub). chat:read DEFAULTS to Moderator but is broadcaster-lowerable to Vip (reading chat is
        // non-destructive); chat:send stays Moderator — sending as the bot is not something a VIP should do.
        MFloor("chat:read", "Read and search chat and its history in the dashboard.", Mod, Vip);
        M("chat:send", "Send chat messages and whispers as themselves or as the bot.", Mod);
        M("moderation:shoutout", "Give shoutouts and set up the automatic ones.", Mod);
        M("moderation:vip", "Give and take away VIP status.", Broadcaster);
        M(
            "moderation:moderator:write",
            "Give a viewer moderator rights on Twitch, or take them away.",
            Broadcaster,
            DangerTier.Critical,
            grant: false
        );
        // Whether moderators' mass bans across their channels also reach this channel: the owner's call alone.
        M(
            "moderation:massban:optout",
            "Decide whether mass bans by moderators reach this channel.",
            Broadcaster
        );
        // Whether an admin network block reaches this channel: the owner's call alone, off until they say so.
        M(
            "moderation:networkblock:optin",
            "Decide whether blocks from the bot's operators apply here.",
            Broadcaster
        );
        M(
            "moderation:unbanrequest:read",
            "See the requests from banned viewers to come back.",
            Mod
        );
        M(
            "moderation:unbanrequest:resolve",
            "Approve or deny a request to lift a ban.",
            LeadModerator
        );
        // Twitch Guest Star (beta), run with the channel's own Twitch token.
        M("guest-star:read", "See the Guest Star settings, session and invites.", Mod);
        M(
            "guest-star:write",
            "Run Guest Star sessions, invite guests and place them on screen.",
            LeadModerator
        );
        M(
            "moderation:blocklist:write",
            "Add and remove blocked words, here or in every channel they moderate.",
            LeadModerator
        );
        M(
            "moderation:suspicioususer:read",
            "See whether a viewer is marked as suspicious on Twitch.",
            LeadModerator
        );
        M(
            "moderation:suspicioususer:write",
            "Mark a viewer as suspicious or change their moderation standing.",
            LeadModerator
        );

        // TTS
        // Reads default to the Moderator base, floor Vip (broadcaster may open the presentation config /
        // voice list to a VIP — non-destructive). tts:voice:test triggers audio (spammable) so it stays Mod.
        MFloor(
            "tts:config:read",
            "See the speech settings, the word list and what was read aloud.",
            Mod,
            Vip
        );
        M(
            "tts:config:write",
            "Change the speech settings, the word list and the voice service key.",
            Mod
        );
        MFloor(
            "tts:voice:read",
            "See the available voices and which voice a viewer uses.",
            Mod,
            Vip
        );
        M("tts:voice:test", "Play a test with a voice, also on the overlay.", Mod);
        M(
            "tts:uservoice:write",
            "Pick or clear the voice that reads a viewer's messages aloud.",
            Mod
        );
        M(
            "tts:queue:review",
            "See messages waiting to be read aloud, and approve or reject them.",
            Mod
        );
        M("tts:playback:control", "Skip, pause, resume and clear the speech that is playing.", Mod);

        // EventSub / diagnostics / event store
        M("eventsub:read", "See which Twitch events the bot listens to.", Mod);
        M("eventsub:subscribe", "Start listening to a Twitch event and repair the list.", Editor);
        M("eventsub:unsubscribe", "Stop the bot from listening to a Twitch event.", Editor);
        M(
            "twitch:diagnostics:read",
            "See which Twitch access is missing and ask for it again.",
            Mod
        );
        M(
            "eventstore:journal:read",
            "Read the full record of everything that happened on the channel.",
            Broadcaster
        );
        M(
            "eventstore:projection:rebuild",
            "Build the totals and lists again from the channel's record.",
            Broadcaster
        );
        M("eventstore:replay:write", "Play past events through the bot again.", Broadcaster);
        // Portable journal export/import — exporting reads the entire journal; importing mutates it. Both are
        // owner-level and not permit-delegable below Broadcaster.
        M(
            "eventstore:export",
            "Download the full record of the channel.",
            Broadcaster,
            grant: false
        );
        M(
            "eventstore:import",
            "Load a downloaded channel record into this channel.",
            Broadcaster,
            DangerTier.Critical,
            grant: false
        );
        // One-shot legacy backfill — reads the legacy bot's database and appends its channel history to the journal.
        // Mutates the journal, so it is owner-level and danger-tier Critical, like the portable import.
        M(
            "eventstore:import:legacy",
            "Bring the channel history over from the old bot.",
            Broadcaster,
            DangerTier.Critical,
            grant: false
        );

        // Music
        M("music:config:write", "Change the music and song request settings.", Mod);
        // music-sr.md §5.1 floors GET config at management/Moderator with no named key; the read key follows
        // the catalogue's *:config:read convention (cf. economy:config:read). Default Moderator, floor Vip —
        // reading config is non-destructive so the broadcaster may open it to a VIP.
        MFloor(
            "music:config:read",
            "See the music settings, song history and blocked songs.",
            Mod,
            Vip
        );
        M(
            "music:queue:moderate",
            "Open or close requests, and skip, move, remove or ban songs.",
            Mod
        );
        M("music:token:read", "See the secret link of the song request page.", Broadcaster);
        M(
            "music:token:rotate",
            "Replace the secret link of the song request page.",
            Broadcaster,
            DangerTier.Critical,
            grant: false
        );
        M(
            "music:remote:control",
            "Set volume, seek, shuffle, repeat and pick the playback device.",
            Mod
        );
        M("music:library:read", "See the playlists of the connected music account.", Mod);
        // music-automation-controls.md D5 — gates which AllowedPipelineIds an automation token mint may
        // grant invoke rights over: every music_* pipeline action operates the broadcaster's own connected
        // Spotify/YouTube account, so it is Critical, not permit-delegable below Moderator.
        M(
            "music:control:write",
            "Let outside tools run pipelines that control the streamer's music.",
            Mod,
            DangerTier.Critical,
            grant: false
        );

        // Stream / channel / live-ops
        // stream-admin.md §5 floors the stream-info/status/category reads at management entry (i.e. Moderator);
        // stream:read carries that DEFAULT now that Gate 1 is pure entry. Reading stream info is non-destructive,
        // so its floor drops to Vip and the broadcaster may open it to a VIP.
        MFloor(
            "stream:read",
            "See the stream details and search categories and channels.",
            Mod,
            Vip
        );
        M("channel:title:write", "Change the stream title and the other stream details.", Mod);
        M("channel:game:write", "Change the category or game of the stream.", Mod);
        M("channel:tags:write", "Change the tags that help viewers find the stream.", Mod);
        M("live-ops:polls:read", "See Twitch polls and the history of polls and predictions.", Mod);
        // Owner policy: moderators may run polls (a broadcaster-delegated action on the broadcaster's token) by
        // default, matching the platform's expectation — a broadcaster can still raise it via a channel override.
        M("live-ops:polls:write", "Start a poll that viewers vote in on Twitch, and end it.", Mod);
        M(
            "live-ops:predictions:read",
            "See the predictions that viewers bet channel points on.",
            Mod
        );
        M(
            "live-ops:predictions:write",
            "Start a prediction, then pick the winning outcome or end it.",
            Mod
        );
        M(
            "live-ops:raids:read",
            "See the raid that is going out and the rules that rank who to raid.",
            Mod
        );
        M("live-ops:raids:write", "Start and cancel a raid, and change who is suggested.", Editor);
        M("live-ops:ads:read", "See when the next ads are due.", Mod);
        M("live-ops:ads:write", "Start an ad break or push the next one back.", Editor);
        M("live-ops:schedule:read", "See the stream schedule and its calendar file.", Mod);
        M(
            "live-ops:schedule:write",
            "Create, change and delete planned streams and schedule settings.",
            Mod
        );
        M("live-ops:marker:create", "Put a marker in the stream to find a moment later.", Mod);
        M("live-ops:clips:read", "See the Twitch clips of the channel.", Mod);
        M("live-ops:clips:write", "Make clips and upload one to YouTube.", Mod);

        // Automation API tokens (automation-api.md §5) — external credentials, so the write bundle
        // (create/rotate/revoke) is broadcaster-only Critical and never grantable.
        M(
            "automation:tokens:read",
            "See which outside tools, such as a Stream Deck, have a key.",
            Editor
        );
        M(
            "automation:tokens:write",
            "Create, renew and remove keys that let outside tools run the bot.",
            Broadcaster,
            DangerTier.Critical,
            grant: false
        );

        // OBS control (obs-control.md §7): config carries a vaulted secret + the bridge credential
        // (write = Critical, never grantable); scene/source control is the Moderator floor while the
        // broadcast bundle (start/stop stream & recording, raw requests) stays broadcaster-only.
        M("obs:config:read", "See whether OBS is connected to the bot.", Broadcaster);
        M(
            "obs:config:write",
            "Set up the OBS connection and replace its secret key.",
            Broadcaster,
            DangerTier.Critical,
            grant: false
        );
        // roles-permissions §0.3: OBS writes default to Editor; the broadcaster may lower them to
        // Moderator, or grant one named user. Listing the live scenes and sources is the separate
        // Moderator-level read key.
        MFloor(
            "obs:control",
            "Switch scenes, change sources and set the volume in OBS.",
            Editor,
            Mod,
            DangerTier.Critical
        );
        M("obs:scene:read", "See the scenes, sources and sound inputs in OBS right now.", Mod);
        M(
            "obs:control:broadcast",
            "Start and stop the stream and recording, and send any OBS command.",
            Broadcaster,
            DangerTier.Critical
        );

        // VTube Studio (vtube-studio.md §5): the plugin token is minted by the in-VTS approval, never
        // typed into a form, so the write bundle stays plain (unlike obs:config:write).
        M("vts:config:read", "See the VTube Studio connection and what it offers.", Mod);
        M("vts:config:write", "Connect VTube Studio to the bot and replace its key.", Broadcaster);
        M("vts:control", "Trigger actions on the VTube Studio avatar.", Mod);

        // Webhooks / widgets / integrations / dashboard / community / setup / analytics
        M("webhooks:inbound:read", "See the links other services use to send events in.", Mod);
        M(
            "webhooks:inbound:write",
            "Create, change and delete links other services send events to.",
            Editor
        );
        M(
            "webhooks:outbound:read",
            "See where the bot sends events and whether they arrived.",
            Mod
        );
        M(
            "webhooks:outbound:write",
            "Create, change, test and delete places the bot sends events to.",
            Editor
        );
        M("egress:allowlist:read", "See which websites the channel's scripts may contact.", Mod);
        M(
            "egress:allowlist:write",
            "Change which websites the channel's scripts may contact.",
            Editor
        );
        MFloor(
            "widget:read",
            "See the overlays, widgets and templates, including the overlay link.",
            Mod,
            Vip
        );
        MFloor(
            "widget:write",
            "Create, change and delete widgets, and replace the overlay link.",
            Editor,
            Mod
        );
        MFloor(
            "widget:compile",
            "Build a widget from its code so it can go on screen.",
            Editor,
            Mod
        );
        MFloor("widget:version:read", "See the code of earlier versions of a widget.", Mod, Vip);
        MFloor("widget:rollback", "Put an older version of a widget back.", Editor, Mod);
        MFloor("widget:install", "Add a widget from the gallery to the channel.", Editor, Mod);
        M("integration:read", "See which outside services are connected.", Mod);
        M("integration:write", "Connect and disconnect services such as Spotify.", Editor);
        // The kill switch takes back every stored token of the channel at once: the broadcaster's call alone.
        M(
            "integration:revoke-all",
            "Cut off the bot's saved access to every connected service at once.",
            Broadcaster,
            DangerTier.Critical
        );
        M("community:read", "See the viewers, their profiles and community numbers.", Mod);
        // Managing a viewer's trust level is a per-viewer moderation-tier community write.
        M(
            "community:trust:write",
            "Move one viewer up or down a trust level in this channel.",
            Mod
        );
        MFloor("dashboard:read", "Open this channel's dashboard and see its overview.", Mod, Vip);
        // Dismissing an action-required inbox item is a mod-surface act on moderation signals (held
        // messages, dead tokens) — reversible bot-internal tooling, Moderator default (S-OWN22 T2).
        M("notifications:dismiss", "Clear items from the list of things that need action.", Mod);
        // Trust tuning (S-OWN23): reading the numbers is a moderator-level diagnostic, but CHANGING
        // them retunes who the bot trusts and who it auto-actions channel-wide — an owner-shaped
        // decision, so the manage floor is the broadcaster, not a moderator.
        M("trust:policy:read", "See the rules for who the bot trusts.", Mod);
        M(
            "trust:policy:manage",
            "Change the rules for who the bot trusts and acts against.",
            Broadcaster
        );
        // Twitch's own AutoMod levels are the platform's pre-publish hold — the only lever that stops a
        // message before chat sees it. Reading is moderator-level; raising or lowering what Twitch holds
        // for the whole channel is the broadcaster's call.
        M("moderation:automod:twitch:read", "See how strict Twitch AutoMod is set.", Mod);
        M(
            "moderation:automod:twitch:manage",
            "Change how strict Twitch AutoMod is for the channel.",
            Broadcaster
        );
        // Spam defence (spam-defense.md §6). Reading the detection log is a moderator's core review
        // work — it IS the review queue. Changing the weights retunes who the bot auto-actions
        // channel-wide and is where enforcement gets switched on at all, so like trust tuning the
        // manage floor is the broadcaster. Overturning a single verdict stays with moderators: it is
        // the correction path, and making it owner-only would leave mods watching false positives they
        // cannot fix.
        M("spam:policy:read", "See how the spam protection is set.", Mod);
        M(
            "spam:policy:manage",
            "Change the spam protection and what it may do on its own.",
            Broadcaster
        );

        // Ad scheduler: moderators may look at the policy and what it did; changing it decides when the
        // bot snoozes or starts ads on the channel, which costs the streamer money, so the floor is the broadcaster.
        M("ads:policy:read", "See the rules for automatic ads and what the bot did.", Mod);
        M("ads:policy:manage", "Change when the bot starts or delays ads on its own.", Broadcaster);
        M("spam:detections:read", "See the spam and follow bots the protection caught.", Mod);
        M(
            "spam:detections:manage",
            "Undo a wrong spam verdict or unblock wrongly blocked followers.",
            Mod
        );
        M(
            "spam:lockdown:read",
            "See whether the channel is locked down against a spam attack.",
            Mod
        );
        M("spam:lockdown:manage", "Start and end a lockdown during a spam attack.", LeadModerator);
        // Re-broadcasting a past alert to overlays is presentation-only (no currency/loyalty/reward
        // side effect), same moderator floor as the other widget/dashboard write actions.
        M("dashboard:replay", "Show a past alert on stream again.", Mod);
        // Building the kept recap of a past stream rewrites that stream's saved end credits: owner-shaped.
        M("dashboard:recap:build", "Build and save the summary of a past stream.", Broadcaster);
        M(
            "setup:write",
            "Change channel settings, remove the bot or delete the channel.",
            Broadcaster,
            grant: false
        );
        // Per-channel feature enablement (FeaturesController): read + toggle both default to Moderator —
        // reversible bot-internal tooling (S-MOD-PERMS).
        M("feature:read", "See which parts of the bot are on or off for this channel.", Mod);
        M("feature:write", "Switch features of the bot on or off.", Mod);
        M("analytics:read", "See the numbers about the channel and its streams.", Mod);
        M("analytics:viewer:read", "See the list of viewers and how active each one is.", Mod);

        // Economy (management)
        M("economy:config:read", "See how the channel's points are set up.", Mod);
        M("economy:config:write", "Change how the channel's points are set up.", Mod);
        M("economy:earning-rules:read", "See how viewers can earn points.", Mod);
        M("economy:earning-rules:write", "Create and change the ways viewers earn points.", Mod);
        M(
            "economy:earning-rules:delete",
            "Delete a rule, so that activity no longer gives viewers points.",
            Mod
        );
        M("economy:accounts:read", "See how many points each viewer has saved up.", Mod);
        M("economy:games:write", "Change and reset the odds and bets of the points games.", Mod);

        // Live games (live-games.md §5): starting/cancelling an overlay round is Moderator live-ops;
        // the per-game config (odds/bets/enable) is Moderator too (economy:games:write above).
        M("games:session:read", "See the game that runs on stream and past rounds.", Mod);
        M("games:session:start", "Start a game round on stream.", Mod);
        M("games:session:cancel", "Cancel a game round that is running.", Mod);
        M(
            "economy:catalog:create",
            "Put new things in the shop that viewers buy with points.",
            Mod
        );
        M("economy:catalog:update", "Edit a shop item, such as its name or its price.", Mod);
        M("economy:catalog:delete", "Delete items from the points shop.", Mod);
        M(
            "economy:catalog:refund",
            "Give a viewer their points back for a shop purchase.",
            LeadModerator
        );
        M("economy:catalog:purchases:read", "See what viewers bought in the shop.", Mod);
        M("economy:account:freeze", "Stop a viewer from spending or earning points.", Mod);
        M("economy:account:adjust", "Add or take away a viewer's points by hand.", Mod);
        M("economy:ledger:read", "See every change to a viewer's points.", Mod);
        M("economy:leaderboards:config:read", "See how the leaderboards are set up.", Mod);
        M(
            "economy:leaderboards:config:write",
            "Create leaderboards and choose what each one ranks.",
            Mod
        );
        M(
            "economy:leaderboards:config:delete",
            "Delete a leaderboard, so viewers no longer see that ranking.",
            Mod
        );
        // Jar update/delete affects every member channel's shared pool, not just the caller's own — the
        // service also enforces owner-only regardless of floor, matching the catalog/leaderboard-config
        // CRUD floor above rather than the jar's own create/invite/contribute actions (community plane).
        M("economy:jars:update", "Change a shared savings jar.", Mod);
        M("economy:jars:delete", "Delete a shared savings jar.", Mod);

        // Billing (owner-level control — reads included; mods/editors never see or touch billing)
        M("billing:read", "See the plan, usage, limits and invoices.", Broadcaster);
        M(
            "billing:manage",
            "Buy, change or cancel the paid plan and open the payment page.",
            Broadcaster
        );

        // Federation opt-ins (cross-instance sharing — default-deny, LeadModerator gated)
        M(
            "federation:optin:read",
            "See what this channel shares with other bot servers.",
            LeadModerator
        );
        M(
            "federation:optin:write",
            "Start or change sharing with other bot servers.",
            LeadModerator
        );
        M("federation:optin:delete", "Stop sharing with other bot servers.", LeadModerator);

        // Rewards — reading the reward list defaults to Moderator, floor Vip (non-destructive). Managing rewards
        // is Editor, as on Twitch, where a channel editor manages channel point rewards. Syncing stays owner-level.
        MFloor(
            "reward:read",
            "See the channel point rewards, redemptions and reward timers.",
            Mod,
            Vip
        );
        M("reward:manage", "Create, change and delete rewards, and control their timers.", Editor);
        M(
            "reward:sync",
            "Copy rewards to and from Twitch, or create one there again.",
            Broadcaster
        );
        M("reward:redemption:fulfill", "Mark a redeemed reward as done.", Mod);
        M("reward:redemption:refund", "Cancel a redeemed reward and give the points back.", Mod);

        // Quotes (quotes.md §5) — reading + curating (add/edit, including a `!quote` reply) are VIP and up out
        // of the box. Deleting is low-but-real data loss, so quotes:delete stays Moderator with a Moderator
        // FLOOR — it can never be lowered to VIP. The DELETE route carries quotes:delete; POST/PUT carry
        // quotes:write.
        M("quotes:read", "Read the saved quotes, or draw a random one.", Vip);
        M("quotes:write", "Create new quotes and fix existing ones.", Vip);
        M("quotes:delete", "Delete a saved quote for good.", Mod);

        // Pick-lists (the generic {list.pick.<name>} primitive) — mirrors Quotes: reading + curating
        // (create/edit) DEFAULT to Moderator but the broadcaster MAY lower them to Vip (floor Vip) so a trusted
        // VIP can help build lists; deleting is low-but-real data loss, so picklists:delete stays Moderator with
        // a Moderator floor. The DELETE route carries picklists:delete; POST/PUT carry picklists:write.
        MFloor("picklists:read", "See the lists of random replies and try a pick.", Mod, Vip);
        MFloor("picklists:write", "Create and change lists of random replies.", Mod, Vip);
        M("picklists:delete", "Delete a list of random replies.", Mod);

        // Giveaways (giveaways.md §6) — running a giveaway (open/close/draw/redraw) is live-ops work, so
        // read + write sit at Moderator. The code pools hold VALUABLE SECRETS (game keys), so both
        // giveaways:codes keys are Broadcaster with a Broadcaster floor: no role below the owner gets them.
        M("giveaways:read", "See giveaways, who entered and who won.", Mod);
        M("giveaways:write", "Set up, open, close and draw giveaways.", Mod);
        M("giveaways:codes:read", "See the prize codes, such as game keys.", Broadcaster);
        M(
            "giveaways:codes:write",
            "Add and delete the prize codes, such as game keys.",
            Broadcaster
        );

        // Custom data sources (custom-events.md §5) — the pipeline-facing external data feeds (HypeRate,
        // Pulsoid, webhooks). Read + write (create/update/delete/test) both default to Moderator — bot-internal
        // tooling, reversible (S-MOD-PERMS).
        M("customdata:read", "See the outside data feeds, such as a heart rate sensor.", Mod);
        M("customdata:write", "Create, change, test and delete outside data feeds.", Mod);

        // Per-viewer data store (per-viewer-data.md §5) — a viewer's custom key/values (death counters,
        // quest flags). Browsing and hand-editing what pipelines wrote both default to Moderator (S-MOD-PERMS).
        M("viewerdata:read", "See the counters and notes the bot keeps for each viewer.", Mod);
        M("viewerdata:write", "Change or delete the counters the bot keeps for a viewer.", Mod);

        // Engagement triggers (engagement.md §5) — auto-greet/loyalty config. Read at Moderator, toggling
        // the triggers (write) both default to Moderator (S-MOD-PERMS).
        M("engagement:read", "See how the bot greets viewers and rewards loyalty.", Mod);
        M("engagement:write", "Change how the bot greets viewers and rewards loyalty.", Mod);

        // Media share (media-share.md §5) — the viewer clip/video queue. Reading + moderating the queue
        // (approve/reject/skip/reorder/player) is Moderator work; changing the config (enable/cost/caps) also
        // defaults to Moderator now (S-MOD-PERMS) — reversible bot-internal tooling.
        M("media:read", "See the videos viewers sent in, the player and its settings.", Mod);
        M(
            "media:moderate",
            "Approve, reject, skip, reorder and play videos viewers sent in, and control the player.",
            Mod
        );
        M("media:write", "Change the price, limits and rules for sending in videos.", Mod);

        // Supporter events (supporter-events.md §5) — monetization ingest (tips/memberships/merch/charity).
        // Reading connections + recorded events is Moderator work; connecting a payout/identity-bearing money
        // source is Broadcaster-only, Critical, and NOT permit-delegable.
        M("supporters:read", "See connected tip and membership services and what came in.", Mod);
        M(
            "supporters:config:write",
            "Connect and remove tip and membership services.",
            Broadcaster,
            DangerTier.Critical,
            grant: false
        );

        // Sound clips (sound-system.md §5) — audio clip library for pipeline SendSound actions. Read
        // (including preview playback, non-mutating) DEFAULTS to Moderator, floor Vip (broadcaster may open it
        // to a VIP); write (upload/update/delete) defaults to Moderator (S-MOD-PERMS).
        MFloor("sounds:read", "See and listen to the sound clips and the sound mix.", Mod, Vip);
        M("sounds:write", "Upload, change and delete sound clips, and change the sound mix.", Mod);

        // ── Community plane (Default = Floor = Everyone(0), Tier = Low, Grant = true) ──
        void C(string key, string description) =>
            s.Add(
                new(key, Everyone, Everyone, DangerTier.Low, true, AuthPlane.Community, description)
            );

        // music:request:submit is the umbrella "may request a song at all" gate of the dashboard endpoint. The
        // per-service keys below decide the rest: Spotify is safe by default (Everyone), YouTube is opt-in
        // (Broadcaster by default, floor Everyone, so the channel raises its reach to Mods, Subs or Everyone).
        C("music:request:submit", "Add a song to the queue from the song request page.");
        // Neither can be permitted to one person: see LevelOnlyKeys.
        s.Add(
            new(
                SpotifyRequestKey,
                Everyone,
                Everyone,
                DangerTier.Low,
                false,
                AuthPlane.Community,
                "Request songs that play through Spotify."
            )
        );
        s.Add(
            new(
                YouTubeRequestKey,
                Broadcaster,
                Everyone,
                DangerTier.Low,
                false,
                AuthPlane.Community,
                "Request songs that play through YouTube."
            )
        );
        // Reading the queue and the now-playing track: the public song-request page, the music widget and
        // every signed-in viewer read it (music-sr.md §5.1 community / Everyone). A broadcaster may raise it.
        C("music:queue:read", "See the song that plays now and the songs waiting.");
        C("moderation:report:file", "Report another viewer to the moderators.");
        C("economy:catalog:read", "Browse the points shop.");
        C("economy:catalog:purchase", "Buy items in the points shop with their own points.");
        C("economy:games:read", "See which points games can be played.");
        C("economy:games:play", "Bet their own points in the points games.");
        C("economy:games:history:read", "See their own past game results.");
        C("economy:jars:read", "See the shared savings jars.");
        C("economy:jars:create", "Start a new shared savings jar.");
        C("economy:jars:membership:accept", "Accept an invite to join a savings jar.");
        C("economy:jars:membership:revoke", "Leave a savings jar or remove a member from it.");
        C("economy:jars:invite", "Invite others to a savings jar.");
        C("economy:jars:contribute", "Put their own points into a savings jar.");
        C("economy:jars:withdraw", "Take saved points back out of a shared savings jar.");
        C("economy:jars:history:read", "See who put in and took out points of a jar.");
        C("economy:leaderboards:read", "See who has the most, ranked from first place down.");
        C("economy:leaderboards:opt-in", "Show their own name on the leaderboards.");
        C("economy:leaderboards:opt-out", "Hide their own name from the leaderboards.");
        // Reading ANOTHER member's wallet is a Moderator action (community plane, "self-or-Gate-2" per economy.md
        // §5): a participant reads their OWN wallet via the self-bound GET /accounts/me (Everyone), so the keyed
        // GET /accounts/{viewerUserId} route floors at Moderator. Seeding it at Everyone leaked every viewer's
        // balance to every other viewer.
        s.Add(
            new(
                "economy:account:read",
                Mod,
                Mod,
                DangerTier.Low,
                true,
                AuthPlane.Community,
                "See the point balance of another viewer."
            )
        );
        C("economy:consent:read", "See whether they agreed to play with points.");
        C("economy:consent:write", "Agree to play points games.");
        C("economy:consent:revoke", "Withdraw their agreement to play points games.");
        C("economy:transfer:write", "Give some of their own points to another viewer.");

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
                AuthPlane.Community,
                "Style their chat messages so they look special on the chat overlay."
            )
        );
        s.Add(
            new(
                ChatDecorationCapabilities.PreviewLinks,
                Subscriber,
                Everyone,
                DangerTier.Low,
                true,
                AuthPlane.Community,
                "Show a preview card for the links they post in chat."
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
                AuthPlane.Community,
                "Use fill-in words in rewards and commands, such as their own name."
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
                "Post clickable links to sites that are not on the channel's safe list."
            )
        );

        // Viewer chat (chat-client.md §9a): any signed-in viewer reads live chat and sends in their OWN voice. The
        // owner switches it off by raising the key with a ChannelActionOverride.
        C("chat:viewer:read", "Read the live chat and viewer profiles when signed in.");
        C("chat:viewer:send", "Send chat messages under their own name from the website.");

        return s;
    }

    private readonly record struct ActionSeed(
        string Key,
        int DefaultLevel,
        int FloorLevel,
        DangerTier Tier,
        bool Grant,
        AuthPlane Plane,
        string Description
    );
}
