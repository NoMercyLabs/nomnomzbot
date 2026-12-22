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
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Application.Commands.Dtos;

/// <summary>Full command detail for viewing/editing.</summary>
public sealed record CommandDto(
    Guid Id,
    string Name,
    string Tier,
    string MinPermissionLevel,
    bool IsEnabled,
    string PrefixMode,
    string? CustomPrefix,
    string MatchMode,
    string? MatchPattern,
    string? TemplateResponse,
    List<string>? TemplateResponses,
    Guid? PipelineId,
    int CooldownSeconds,
    int UserCooldownSeconds,
    string? Description,
    List<string> Aliases,
    long UseCount,
    DateTime CreatedAt,
    DateTime UpdatedAt
)
{
    /// <summary>The fun-command preset this command was seeded from; null when the channel wrote it.</summary>
    public string? PresetKey { get; init; }

    public bool SpeakWithTts { get; init; }

    /// <summary>The code script a <c>code</c>-tier command runs directly; null for the other tiers.</summary>
    public Guid? CodeScriptId { get; init; }

    /// <summary>Where the reply goes and whether the overlay line is HTML; null = the platform chat as plain text.</summary>
    public ReplyDelivery? ReplyDelivery { get; init; }

    /// <summary>The kind of the reply: need_to_know or fun.</summary>
    public string ReplyKind { get; init; } = BotReplyKinds.NeedToKnow;

    /// <summary>What the command runs when bound directly: another command, an action or a pipeline. Null when nothing is bound.</summary>
    public BindingTarget? Target { get; init; }
}

/// <summary>Lightweight command info for list views — includes the response text and pipeline id so the edit
/// form can pre-fill without a separate detail fetch.</summary>
public sealed record CommandListItem(
    Guid Id,
    string Name,
    string Tier,
    string MinPermissionLevel,
    bool IsEnabled,
    string PrefixMode,
    string? CustomPrefix,
    string MatchMode,
    string? MatchPattern,
    int CooldownSeconds,
    int UserCooldownSeconds,
    string? Description,
    List<string> Aliases,
    long UseCount,
    DateTime CreatedAt,
    string? TemplateResponse,
    List<string>? TemplateResponses,
    Guid? PipelineId
)
{
    /// <summary>The fun-command preset this command was seeded from; null when the channel wrote it.</summary>
    public string? PresetKey { get; init; }

    public bool SpeakWithTts { get; init; }

    /// <summary>The code script a <c>code</c>-tier command runs directly; null for the other tiers.</summary>
    public Guid? CodeScriptId { get; init; }

    /// <summary>Where the reply goes and whether the overlay line is HTML; null = the platform chat as plain text.</summary>
    public ReplyDelivery? ReplyDelivery { get; init; }

    /// <summary>The kind of the reply: need_to_know or fun.</summary>
    public string ReplyKind { get; init; } = BotReplyKinds.NeedToKnow;

    /// <summary>What the command runs when bound directly: another command, an action or a pipeline. Null when nothing is bound.</summary>
    public BindingTarget? Target { get; init; }
}

/// <summary>Request to create a new command.</summary>
public sealed record CreateCommandDto
{
    [Required, MaxLength(100)]
    public required string Name { get; init; }

    /// <summary>template | pipeline | code</summary>
    public string Tier { get; init; } = "template";

    /// <summary>
    /// The lowest rung that may run this command, by NAME —
    /// <c>Everyone | Subscriber | Vip | Artist | Moderator | LeadModerator | Editor | Broadcaster</c>.
    ///
    /// <para>It used to be the ladder's raw integer, documented here as "0=everyone, 1=follower, 2=sub,
    /// 3=vip, 4=moderator, 5=broadcaster" — a scale the product has not used for a long time. The real rungs
    /// are 0/2/4/6/10/20/30/40 and include Artist, LeadModerator and Editor, so anyone integrating against
    /// that comment sent 5 for "broadcaster" and quietly got a command every subscriber could run.</para>
    /// </summary>
    [MaxLength(20)]
    public string MinPermissionLevel { get; init; } = nameof(PermissionLevel.Everyone);

    /// <summary>How the prefix is resolved: Default (channel prefix) | Custom | None.</summary>
    [MaxLength(20)]
    public string PrefixMode { get; init; } = "Default";

    /// <summary>Custom prefix character(s) when <see cref="PrefixMode"/> is Custom.</summary>
    [MaxLength(8)]
    public string? CustomPrefix { get; init; }

    /// <summary>How the trigger input is matched against the name: StartsWith | Exact | Contains | Regex.</summary>
    [MaxLength(20)]
    public string MatchMode { get; init; } = "StartsWith";

