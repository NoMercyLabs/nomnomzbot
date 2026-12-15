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
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.PlatformContent;

namespace NomNomzBot.Domain.Commands.Entities;

/// <summary>
/// A channel timer that sends a message or fires a pipeline at a configured interval,
/// with optional minimum chat activity enforcement.
/// Schema: I.1 (commands-pipelines.md §1).
/// </summary>
[CountedResource("timers", ResourceClass.NearFree)]
public class Timer : SoftDeletableEntity, ITenantScoped, IPlatformSourced, IBindingTargetHolder
{
    public Guid Id { get; set; }
    public Guid BroadcasterId { get; set; }

    [MaxLength(100)]
    public string Name { get; set; } = null!;

    /// <summary>List of messages to rotate through (round-robin); used for template mode.</summary>
    [TemplatedUserContent]
    public List<string> Messages { get; set; } = [];

    /// <summary>EF Core schema version.</summary>
    public int ConfigSchemaVersion { get; set; } = 1;

    /// <summary>FK to a pipeline this timer should execute when it fires.</summary>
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

    /// <summary>How often the timer fires (in minutes).</summary>
    public int IntervalMinutes { get; set; } = 30;

    /// <summary>
    /// One-shot mode: when true the timer fires exactly once (on its first due tick, honoring
    /// <see cref="MinChatActivity"/>) and then disables itself (<see cref="IsEnabled"/> is set to false).
    /// When false the timer loops on <see cref="IntervalMinutes"/> as usual.
    /// </summary>
    public bool FireOnce { get; set; }

    /// <summary>
    /// The categories this timer is limited to, picked from each platform's category search. Empty = every
    /// category. A timer with categories fires only on a live platform whose current category is in the list.
    /// </summary>
    public List<TimerCategory> Categories { get; set; } = [];

    /// <summary>
    /// Whether the timer may fire on <paramref name="platform"/> while its stream is in
    /// <paramref name="liveCategory"/>. A timer with no categories always may; with categories, an unknown live
    /// category is no match.
    /// </summary>
    public bool AllowsCategory(string platform, string? liveCategory) =>
        Categories.Count == 0 || Categories.Any(c => c.Covers(platform, liveCategory));

    /// <summary>Minimum number of chat messages since last fire before the timer will fire again.</summary>
    public int MinChatActivity { get; set; }

    public bool IsEnabled { get; set; } = true;

    /// <summary>Whether the selected timer message is also spoken.</summary>
    public bool SpeakWithTts { get; set; }

    /// <summary>
    /// Where a message timer's line goes (chat, chat overlay, both, nowhere) and whether the overlay line is
    /// HTML. Stored in the <c>ReplyDeliveryJson</c> column; null = the platform chat as plain text.
    /// </summary>
    public ReplyDelivery? ReplyDelivery { get; set; }

    /// <summary>UTC time the timer last sent a message.</summary>
    public DateTime? LastFiredAt { get; set; }

    /// <summary>Round-robin index into <see cref="Messages"/>.</summary>
    public int NextMessageIndex { get; set; }

    public Guid? PlatformSourceDefinitionId { get; set; }

    public int? PlatformSourceVersion { get; set; }

    [MaxLength(64)]
    public string? PlatformSourceHash { get; set; }

    public DateTime? PlatformSourceSyncedAt { get; set; }

    [ForeignKey(nameof(BroadcasterId))]
    public virtual Channel Channel { get; set; } = null!;
}
