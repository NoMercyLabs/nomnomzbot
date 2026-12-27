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

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.Identity.Entities;

public class Channel : SoftDeletableEntity, IBindingTargetHolder
{
    // Surrogate UUIDv7 PK (schema §1.1, A.2) = the tenant id used in every BroadcasterId + RLS.
    // Generated app-side; never DB-default; never sent to Twitch.
    public Guid Id { get; set; } = MonotonicGuid.Create();

    // The streamer this channel belongs to. One owner has one channel per platform presence (schema A.2).
    public Guid OwnerUserId { get; set; }

    // External Twitch channel/broadcaster id — first-class indexed attribute (schema A.2), NOT the key.
    // Nullable projection (platform-identity §1): filled iff Provider=twitch; a YouTube/Kick channel uses
    // ExternalChannelId instead. Every Helix call's broadcaster_id resolves to this from the tenant Guid.
    [MaxLength(50)]
    public string? TwitchChannelId { get; set; }

    // Streaming platform this channel lives on ([VC:enum] AuthEnums.Platform, platform-identity §1). Backfilled
    // 'twitch'; a YouTube/Kick presence is a separate Channel row (tenant) under the same owner.
    [MaxLength(20)]
    public string Provider { get; set; } = AuthEnums.Platform.Twitch;

    // The platform's own channel/broadcaster id — equals TwitchChannelId for a Twitch channel. The stable
    // cross-platform key: (Provider, ExternalChannelId) uniquely identifies a channel on any platform.
    [MaxLength(100)]
    public string ExternalChannelId { get; set; } = "";

    [MaxLength(25)]
    public string Name { get; set; } = null!;

    // Lower-cased Name for case-insensitive lookup (IRC keys by login name, schema A.2).
    [MaxLength(25)]
    public string NameNormalized { get; set; } = null!;

    // Tenant lifecycle ([VC:enum], schema A.2).
    [MaxLength(20)]
    public string Status { get; set; } = AuthEnums.ChannelStatus.Active;

    public DateTime? SuspendedAt { get; set; }

    [MaxLength(500)]
    public string? SuspendedReason { get; set; }

    // Deployment profile this tenant runs under ([VC:enum], schema A.2).
    [MaxLength(20)]
    public string DeploymentMode { get; set; } = AuthEnums.DeploymentMode.Saas;

    // Resolved billing tier key (cross-ref monetization.md); the entitlement source for gated features.
    [MaxLength(20)]
    public string BillingTierKey { get; set; } = "free";

    public bool Enabled { get; set; } = true;

    /// <summary>The longest shoutout text a channel can save; the column is this wide.</summary>
    public const int ShoutoutTemplateMaxLength = 450;

    [MaxLength(ShoutoutTemplateMaxLength)]
    [TemplatedUserContent]
    public string? ShoutoutTemplate { get; set; }

    /// <summary>The pipeline a shoutout runs instead of posting <see cref="ShoutoutTemplate"/> (the target kind pipeline).</summary>
    public Guid? ShoutoutPipelineId { get; set; }

    /// <summary>What a shoutout from this channel runs instead of its text. Existing rows read as the pipeline kind with no pipeline, so they keep posting their text.</summary>
    public BindingTargetKind TargetKind { get; set; } = BindingTargetKind.Pipeline;

    /// <inheritdoc cref="IBindingTargetHolder.TargetCommandId"/>
    public Guid? TargetCommandId { get; set; }

    /// <inheritdoc cref="IBindingTargetHolder.TargetActionType"/>
    [MaxLength(100)]
    public string? TargetActionType { get; set; }

    /// <inheritdoc cref="IBindingTargetHolder.TargetActionParamsJson"/>
    public string? TargetActionParamsJson { get; set; }

    Guid? IBindingTargetHolder.LegacyPipelineId
    {
        get => ShoutoutPipelineId;
        set => ShoutoutPipelineId = value;
    }

    public DateTime? LastShoutout { get; set; }

    public int ShoutoutInterval { get; set; } = 10;

    [MaxLength(100)]
    public string? UsernamePronunciation { get; set; }

