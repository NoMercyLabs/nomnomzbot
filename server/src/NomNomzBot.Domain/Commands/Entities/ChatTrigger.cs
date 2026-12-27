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

namespace NomNomzBot.Domain.Commands.Entities;

/// <summary>
/// A keyword auto-reply: fires on ordinary chat lines (no <c>!</c> prefix) whose text matches
/// <see cref="Pattern"/> under <see cref="MatchType"/> — the "someone says X → the bot reacts" behavior
/// commands can't cover. Responds with a template line OR a bound pipeline (the full reaction chain),
/// spam-guarded by a per-trigger channel cooldown and an optional role floor.
/// </summary>
public class ChatTrigger : SoftDeletableEntity, ITenantScoped, IBindingTargetHolder
{
    public Guid Id { get; set; }
    public Guid BroadcasterId { get; set; }

    /// <summary>The text (or regex) to match against the chat line.</summary>
    [MaxLength(200)]
    public string Pattern { get; set; } = null!;

    /// <summary>contains | exact | starts_with | regex (see <see cref="ChatTriggerMatchType"/>).</summary>
    [MaxLength(20)]
    public string MatchType { get; set; } = ChatTriggerMatchType.Contains;

    public bool CaseSensitive { get; set; }

    public bool IsEnabled { get; set; } = true;

    /// <summary>Template response (the same variables a command template sees). Null when a pipeline is bound.</summary>
    [TemplatedUserContent]
    [MaxLength(500)]
    public string? Response { get; set; }

    /// <summary>
    /// Where the template <see cref="Response"/> goes (chat, chat overlay, both, nowhere) and whether the overlay
    /// line is HTML. Stored in the <c>ReplyDeliveryJson</c> column; null = the platform chat as plain text.
    /// </summary>
    public ReplyDelivery? ReplyDelivery { get; set; }

    /// <summary>Bound pipeline for chained reactions; wins over <see cref="Response"/> when set.</summary>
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

    [ForeignKey(nameof(PipelineId))]
    public virtual Pipeline? Pipeline { get; set; }

    /// <summary>Channel-wide cooldown between fires of THIS trigger — the spam guard.</summary>
    public int CooldownSeconds { get; set; } = 30;

    /// <summary>Minimum unified-ladder level of the speaker (0 = everyone).</summary>
    public int MinPermissionLevel { get; set; }

    [ForeignKey(nameof(BroadcasterId))]
    public virtual Channel Channel { get; set; } = null!;
}

/// <summary>The <see cref="ChatTrigger.MatchType"/> vocabulary.</summary>
public static class ChatTriggerMatchType
{
    public const string Contains = "contains";
    public const string Exact = "exact";
    public const string StartsWith = "starts_with";
    public const string Regex = "regex";
}
