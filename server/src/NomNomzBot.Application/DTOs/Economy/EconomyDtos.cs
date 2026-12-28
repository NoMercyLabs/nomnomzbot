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

using NomNomzBot.Domain.Commands.ValueObjects;

namespace NomNomzBot.Application.DTOs.Economy;

/// <summary>One channel earning rule (economy.md §4). <c>Source</c> is an <c>EarningSource</c> token.</summary>
public sealed record EarningRuleDto(
    Guid Id,
    string Source,
    bool IsEnabled,
    long Rate,
    int? UnitWindowSeconds,
    long? PerWindowCap,
    long? PerStreamCap,
    int? MinRoleLevel,
    int ConfigSchemaVersion,
    IReadOnlyDictionary<string, object?>? BonusConfig
);

/// <summary>A channel's currency definition (economy.md §4).</summary>
public sealed record CurrencyConfigDto(
    Guid Id,
    Guid BroadcasterId,
    string CurrencyName,
    string? CurrencyNamePlural,
    string? IconUrl,
    bool IsEnabled,
    long StartingBalance,
    long? MaxBalance,
    int DecimalPlaces,
    DateTime CreatedAt,
    DateTime UpdatedAt
);

/// <summary>A viewer's wallet (economy.md §4).</summary>
public sealed record CurrencyAccountDto(
    Guid Id,
    Guid ViewerUserId,
    string ViewerTwitchUserId,
    // The viewer's current Twitch display name / avatar (User.DisplayName / User.ProfileImageUrl), joined at
    // read time so the dashboard's account list can render who a wallet belongs to without a second lookup.
    // Never persisted on the account row itself — a viewer's display name/avatar can change on Twitch, so the
    // account table would just go stale; this always reflects the live User row.
    string ViewerDisplayName,
    string? ViewerAvatarUrl,
    long Balance,
    long LifetimeEarned,
    long LifetimeSpent,
    bool IsFrozen,
    DateTime? LastActivityAt
);

/// <summary>One immutable ledger movement (economy.md §4).</summary>
public sealed record CurrencyLedgerEntryDto(
    long Id,
    long TenantPosition,
    Guid AccountId,
    Guid ViewerUserId,
    long Amount,
    long BalanceAfter,
    string EntryType,
    string? SourceType,
    Guid? SourceId,
    long? RelatedEntryId,
    Guid? EventId,
    string? Reason,
    Guid? ActorUserId,
    DateTime CreatedAt
);

/// <summary>The linked debit + credit pair produced by a transfer (economy.md §4).</summary>
public sealed record TransferResultDto(CurrencyLedgerEntryDto Debit, CurrencyLedgerEntryDto Credit);

/// <summary>
/// The outcome of applying an earning rule to one viewer (economy.md §4). <paramref name="Refused"/> counts
/// the payments the wallet did not take, for example because it is frozen or full.
/// </summary>
public sealed record EarnResultDto(
    Guid ViewerUserId,
    long AmountCredited,
    bool Capped,
    int Refused = 0
);

/// <summary>A purchasable store item (economy.md §4).</summary>
public sealed record CatalogItemDto(
    Guid Id,
    string Name,
    string? Description,
    string SinkType,
    long Cost,
    string? IconUrl,
    bool IsEnabled,
    string Permission,
    Guid? PipelineId,
    BindingTarget? Target,
    int CooldownSeconds,
    bool CooldownPerUser,
    int? StockLimit,
    int? StockRemaining,
    int? MaxPerViewerPerStream,
    int SortOrder,
    DateTime CreatedAt,
    DateTime UpdatedAt
);

/// <summary>A pooled cross-channel savings jar (economy.md §4).</summary>
public sealed record SavingsJarDto(
    Guid Id,
    Guid OwnerBroadcasterId,
    string Name,
    string? Description,
    long? GoalAmount,
    long Balance,
    string? IconUrl,
    bool IsOpen,
    long? MaxWithdrawalPerChannel,
    DateTime CreatedAt,
    DateTime UpdatedAt
);