    /// <summary>
    /// The channel's built-in-command voice ([VC:enum] <see cref="PersonalityTone"/>). Every built-in that
    /// has a response renders a tone-appropriate, varied template from the tone catalog. Defaults to
    /// <see cref="PersonalityTone.Informative"/> (clear + polite) for every new and existing channel.
    /// </summary>
    [MaxLength(20)]
    public string Personality { get; set; } = PersonalityTone.Informative;

    /// <summary>
    /// The prefix that marks a chat message as a command (e.g. <c>!</c> in <c>!uptime</c>). One-to-five
    /// non-whitespace characters; the chat hot path (<c>ChatMessageHandler</c>) reads it to decide whether a
    /// message is a command, so a change applies live once the registry reloads the channel's settings.
    /// Defaults to <c>!</c> for every new and existing channel.
    /// </summary>
    [MaxLength(5)]
    public string CommandPrefix { get; set; } = "!";

    /// <summary>
    /// The user-defined marker a bot-emitted chat line is prefixed with (product decision D5) so viewers
    /// can visually tell the bot's voice apart from the streamer's own typing when the bot has no dedicated
    /// account and posts through the streamer's own (self-host default, <c>BotIdentityType.None</c>). One to
    /// four characters (covers a single emoji, including multi-codepoint sequences); null/empty = no visible
    /// prefix. This is entirely separate from the <c>BotEmittedLine.Marker</c> loop-guard stamp — that is an
    /// invisible marker applied to every bot line regardless of account; this is a visible, opt-in courtesy
    /// marker applied only on the streamer's-own-account configuration.
    /// </summary>
    [MaxLength(16)]
    public string? BotLinePrefix { get; set; }

    /// <summary>
    /// Opt-in: when true, chat commands and channel-point rewards stay active while the channel is offline.
    /// The default (false) switches them off when the stream ends and back on when it starts: a viewer's
    /// command does nothing while offline (the broadcaster and moderators are exempt), and every reward the
    /// bot can manage is disabled at Twitch until the next stream.online.
    /// </summary>
    public bool KeepActiveWhileOffline { get; set; }

    /// <summary>
    /// The viewer message count (in this channel) from which a viewer reads as <c>casual</c> in
    /// <c>{user.activity.level}</c>; below it the viewer reads as <c>new</c>. Default 10.
    /// </summary>
    public int ViewerCasualFrom { get; set; } = ViewerActivitySteps.DefaultCasualFrom;

    /// <summary>The viewer message count from which a viewer reads as <c>regular</c>. Default 100.</summary>
    public int ViewerRegularFrom { get; set; } = ViewerActivitySteps.DefaultRegularFrom;

    /// <summary>The viewer message count from which a viewer reads as <c>veteran</c>. Default 500.</summary>
    public int ViewerVeteranFrom { get; set; } = ViewerActivitySteps.DefaultVeteranFrom;

    public bool IsOnboarded { get; set; }

    public DateTime? BotJoinedAt { get; set; }

    /// <summary>
    /// Whether the channel's dedicated Twitch bot holds the moderator role here, as last observed from Twitch
    /// (a <c>channel.moderator.add</c>/<c>.remove</c> event naming the bot, or a Helix Get Moderators reconcile).
    /// Null = not observed yet, or no dedicated bot (the streamer's own account speaks). Only meaningful for
    /// the bot named by <see cref="BotModeratorStatusBotUserId"/>: a status recorded for another bot is stale.
    /// </summary>
    public bool? BotIsModerator { get; set; }

    /// <summary>The Twitch user id of the bot <see cref="BotIsModerator"/> was observed for.</summary>
    [MaxLength(50)]
    public string? BotModeratorStatusBotUserId { get; set; }

    /// <summary>When <see cref="BotIsModerator"/> last changed value (not when it was last re-confirmed).</summary>
    public DateTime? BotModeratorStatusChangedAt { get; set; }

    /// <summary>
    /// When a <c>channel.moderator.remove</c> event named the channel's bot: the streamer took the role away, and
    /// the self-heal grant must respect that. Cleared when the bot is added back or onboarding runs again.
    /// </summary>
    public DateTime? BotModeratorRemovedAt { get; set; }

