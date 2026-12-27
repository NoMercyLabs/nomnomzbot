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

using System.Collections.Concurrent;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Domain.Platform.Interfaces;

/// <summary>
/// Registry for active channels the bot is connected to.
/// Provides fast in-memory access to channel state without hitting the database.
/// </summary>
public interface IChannelRegistry
{
    // broadcasterId is the tenant (channel) Guid; twitchChannelId is the Twitch string id used for
    // Helix/IRC; channelName is the channel login name.
    Task<ChannelContext> GetOrCreateAsync(
        Guid broadcasterId,
        string twitchChannelId,
        string channelName,
        CancellationToken ct = default
    );
    ChannelContext? Get(Guid broadcasterId);

    /// <summary>
    /// Reloads the command cache for an already-registered channel.
    /// Call after any Create/Update/Delete/Toggle on a command so the
    /// in-process handler picks up the change without a restart.
    /// No-ops if the channel is not yet in the registry.
    /// </summary>
    Task InvalidateCommandsAsync(Guid broadcasterId, CancellationToken ct = default);

    /// <summary>
    /// Reloads the built-in command toggle cache for an already-registered channel. Call after a builtin's
    /// per-channel enable/disable state changes so the in-process chat handler picks up the change without a
    /// restart. No-ops if the channel is not yet in the registry.
    /// </summary>
    Task InvalidateBuiltinsAsync(Guid broadcasterId, CancellationToken ct = default);

    /// <summary>
    /// Reloads the cached channel-wide settings (currently the personality tone) for an already-registered
    /// channel. Call after a settings change so the in-process chat handler picks it up without a restart.
    /// No-ops if the channel is not yet in the registry.
    /// </summary>
    Task InvalidateSettingsAsync(Guid broadcasterId, CancellationToken ct = default);

    /// <summary>
    /// Reloads the keyword chat-trigger cache for an already-registered channel. Call after any
    /// Create/Update/Delete/Toggle on a chat trigger so the in-process chat handler picks up the change
    /// without a restart. No-ops if the channel is not yet in the registry.
    /// </summary>
    Task InvalidateChatTriggersAsync(Guid broadcasterId, CancellationToken ct = default);

    /// <summary>
    /// Reloads the bot-side moderation-standing map (J.12) for an already-registered channel. Call after
    /// any standing set/clear so enforcement changes apply without a restart. No-ops if the channel is
    /// not yet in the registry.
    /// </summary>
    Task InvalidateModerationStandingsAsync(Guid broadcasterId, CancellationToken ct = default);

    /// <summary>
    /// Reloads the soundboard trigger-word cache for an already-registered channel. Call after any
    /// upload/update/delete of a sound clip so a changed trigger word / cooldown / permission floor / enabled
    /// state applies to chat without a restart. No-ops if the channel is not yet in the registry.
    /// </summary>
    Task InvalidateSoundTriggersAsync(Guid broadcasterId, CancellationToken ct = default);

    Task RemoveAsync(Guid broadcasterId, CancellationToken ct = default);
    IReadOnlyCollection<ChannelContext> GetAll();
    IReadOnlyCollection<ChannelContext> GetLiveChannels();
    int Count { get; }

    /// <summary>
    /// Registers that <paramref name="connectionId"/> currently wants fresh music/now-playing data for
    /// this channel — a connected dashboard music panel, overlay now-playing widget, or Stream Deck/
    /// Automation API client. No-ops if the channel is not yet registered (nothing to poll for yet).
    /// Call again on reconnect; a connection id already present is a safe no-op.
    /// </summary>
    void TouchMusicDemand(Guid broadcasterId, string connectionId);

    /// <summary>
    /// Withdraws one connection's music-demand registration (call on disconnect). No-ops if the channel
    /// or connection id is not present. <see cref="ChannelContext.HasMusicDemand"/> only goes false once
    /// every registered connection for that channel has been released.
    /// </summary>
    void ReleaseMusicDemand(Guid broadcasterId, string connectionId);
}

