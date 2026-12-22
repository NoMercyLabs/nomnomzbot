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
using NomNomzBot.Domain.Billing;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.Commands.Entities;

/// <summary>
/// An authored command: T1 template, T2 visual pipeline, or T3 code-triggered.
/// Schema: G.2 (commands-pipelines.md §1).
/// </summary>
[CountedResource("custom_commands", ResourceClass.NearFree)]
public class Command : SoftDeletableEntity, ITenantScoped, IBindingTargetHolder
{
    public Guid Id { get; set; }
    public Guid BroadcasterId { get; set; }

    [MaxLength(100)]
    public string Name { get; set; } = null!;

    /// <summary>Lowercased, trimmed name used for uniqueness and lookup matching.</summary>
    [MaxLength(100)]
    public string NameNormalized { get; set; } = null!;

    /// <summary>How the prefix is resolved: Default (channel prefix), Custom, or None.</summary>
    [MaxLength(20)]
    public string PrefixMode { get; set; } = "Default";

    /// <summary>Custom prefix character(s) when <see cref="PrefixMode"/> is Custom.</summary>
    [MaxLength(8)]
    public string? CustomPrefix { get; set; }

    /// <summary>How the trigger input is matched against <see cref="Name"/>.</summary>
    [MaxLength(20)]
    public string MatchMode { get; set; } = "StartsWith";

    /// <summary>Required when <see cref="MatchMode"/> is Regex; null otherwise.</summary>
    [MaxLength(200)]
    public string? MatchPattern { get; set; }

    /// <summary>Authoring tier: template | pipeline | code.</summary>
    [MaxLength(20)]
    public string Tier { get; set; } = "template";

    [MaxLength(500)]
    public string? Description { get; set; }

    public List<string> Aliases { get; set; } = [];

    /// <summary>Static text response for T1 template commands.</summary>
    [MaxLength(2000)]
    [TemplatedUserContent]
    public string? TemplateResponse { get; set; }

    /// <summary>Multiple response variations for T1 template commands (random selection).</summary>
    [TemplatedUserContent]
    public List<string>? TemplateResponses { get; set; }

    /// <summary>EF Core schema version; used as per-row upcast anchor.</summary>
    public int ConfigSchemaVersion { get; set; } = 1;

    /// <summary>FK to a named <see cref="Pipeline"/> entity that this command executes.</summary>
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

    /// <summary>
    /// The channel's code script a <c>code</c>-tier command runs directly. Null for the other tiers. No pipeline
    /// sits between the command and the script.
    /// </summary>
    public Guid? CodeScriptId { get; set; }

    /// <summary>Minimum community standing level required to invoke this command.</summary>
    public int MinPermissionLevel { get; set; }

    public int CooldownSeconds { get; set; }

    public int UserCooldownSeconds { get; set; }

    public bool IsEnabled { get; set; } = true;

    /// <summary>Whether a template reply is also sent through the TTS pipeline.</summary>
    public bool SpeakWithTts { get; set; }

    /// <summary>
    /// Where a template reply goes (chat, chat overlay, both, nowhere) and whether the overlay line is HTML.
    /// Stored in the <c>ReplyDeliveryJson</c> column; null = the platform chat as plain text, so every row
    /// written before this setting existed behaves exactly as it did.
    /// </summary>
    public ReplyDelivery? ReplyDelivery { get; set; }

    /// <summary>
    /// The kind of this command's chat reply (<c>BotReplyKinds</c>): need_to_know, or fun for a joke or a game.
    /// The chat can hide fun replies; it never hides a need-to-know one.
    /// </summary>
    [MaxLength(20)]
    public string ReplyKind { get; set; } = BotReplyKinds.NeedToKnow;

    /// <summary>True for built-in platform commands; false for broadcaster-authored ones.</summary>
    public bool IsPlatform { get; set; }

    /// <summary>
    /// The fun-command preset this row was seeded from (e.g. <c>8ball</c>), so the channel can reset it back
    /// to that preset. Null = the channel wrote this command itself; it has no preset to go back to.
    /// </summary>
    [MaxLength(50)]
    public string? PresetKey { get; set; }

    public long UseCount { get; set; }

    public DateTime? LastUsedAt { get; set; }

    [ForeignKey(nameof(BroadcasterId))]
    public virtual Channel Channel { get; set; } = null!;
}