    /// <summary>
    /// Who the streamer chose to speak in chat (<c>AuthEnums.BotChoice</c>). Null = not chosen: nothing is sent
    /// in the Twitch chat and the dashboard offers the guide.
    /// </summary>
    [MaxLength(20)]
    public string? BotChoice { get; set; }

    /// <summary>
    /// When <see cref="Rewards.Services.IRewardService.ListAsync"/> last ran its throttled background
    /// <see cref="Rewards.Services.IRewardService.ImportFromTwitchAsync"/> for this channel (rewards.md) — null
    /// until the first Rewards page load. Lets a streamer's pre-existing Twitch-dashboard-created rewards
    /// surface as bot-visible (read-only, "Take control") without them ever pressing the manual Import button,
    /// while keeping the Helix round trip off every single page load once it has run recently.
    /// </summary>
    public DateTime? RewardsSyncedAt { get; set; }

    [MaxLength(36)]
    public string OverlayToken { get; set; } = Guid.NewGuid().ToString();

    /// <summary>
    /// Opaque, rotatable public song-request-page token (music-sr.md §3.7) — resolves the public
    /// <c>/sr/{token}</c> page to this channel without a JWT. Distinct from <see cref="OverlayToken"/> (OBS
    /// sources). Null until first minted by <c>ISongRequestPageTokenService.GetOrCreateAsync</c>. Not PII.
    /// </summary>
    [MaxLength(64)]
    public string? SongRequestPageToken { get; set; }

    public bool IsLive { get; set; }

    [MaxLength(50)]
    public string? Language { get; set; }

    [MaxLength(50)]
    public string? GameId { get; set; }

    [MaxLength(255)]
    public string? GameName { get; set; }

    [MaxLength(255)]
    public string? Title { get; set; }

    public int StreamDelay { get; set; }

    public List<string> Tags { get; set; } = [];
    public List<string> ContentLabels { get; set; } = [];

    public bool IsBrandedContent { get; set; }

    /// <summary>
    /// Opt-in (default OFF, house rule: opt-in/default-deny) — when true, the bot posts a short
    /// tone-resolved "I'm online" announcement in this channel's chat the moment it successfully
    /// joins/connects (<see cref="NomNomzBot.Application.Identity.Services.IChannelService.JoinAsync"/>).
    /// Distinct from the operator-configured <c>stream.online</c> event response (that fires on the
    /// STREAM going live; this fires on the BOT's own connect), so existing channels are never
    /// surprised by a new unsolicited message until they turn it on.
    /// </summary>
    public bool AnnounceOnConnect { get; set; }

    /// <summary>
    /// When on, a known streamer's first chat of a stream gets an automatic shoutout; off for every channel unless the owner turns it on.
    /// </summary>
    public bool AutoShoutoutEnabled { get; set; }

    /// <summary>
    /// When on, a moderator's mass ban across their channels also covers this channel (held while live, chat-client.md
    /// §3.5). Off by default (owner 2026-10-06: opt-in only); the owner turns it on. A channel that never joined
    /// the bot is opted in by its moderator instead, on the streamer's word (<c>ModeratorMassBanOptIn</c>).
    /// </summary>
    public bool AcceptsModeratorMassBans { get; set; }

    /// <summary>
    /// When on, an admin network block (S-ADMIN-8b) bans its blocked actor in this channel too: at apply, at the
    /// actor's first chat here and at onboarding. Off by default and for a missing row: the owner opts in
    /// (opt-in only, refusal wins), so a network-wide control never reaches a channel that did not ask for it.
    /// </summary>
    public bool AcceptsNetworkBlocks { get; set; }

    [ForeignKey(nameof(OwnerUserId))]
    public virtual User User { get; set; } = null!;

    public virtual ICollection<ChannelModerator> Moderators { get; set; } = [];
    public virtual ICollection<global::NomNomzBot.Domain.Stream.Entities.Stream> Streams { get; set; } =
    [];
    public virtual ICollection<ChannelEvent> Events { get; set; } = [];
    public virtual ICollection<PlatformConnection> PlatformConnections { get; set; } = [];
}