/// <summary>
/// Full in-memory state object for a channel the bot is connected to.
/// </summary>
public class ChannelContext
{
    // Tenant (channel) Guid — the registry key. The Twitch string id is carried separately for transport.
    public required Guid BroadcasterId { get; init; }
    public required string TwitchChannelId { get; init; }

    /// <summary>
    /// The channel whose commands and settings this context runs (PRODUCT-ALIGNMENT D1: config is shared
    /// across platforms). A YouTube or Kick presence row points at the streamer's main channel.
    /// </summary>
    public Guid ConfigBroadcasterId
    {
        get => _configBroadcasterId == Guid.Empty ? BroadcasterId : _configBroadcasterId;
        set => _configBroadcasterId = value;
    }

    private Guid _configBroadcasterId;

    /// <summary>
    /// The name and Twitch id of the <see cref="ConfigBroadcasterId"/> channel. This channel's own values
    /// until the registry has loaded them.
    /// </summary>
    public MainChannelIdentity Main
    {
        get => _main ?? new(ChannelName, TwitchChannelId);
        set => _main = value;
    }

    private MainChannelIdentity? _main;

    // The Twitch login. A streamer can rename while the bot runs.
    public required string ChannelName { get; set; }

    /// <summary>The streamer's name with its own capitals; null while it is not known.</summary>
    public string? DisplayName { get; set; }

    /// <summary>
    /// The channel's built-in-command personality tone (<see cref="PersonalityTone"/>), loaded from
    /// <c>Channel.Personality</c>. Read on the chat hot path to phrase built-in responses; defaults to
    /// <see cref="PersonalityTone.Informative"/> until the registry loads the channel's setting.
    /// </summary>
    public string Personality { get; set; } = PersonalityTone.Informative;

    /// <summary>
    /// The prefix that marks a chat message as a command (<c>Channel.CommandPrefix</c>, e.g. <c>!</c>). Read on
    /// the chat hot path to decide whether a message is a command; defaults to <c>!</c> until the registry
    /// loads the channel's setting. Refresh via <see cref="IChannelRegistry.InvalidateSettingsAsync"/>.
    /// </summary>
    public string CommandPrefix { get; set; } = "!";

    /// <summary>
    /// <c>Channel.KeepActiveWhileOffline</c>: when false (the default), a viewer's chat command does nothing
    /// while <see cref="IsLive"/> is false. Refresh via <see cref="IChannelRegistry.InvalidateSettingsAsync"/>.
    /// Stays true (commands answer as before) until the registry has loaded the channel's own setting, so a
    /// context that is still loading never silences the bot.
    /// </summary>
    public bool KeepActiveWhileOffline { get; set; } = true;

    /// <summary><c>Channel.ViewerCasualFrom</c>: the message count from which a viewer reads as casual.</summary>
    public int ViewerCasualFrom { get; set; } = ViewerActivitySteps.DefaultCasualFrom;

    /// <summary><c>Channel.ViewerRegularFrom</c>: the message count from which a viewer reads as regular.</summary>
    public int ViewerRegularFrom { get; set; } = ViewerActivitySteps.DefaultRegularFrom;

    /// <summary><c>Channel.ViewerVeteranFrom</c>: the message count from which a viewer reads as a veteran.</summary>
    public int ViewerVeteranFrom { get; set; } = ViewerActivitySteps.DefaultVeteranFrom;

    /// <summary>
    /// The channel owner's IANA/Windows timezone id (<c>User.Timezone</c>, set in the setup wizard /
    /// Settings → Bot basics), or null when unset. Read by <c>TemplateResolver</c> to render
    /// <c>{time}</c>/<c>{date}</c> in the streamer's local time instead of UTC; refresh via
    /// <see cref="IChannelRegistry.InvalidateSettingsAsync"/>.
    /// </summary>
    public string? Timezone { get; set; }