    /// <summary>Required when <see cref="MatchMode"/> is Regex; null otherwise.</summary>
    [MaxLength(200)]
    public string? MatchPattern { get; init; }

    [MaxLength(2000)]
    public string? TemplateResponse { get; init; }

    public List<string>? TemplateResponses { get; init; }

    public Guid? PipelineId { get; init; }

    /// <summary>The channel's code script a <c>code</c>-tier command runs; required for that tier.</summary>
    public Guid? CodeScriptId { get; init; }

    [Range(0, 86400)]
    public int CooldownSeconds { get; init; }

    /// <summary>Per-user cooldown duration in seconds; 0 = off.</summary>
    [Range(0, 86400)]
    public int UserCooldownSeconds { get; init; }

    [MaxLength(500)]
    public string? Description { get; init; }

    public List<string>? Aliases { get; init; }

    /// <summary>Whether the command is live on creation (default true).</summary>
    public bool IsEnabled { get; init; } = true;

    public bool SpeakWithTts { get; init; }

    /// <summary>Where the reply goes and whether the overlay line is HTML; omitted = the platform chat as plain text.</summary>
    public ReplyDelivery? ReplyDelivery { get; init; }

    /// <summary>The kind of the reply: need_to_know (default) or fun for a joke or a game.</summary>
    [RegularExpression(BotReplyKinds.Pattern)]
    public string ReplyKind { get; init; } = BotReplyKinds.NeedToKnow;

    /// <summary>
    /// What the command runs: another command (by id), a pipeline or an action. Wins over <see cref="PipelineId"/>
    /// when both are sent. The command must exist in the channel.
    /// </summary>
    public BindingTarget? Target { get; init; }
}

/// <summary>Request to update an existing command.</summary>
public sealed record UpdateCommandDto
{
    /// <summary>New trigger name; null leaves the existing name unchanged. Subject to the same
    /// prefix-stripping/uniqueness validation as creation.</summary>
    [MaxLength(100)]
    public string? Name { get; init; }

    public string? Tier { get; init; }

    /// <summary>The rung name (see <see cref="CreateCommandRequest.MinPermissionLevel"/>); null leaves it.</summary>
    [MaxLength(20)]
    public string? MinPermissionLevel { get; init; }

    /// <summary>How the prefix is resolved: Default | Custom | None. Null leaves it unchanged.</summary>
    [MaxLength(20)]
    public string? PrefixMode { get; init; }

    /// <summary>Custom prefix when <see cref="PrefixMode"/> is Custom; empty string clears it.</summary>
    [MaxLength(8)]
    public string? CustomPrefix { get; init; }

    /// <summary>How the trigger input is matched: StartsWith | Exact | Contains | Regex. Null leaves it unchanged.</summary>
    [MaxLength(20)]
    public string? MatchMode { get; init; }

    /// <summary>Regex pattern when <see cref="MatchMode"/> is Regex; empty string clears it.</summary>
    [MaxLength(200)]
    public string? MatchPattern { get; init; }

    [MaxLength(2000)]
    public string? TemplateResponse { get; init; }

    public List<string>? TemplateResponses { get; init; }

    public Guid? PipelineId { get; init; }

    /// <summary>The channel's code script a <c>code</c>-tier command runs; null leaves it unchanged.</summary>
    public Guid? CodeScriptId { get; init; }

    [Range(0, 86400)]
    public int? CooldownSeconds { get; init; }

    /// <summary>Per-user cooldown duration in seconds; 0 = off.</summary>
    [Range(0, 86400)]
    public int? UserCooldownSeconds { get; init; }

    [MaxLength(500)]
    public string? Description { get; init; }

    public List<string>? Aliases { get; init; }
    public bool? IsEnabled { get; init; }

    public bool? SpeakWithTts { get; init; }

    /// <summary>Where the reply goes and whether the overlay line is HTML; omitted leaves the current setting.</summary>
    public ReplyDelivery? ReplyDelivery { get; init; }

    /// <summary>The kind of the reply (need_to_know or fun); omitted leaves the current setting.</summary>
    [RegularExpression(BotReplyKinds.Pattern)]
    public string? ReplyKind { get; init; }

    /// <summary>
    /// The new target; absent leaves the binding unchanged. A pipeline target with no id clears the binding.
    /// Wins over <see cref="PipelineId"/> when both are sent. A command target must exist in the channel and
    /// cannot be the command itself.
    /// </summary>
    public BindingTarget? Target { get; init; }
}
