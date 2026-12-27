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
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.PlatformContent;

namespace NomNomzBot.Domain.Rewards.Entities;

public class Reward : SoftDeletableEntity, ITenantScoped, IPlatformSourced, IBindingTargetHolder
{
    public Guid Id { get; set; }
    public Guid BroadcasterId { get; set; }

    [MaxLength(255)]
    public string Title { get; set; } = null!;

    [TemplatedUserContent]
    [MaxLength(2000)]
    public string? Response { get; set; }

    /// <summary>
    /// Where the <see cref="Response"/> line goes (chat, chat overlay, both, nowhere) and whether the overlay
    /// line is HTML. Stored in the <c>ReplyDeliveryJson</c> column; null = the platform chat as plain text.
    /// </summary>
    public ReplyDelivery? ReplyDelivery { get; set; }

    [MaxLength(20)]
    public string Permission { get; set; } = "everyone";

    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Twitch's <c>is_paused</c> flag, synced from the reward-update EventSub feed (redemptions temporarily
    /// off while the reward stays listed). The last-known value is what lets the reward-lifecycle trigger
    /// source derive the <c>reward.paused</c>/<c>reward.resumed</c> event-response transitions.
    /// </summary>
    public bool IsPaused { get; set; }

    /// <summary>
    /// Set when the bot itself turned this reward off at Twitch because the stream ended (the channel does not
    /// keep rewards active while offline). Only a row carrying this marker is turned back on at the next
    /// stream.online, so a reward the streamer disabled by hand stays disabled.
    /// </summary>
    public bool DisabledForOffline { get; set; }

    /// <summary>
    /// Twitch's <c>is_user_input_required</c> flag: whether a redemption must carry viewer-typed text
    /// (e.g. a song URL, a TTS message) before Twitch grants it. Kept in step with Helix on every update
    /// so a read of this entity always reflects what Twitch actually enforces — never a stale guess.
    /// </summary>
    public bool IsUserInputRequired { get; set; }

    /// <summary>
    /// Auto accept: the bot settles every redemption itself once the reward's run finishes. A run that
    /// succeeded marks it FULFILLED, a run that failed or never ran marks it CANCELED (the points come back).
    /// Kept off Twitch's skip-request-queue flag on purpose: that flag fulfills at once, and Twitch can only
    /// refund a redemption that is still unfulfilled.
    /// </summary>
    public bool AutoAccept { get; set; }

    [MaxLength(500)]
    public string? Description { get; set; }

    public string? PipelineJson { get; set; }

    public bool IsPlatform { get; set; }

    /// <summary>
    /// True when this reward was created under the bot's own Twitch <c>client_id</c> and can therefore be
    /// updated, deleted, and have its redemptions fulfilled/refunded via Helix. Rewards created in the Twitch
    /// UI or by another app (e.g. StreamElements) are read-only to us — Twitch reports them with
    /// <c>is_manageable = false</c>, and they are imported with this flag <c>false</c>. Converting such a reward
    /// to bot-controlled means recreating an equivalent reward under our client (a new row with this flag true),
    /// since Twitch does not allow taking over the original.
    /// </summary>
    public bool IsManageable { get; set; }

    /// <summary>Twitch's own reward ID (UUID). Null until synced with Twitch.</summary>
    [MaxLength(50)]
    public string? TwitchRewardId { get; set; }

    /// <summary>
    /// Set on an unmanaged (externally-created) reward the moment "take control" is attempted but Twitch's
    /// title-uniqueness rule blocks it (another reward — this one — still holds the title). Nothing is lost:
    /// this row keeps every field the recreate needs. The dashboard shows "Finalize migration" instead of
    /// "Take control" while set, telling the operator to rename/delete the reward on Twitch first; retrying
    /// the same action re-checks Twitch and, once the title is free, completes the recreate and clears this.
    /// </summary>
    public DateTime? PendingMigrationRequestedAt { get; set; }

    public int? Cost { get; set; }

    /// <summary>The reward card's background colour as Twitch reports it (hex, e.g. "#9147FF"). Null = Twitch
    /// default. Kept in step with Helix on every create/update so a read of this entity reflects reality
    /// instead of always showing blank regardless of what was actually pushed.</summary>
    [MaxLength(20)]
    public string? BackgroundColor { get; set; }

    /// <summary>Twitch's per-stream redemption cap. Null = no limit.</summary>
    public int? MaxPerStream { get; set; }

    /// <summary>Twitch's per-user-per-stream redemption cap. Null = no limit.</summary>
    public int? MaxPerUserPerStream { get; set; }

    /// <summary>Twitch's global cooldown between redemptions, in seconds. Null = no cooldown.</summary>
    public int? GlobalCooldownSeconds { get; set; }

    /// <summary>
    /// Opt-in countdown for time-limited rewards ("streamer does X for Y"): when set, every redemption
    /// starts a <see cref="RedemptionTimer"/> for this many seconds; when the countdown completes the
    /// redemption is marked FULFILLED on Twitch (manageable rewards only). Null = a normal reward.
    /// </summary>
    public int? TimerDurationSeconds { get; set; }

    /// <summary>
    /// When true, a redemption that carries viewer text speaks that text through TTS in the viewer's own
    /// voice. The redemption is the payment, so the per-viewer TTS cooldown does not apply. Off by default.
    /// </summary>
    public bool SpeaksViaTts { get; set; }

    /// <summary>
    /// Optional binding to a saved <c>Pipeline</c>: when set, redeeming this reward dispatches that pipeline's
    /// compiled graph through <c>IPipelineEngine</c> (the reward analogue of a timer's <c>PipelineId</c>) — the
    /// path a reward-triggered <c>play_sound</c> takes. Takes precedence over the inline <see cref="PipelineJson"/>
    /// / <see cref="Response"/> fallbacks. Null = no bound pipeline.
    /// </summary>
    public Guid? PipelineId { get; set; }

    /// <inheritdoc cref="IBindingTargetHolder.TargetKind"/>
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
        get => PipelineId;
        set => PipelineId = value;
    }

    public Guid? PlatformSourceDefinitionId { get; set; }

    public int? PlatformSourceVersion { get; set; }

    [MaxLength(64)]
    public string? PlatformSourceHash { get; set; }

    public DateTime? PlatformSourceSyncedAt { get; set; }

    [ForeignKey(nameof(BroadcasterId))]
    public virtual Channel Channel { get; set; } = null!;
}