    /// <summary>
    /// The channel language (<c>Channel.Language</c>, e.g. <c>nl</c> or <c>en</c>), or null when unset. Read by
    /// <c>TemplateResolver</c> for month and day names in <c>{date:…}</c> expressions.
    /// </summary>
    public string? Language { get; set; }

    /// <summary>
    /// Per-channel built-in reply overrides, one per reply slot (commands-pipelines.md §11): key =
    /// <see cref="BuiltinReplyKey"/> of the reply group and slot, value = the channel's template parsed from
    /// <c>ChannelBuiltinCommand.OverridesJson</c>. Absence = no override (the slot keeps its default). Populated
    /// by <c>ChannelRegistry</c> alongside the builtin toggles.
    /// </summary>
    public ConcurrentDictionary<string, string> BuiltinReplyOverrides { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The <see cref="BuiltinReplyOverrides"/> key for one reply slot.</summary>
    public static string BuiltinReplyKey(string replyGroup, string slot) => replyGroup + "|" + slot;

    /// <summary>
    /// True while the bot is out of the channel. <see cref="IChannelRegistry.GetLiveChannels"/> skips such a
    /// channel; refresh via <see cref="IChannelRegistry.InvalidateSettingsAsync"/>.
    /// </summary>
    public bool HasLeft { get; set; }

    public bool IsLive { get; set; }
    public string? CurrentStreamId { get; set; }
    public string? CurrentTitle { get; set; }
    public string? CurrentGame { get; set; }
    public DateTimeOffset? WentLiveAt { get; set; }

    /// <summary>The go-live moment of the stream that just ended, kept so a late offline signal can still measure it.</summary>
    public DateTimeOffset? LastStreamStartedAt { get; set; }

    /// <summary>
    /// Connection ids currently wanting fresh music/now-playing data for this channel (a connected
    /// dashboard music panel, overlay now-playing widget, or Stream Deck/Automation API client).
    /// Populated via <see cref="IChannelRegistry.TouchMusicDemand"/>/<see cref="IChannelRegistry.ReleaseMusicDemand"/>.
    /// </summary>
    public ConcurrentDictionary<string, byte> MusicDemandConnections { get; } = new();

    /// <summary>Whether anyone is currently watching this channel's music state closely enough to need a
    /// fast poll cadence — see <see cref="MusicDemandConnections"/>.</summary>
    public bool HasMusicDemand => !MusicDemandConnections.IsEmpty;

    // Live concurrent viewer count from Helix Get Streams, kept fresh by StreamStatusPollingService (0 when offline).
    // The dashboard reads this so a live channel's viewer count is present from startup, without a per-request Helix call.
    public int ViewerCount { get; set; }

    // Per-channel in-memory command cache: key = command name (lowercase)
    public ConcurrentDictionary<string, CachedCommand> Commands { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Per-channel keyword chat-trigger cache (enabled triggers only), keyed by trigger id — matched
    /// against every ordinary (non-command) chat line on the hot path. Populated by <c>ChannelRegistry</c>;
    /// refresh via <see cref="IChannelRegistry.InvalidateChatTriggersAsync"/>.
    /// </summary>
    public ConcurrentDictionary<Guid, CachedChatTrigger> ChatTriggers { get; } = new();

    /// <summary>
    /// Per-channel soundboard trigger cache (enabled clips that carry a trigger word only), keyed by the
    /// lower-cased trigger word — matched against every ordinary (non-command) chat line as a bare, prefix-less,
    /// whole-message word. Populated by <c>ChannelRegistry</c>; refresh via
    /// <see cref="IChannelRegistry.InvalidateSoundTriggersAsync"/>.
    /// </summary>
    public ConcurrentDictionary<string, CachedSoundTrigger> SoundTriggers { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The channel's OPEN bot-run chat poll, or null — the hot path checks this before treating a bare
    /// number as a vote. Set by the poll service on open/close and loaded at registration.
    /// </summary>
    public CachedChatPoll? ActiveChatPoll { get; set; }

    /// <summary>
    /// Bot-side moderation standings (J.12): key <c>"{provider}:{userId}"</c> → muted | shadowbanned |
    /// blacklisted; absence = normal. Read on every chat event by the publishers (blacklist drop) and
    /// the feature handlers (mute/shadowban) — never a per-message DB read. Populated by
    /// <c>ChannelRegistry</c>; refresh via <see cref="IChannelRegistry.InvalidateModerationStandingsAsync"/>.
    /// </summary>
    public ConcurrentDictionary<string, string> ModerationStandings { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The user's bot-side standing (muted/shadowbanned/blacklisted), or null when normal.</summary>
    public string? ModerationStandingFor(string provider, string userId) =>
        ModerationStandings.GetValueOrDefault($"{provider}:{userId}");

    /// <summary>
    /// Per-channel builtin-toggle cache: keys are the builtin's bare catalog key (lowercase, no leading "!"
    /// — the same form the builtin catalog and <c>ChatMessageHandler</c>'s parsed command name use) for every
    /// builtin explicitly disabled for this channel. Absence = enabled (the catalog default), mirroring
    /// <c>IBuiltinCommandService</c>'s "absent row = enabled" semantics.
    /// </summary>
    public ConcurrentDictionary<string, byte> DisabledBuiltins { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Per-channel "speak with TTS" toggle for built-ins that support it (S-OBS-12, e.g. <c>!quote</c>):
    /// keys are the builtin's bare catalog key (lowercase, no leading "!") for every builtin whose
    /// <c>ChannelBuiltinCommand.OverridesJson</c> carries <c>{ "speakWithTts": true }</c>. Absence = off (the
    /// default) — the built-in posts to chat only, mirroring <see cref="DisabledBuiltins"/>'s presence-flag
    /// shape. Populated by <c>ChannelRegistry</c> alongside the builtin toggles.
    /// </summary>
    public ConcurrentDictionary<string, byte> BuiltinTtsEnabled { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The channel's own cooldown (seconds) per built-in, keyed by the bare catalog key. Absence = the
    /// built-in's catalog cooldown. Populated by <c>ChannelRegistry</c> from <c>OverridesJson.cooldownSeconds</c>.
    /// </summary>
    public ConcurrentDictionary<string, int> BuiltinCooldownOverrides { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The channel's own per-user cooldown (seconds) per built-in, keyed by the bare catalog key. Absence = the
    /// built-in's catalog per-user cooldown. Populated from <c>OverridesJson.userCooldownSeconds</c>.
    /// </summary>
    public ConcurrentDictionary<string, int> BuiltinUserCooldownOverrides { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The channel's own permission floor (unified-ladder value) per built-in, keyed by the bare catalog key.
    /// Absence = the built-in's catalog floor. Populated by <c>ChannelRegistry</c> from
    /// <c>OverridesJson.minPermissionLevel</c>; the write path never stores a value below the catalog floor.
    /// </summary>
    public ConcurrentDictionary<string, int> BuiltinMinPermissionOverrides { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The cooldown this channel applies to a built-in: its own when set, else <paramref name="catalogDefault"/>.</summary>
    public int BuiltinCooldownSeconds(string builtinKey, int catalogDefault) =>
        BuiltinCooldownOverrides.TryGetValue(builtinKey, out int own) ? own : catalogDefault;

    /// <summary>The per-user cooldown this channel applies to a built-in: its own when set, else <paramref name="catalogDefault"/>.</summary>
    public int BuiltinUserCooldownSeconds(string builtinKey, int catalogDefault) =>
        BuiltinUserCooldownOverrides.TryGetValue(builtinKey, out int own) ? own : catalogDefault;

    /// <summary>
    /// The permission floor this channel applies to a built-in: its own when set, else
    /// <paramref name="catalogDefault"/>. Never below the catalog floor, even for a hand-edited blob.
    /// </summary>
    public int BuiltinMinPermissionLevel(string builtinKey, int catalogDefault) =>
        BuiltinMinPermissionOverrides.TryGetValue(builtinKey, out int own) switch
        {
            true => Math.Max(own, catalogDefault),
            false => catalogDefault,
        };

    // Per-channel active pipelines: key = executionId
    public ConcurrentDictionary<string, CancellationTokenSource> ActivePipelines { get; } = new();

    // Cooldown tracking: key = "commandName:userId" or "commandName:global"
    public ConcurrentDictionary<string, DateTimeOffset> Cooldowns { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    // Track last shoutout sent to each user: key = userId, value = DateTimeOffset
    public ConcurrentDictionary<string, DateTimeOffset> LastShoutoutPerUser { get; } = new();
    public ConcurrentDictionary<
        string,
        DateTimeOffset
    > LastManualShoutoutAnnouncementPerUser { get; } = new();
    public DateTimeOffset? LastGlobalShoutout { get; set; }

    // Session chatters seen since bot joined, keyed by their platform user id
    public ConcurrentDictionary<string, SessionChatter> SessionChatters { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Viewers whose stored chat was already looked up in this process (key = "provider:userId"), so the
    /// "first message ever" check reads the database at most once per viewer, never per message.
    /// When the set reaches its size limit it is cleared, so viewers already looked up are checked
    /// again on their next message; their stored chat then keeps the event from firing twice.
    /// </summary>
    public ConcurrentDictionary<string, byte> FirstChatChecked { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Messages received since the bot joined. Used by TimerService for MinChatActivity checks.</summary>
    public long MessageCount { get; set; }

    /// <summary>Commands successfully executed since the bot joined this session.</summary>
    public long CommandsUsed { get; set; }

    // Stamped by ChannelRegistry via the injected TimeProvider (single clock,
    // platform-conventions §3.11) — this context object does not self-stamp time.
    public DateTimeOffset LoadedAt { get; init; }
    public DateTimeOffset LastActivityAt { get; set; }

    // Lock for compound operations
    private readonly object _lock = new();
    public object Lock => _lock;
}

/// <summary>The open chat poll's hot-path shape: enough to turn "2" into a vote without a DB read.</summary>
public class CachedChatPoll
{
    public required Guid Id { get; init; }
    public required int OptionCount { get; init; }
}

/// <summary>
/// Cached representation of a keyword chat trigger, hot-path ready: for <c>regex</c> triggers the
/// pattern is pre-compiled ONCE at load with a hard match timeout (a malicious pattern can burn at most
/// that long per message); an invalid regex never enters the cache.
/// </summary>
public class CachedChatTrigger
{
    public required Guid Id { get; init; }
    public required string Pattern { get; init; }

    /// <summary>When the trigger was made: of two matches with equally long patterns the older one answers.</summary>
    public DateTime CreatedAt { get; init; }

    /// <summary>contains | exact | starts_with | regex.</summary>
    public required string MatchType { get; init; }

    public required bool CaseSensitive { get; init; }
    public string? Response { get; init; }

    /// <summary>Where <see cref="Response"/> goes; null = the platform chat as plain text.</summary>
    public ReplyDelivery? ReplyDelivery { get; init; }

    public string? PipelineGraphJson { get; init; }

    /// <summary>
    /// The bound <c>Pipeline</c> row's id, when set. Required so <see cref="PipelineGraphJson"/> is
    /// dispatched through <c>PipelineEngine</c>'s tree walker (block-kind steps — <c>if</c>/<c>switch</c>/
    /// <c>loop</c>/<c>random_branch</c>/<c>try</c>/<c>detached_step</c>) instead of silently falling back
    /// to its flat-only JSON path, which has no block-kind handling at all.
    /// </summary>
    public Guid? PipelineId { get; init; }

    /// <summary>
    /// A command or action the trigger runs directly through the command invoker; null for a pipeline or
    /// template trigger (those keep <see cref="PipelineGraphJson"/> / <see cref="Response"/>).
    /// </summary>
    public BindingTarget? Target { get; init; }

    public required int CooldownSeconds { get; init; }
    public required int MinPermissionLevel { get; init; }

    /// <summary>Set only for <c>regex</c> triggers (compiled, bounded by a match timeout).</summary>
    public System.Text.RegularExpressions.Regex? CompiledRegex { get; init; }
}

/// <summary>
/// Hot-path shape of a soundboard chat trigger: a clip that plays when a chat line equals its bare, prefix-less
/// <see cref="TriggerWord"/> (case-insensitive whole-message match), gated by a per-clip cooldown and a
/// community-standing floor. Only enabled clips that carry a trigger word enter the cache.
/// </summary>
public class CachedSoundTrigger
{
    public required Guid ClipId { get; init; }
    public required string TriggerWord { get; init; }
    public required int CooldownSeconds { get; init; }
    public required int MinPermissionLevel { get; init; }
}

/// <summary>
/// Cached representation of a command loaded from the database.
/// </summary>
public class CachedCommand
{
    public required string Name { get; init; }

    /// <summary>Template responses (round-robin). Empty for pipeline/code tier commands.</summary>
    public required string[] TemplateResponses { get; init; }

    public bool SpeakWithTts { get; init; }

    /// <summary>Where a template reply goes; null = the platform chat as plain text (the default).</summary>
    public ReplyDelivery? ReplyDelivery { get; init; }

    /// <summary>The kind of the reply (<c>BotReplyKinds</c>): need_to_know or fun.</summary>
    public string ReplyKind { get; init; } = BotReplyKinds.NeedToKnow;

    public required int GlobalCooldown { get; init; }
    public required int UserCooldown { get; init; }

    /// <summary>Minimum permission level integer (0=everyone, 4=moderator, 5=broadcaster).</summary>
    public required int MinPermissionLevel { get; init; }

    /// <summary>template | pipeline | code</summary>
    public required string Tier { get; init; }

    /// <summary>
    /// Resolved pipeline graph-cache JSON — from the bound Pipeline entity.
    /// Null for template-tier commands.
    /// </summary>
    public string? PipelineGraphJson { get; init; }

    /// <summary>
    /// The bound <c>Pipeline</c> row's id, when set. Required so <see cref="PipelineGraphJson"/> is
    /// dispatched through <c>PipelineEngine</c>'s tree walker (block-kind steps — <c>if</c>/<c>switch</c>/
    /// <c>loop</c>/<c>random_branch</c>/<c>try</c>/<c>detached_step</c>) instead of silently falling back
    /// to its flat-only JSON path, which has no block-kind handling at all.
    /// </summary>
    public Guid? PipelineId { get; init; }

    /// <summary>The bound pipeline's name, shown on the chat line of a run; null when no enabled pipeline is bound.</summary>
    public string? PipelineName { get; init; }

    /// <summary>The code script a <c>code</c>-tier command runs directly (no pipeline in between); null otherwise.</summary>
    public Guid? CodeScriptId { get; init; }

    /// <summary>
    /// A command or action this command runs directly through the command invoker; null for a template, pipeline
    /// or code command (those keep their own path).
    /// </summary>
    public BindingTarget? Target { get; init; }

    public string[] Aliases { get; init; } = [];

    /// <summary>How the prefix is resolved: Default (channel prefix) | Custom | None.</summary>
    public string PrefixMode { get; init; } = "Default";

    /// <summary>Custom prefix character(s) when <see cref="PrefixMode"/> is Custom.</summary>
    public string? CustomPrefix { get; init; }

    /// <summary>How the trigger input is matched: StartsWith | Exact | Contains | Regex.</summary>
    public string MatchMode { get; init; } = "StartsWith";

    /// <summary>Set only for a <see cref="MatchMode"/> of Regex (compiled, bounded by a match timeout).</summary>
    public System.Text.RegularExpressions.Regex? CompiledRegex { get; init; }
}