/// <summary>A channel's membership in a savings jar (economy.md §4).</summary>
public sealed record SavingsJarMembershipDto(
    Guid Id,
    Guid JarId,
    Guid MemberBroadcasterId,
    string Role,
    string Status,
    long? ContributionCapPerStream,
    long? WithdrawalCap,
    Guid? InvitedByBroadcasterId,
    DateTime? AcceptedAt
);

/// <summary>An invite into a savings jar that the invited channel has not accepted yet.</summary>
public sealed record PendingJarInviteDto(
    Guid MembershipId,
    string JarName,
    string OwnerChannelName
);

/// <summary>An audited jar movement (economy.md §4).</summary>
public sealed record JarMovementDto(
    long Id,
    Guid JarId,
    Guid SourceBroadcasterId,
    Guid? ContributorUserId,
    long Amount,
    string MovementType,
    long JarBalanceAfter,
    long? LedgerEntryId,
    Guid? ActorUserId,
    DateTime CreatedAt
);

/// <summary>An immutable catalog redemption record (economy.md §4).</summary>
public sealed record CatalogPurchaseDto(
    long Id,
    Guid CatalogItemId,
    Guid BuyerUserId,
    Guid BuyerAccountId,
    long CostPaid,
    string ItemNameSnapshot,
    string Status,
    long? LedgerEntryId,
    string? InputArgs,
    DateTime CreatedAt
);

/// <summary>A configured leaderboard (economy.md §4).</summary>
public sealed record LeaderboardConfigDto(
    Guid Id,
    Guid? BroadcasterId,
    Guid? JarId,
    string Metric,
    string Scope,
    string Period,
    bool IsPublic,
    int TopN,
    DateTime CreatedAt,
    DateTime UpdatedAt
);

/// <summary>One ranked row in a leaderboard (economy.md §4).</summary>
public sealed record LeaderboardEntryDto(
    int Rank,
    Guid? SubjectUserId,
    Guid? SubjectAccountId,
    string DisplayName,
    long Value
);

/// <summary>
/// A viewer's leaderboard visibility on a channel: <c>OptedIn</c> is true unless the viewer has an active opt-out.
/// </summary>
public sealed record LeaderboardConsentDto(bool OptedIn);

/// <summary>A viewer's 18+ gambling consent state (economy.md §4).</summary>
public sealed record AgeConsentDto(
    Guid ViewerUserId,
    Guid ConsentRecordId,
    bool Granted,
    DateTime ConfirmedAt,
    DateTime? RevokedAt,
    string ConfirmationMethod
);

/// <summary>
/// A number this game reads from <c>Config</c> under <c>Key</c>: the limits a save is held to, and the value used
/// when it is empty. <c>IsSeconds</c> marks a time in whole seconds.
/// </summary>
public sealed record GameSettingDto(
    string Key,
    decimal Minimum,
    decimal Maximum,
    decimal Default,
    bool IsSeconds
);

/// <summary>
/// A channel's configuration for one game (economy.md §4). <c>Settings</c> lists what the game reads from
/// <c>Config</c>; it is empty for a game that reads nothing from it.
/// </summary>
public sealed record GameConfigDto(
    Guid Id,
    string GameType,
    string Category,
    bool IsEnabled,
    bool Requires18Plus,
    long? MinBet,
    long? MaxBet,
    decimal? HouseEdgePercent,
    decimal? WinChancePercent,
    decimal? PayoutMultiplier,
    int CooldownSeconds,
    int CooldownFloorSeconds,
    int? MaxPlaysPerStream,
    string Permission,
    IReadOnlyDictionary<string, object?>? Config,
    IReadOnlyList<GameSettingDto> Settings
);

/// <summary>An immutable game play record (economy.md §4).</summary>
public sealed record GamePlayDto(
    long Id,
    Guid GameConfigId,
    Guid PlayerUserId,
    long BetAmount,
    string Outcome,
    long PayoutAmount,
    long NetResult,
    DateTime CreatedAt
);

/// <summary>The settled outcome of one play (economy.md §4).</summary>
public sealed record GamePlayResultDto(
    long Id,
    string GameType,
    string Outcome,
    long BetAmount,
    long PayoutAmount,
    long NetResult,
    long BalanceAfter,
    IReadOnlyDictionary<string, object?>? Result
);
