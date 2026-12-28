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

/// <summary>Upsert a channel's currency definition (economy.md §4).</summary>
public sealed record UpsertCurrencyConfigRequest(
    string CurrencyName,
    string? CurrencyNamePlural,
    string? IconUrl,
    bool IsEnabled,
    long StartingBalance,
    long? MaxBalance,
    int DecimalPlaces
);

/// <summary>Upsert one earning rule (economy.md §4). <see cref="Source"/> is an <c>EarningSource</c> token.</summary>
public sealed record UpsertEarningRuleRequest(
    string Source,
    bool IsEnabled,
    long Rate,
    int? UnitWindowSeconds,
    long? PerWindowCap,
    long? PerStreamCap,
    int? MinRoleLevel,
    IReadOnlyDictionary<string, object?>? BonusConfig
);

/// <summary>
/// A ledger post (economy.md §4). The sign of <see cref="Amount"/> decides credit (+) vs debit (−);
/// <see cref="EntryType"/> is a <c>CurrencyEntryType</c> token.
/// </summary>
public sealed record PostLedgerEntryCommand(
    Guid ViewerUserId,
    long Amount,
    string EntryType,
    string? SourceType,
    Guid? SourceId,
    Guid? EventId,
    string? Reason,
    Guid? ActorUserId,
    string? IdempotencyKey,
    // The TenantPosition of the entry this one reverses/pairs with (refund_game → its spend_game debit),
    // matching the transfer convention. Null for standalone entries.
    long? RelatedEntryId = null,
    // The moment the points were earned; null means now.
    DateTime? OccurredAt = null,
    // True: a second post of the same EventId fails with ALREADY_RECORDED instead of returning the first entry.
    bool RefuseRepeat = false
);

/// <summary>A point-to-point transfer between two viewers in the same channel (economy.md §4). <see cref="Amount"/> &gt; 0.</summary>
public sealed record TransferCommand(
    Guid FromViewerUserId,
    Guid ToViewerUserId,
    long Amount,
    string? Reason,
    Guid? ActorUserId
);

/// <summary>A broadcaster/admin manual credit or debit (economy.md §4). Sign of <see cref="Amount"/> decides direction.</summary>
public sealed record AdminAdjustCommand(
    Guid ViewerUserId,
    long Amount,
    string Reason,
    Guid ActorUserId
);

/// <summary>
/// An engagement event to accrue currency for (economy.md §4). <see cref="Source"/> is an <c>EarningSource</c>
/// token. <paramref name="EarnedAt"/> is the moment it happened (null = now): the caps count around that moment.
/// <paramref name="FromHistory"/> pays silently: only the ledger and the wallet change.
/// </summary>
public sealed record EarnRequest(
    Guid ViewerUserId,
    string Source,
    long Units,
    Guid? EventId,
    int? ViewerRoleLevel,
    IReadOnlyDictionary<string, object?>? Context,
    DateTime? EarnedAt = null,
    bool FromHistory = false
);

/// <summary>
/// The watch-time presence sweep batch (economy.md §4). <paramref name="FromHistory"/> pays silently.
/// </summary>
public sealed record WatchTimeBatchRequest(
    IReadOnlyList<WatchTimeViewer> Viewers,
    int WindowSeconds,
    string? StreamId,
    bool FromHistory = false
);

/// <summary>
/// One viewer in a watch-time sweep (economy.md §4). A null <paramref name="RoleLevel"/> lets the earning
/// service look up the viewer's standing. With <paramref name="StartedAt"/> every window is booked at the
/// moment it was full; without it, at the moment of the sweep.
/// </summary>
public sealed record WatchTimeViewer(
    Guid ViewerUserId,
    int PresentSeconds,
    bool PresenceVerified,
    int? RoleLevel,
    DateTime? StartedAt = null
);

/// <summary>Create a catalog item (economy.md §4).</summary>
public sealed record CreateCatalogItemRequest(
    string Name,
    string? Description,
    string SinkType,
    long Cost,
    string? IconUrl,
    bool IsEnabled,
    string Permission,
    Guid? PipelineId,
    int CooldownSeconds,
    bool CooldownPerUser,
    int? StockLimit,
    int? MaxPerViewerPerStream,
    int SortOrder,
    BindingTarget? Target = null
);

/// <summary>
/// Partial update of a catalog item (PATCH semantics — null = unchanged) (economy.md §4). A null limit cannot
/// mean "no limit", so <c>ClearStockLimit</c> and <c>ClearMaxPerViewerPerStream</c> remove one; a clear wins
/// over a value sent with it.
/// </summary>
public sealed record UpdateCatalogItemRequest(
    string? Name,
    string? Description,
    long? Cost,
    string? IconUrl,
    bool? IsEnabled,
    string? Permission,
    Guid? PipelineId,
    int? CooldownSeconds,
    bool? CooldownPerUser,
    int? StockLimit,
    int? MaxPerViewerPerStream,
    int? SortOrder,
    BindingTarget? Target = null,
    bool ClearStockLimit = false,
    bool ClearMaxPerViewerPerStream = false
);

/// <summary>Redeem a catalog item (economy.md §4).</summary>
public sealed record PurchaseRequest(
    Guid ItemId,
    Guid BuyerUserId,
    string? InputArgs,
    int RoleLevel,
    string? IdempotencyKey
);

/// <summary>Refund a completed purchase (economy.md §4).</summary>
public sealed record RefundRequest(string Reason, Guid ActorUserId);

/// <summary>Filter for the purchase history (economy.md §4).</summary>
public sealed record PurchaseFilter(Guid? CatalogItemId, Guid? BuyerUserId, string? Status);

/// <summary>Create a savings jar (economy.md §4).</summary>
public sealed record CreateSavingsJarRequest(
    string Name,
    string? Description,
    long? GoalAmount,
    string? IconUrl,
    bool IsOpen,
    long? MaxWithdrawalPerChannel
);

/// <summary>
/// Partial update of a savings jar (PATCH semantics — null = unchanged) (economy.md §4). Owner-only. A null
/// limit cannot mean "no limit", so <c>ClearGoalAmount</c> and <c>ClearMaxWithdrawalPerChannel</c> remove one;
/// a clear wins over a value sent with it.
/// </summary>
public sealed record UpdateSavingsJarRequest(
    string? Name = null,
    string? Description = null,
    long? GoalAmount = null,
    string? IconUrl = null,
    bool? IsOpen = null,
    long? MaxWithdrawalPerChannel = null,
    bool ClearGoalAmount = false,
    bool ClearMaxWithdrawalPerChannel = false
);

/// <summary>Invite a partner channel into a jar (economy.md §4). <see cref="Role"/> is a JarRole token.</summary>
public sealed record InviteChannelRequest(
    Guid JarId,
    Guid InvitedBroadcasterId,
    string Role,
    long? ContributionCapPerStream,
    long? WithdrawalCap
);

/// <summary>Contribute a viewer's currency into a jar (economy.md §4). <see cref="Amount"/> &gt; 0.</summary>
public sealed record JarContributeRequest(Guid JarId, Guid ContributorUserId, long Amount);

/// <summary>Withdraw from a jar back to a viewer's account (economy.md §4). <see cref="Amount"/> &gt; 0.</summary>
public sealed record JarWithdrawRequest(
    Guid JarId,
    Guid TargetViewerUserId,
    long Amount,
    Guid ActorUserId
);

/// <summary>Create or update a leaderboard config (economy.md §4). <see cref="Id"/> null = create.</summary>
public sealed record UpsertLeaderboardConfigRequest(
    Guid? Id,
    string Metric,
    string Scope,
    string Period,
    bool IsPublic,
    int TopN,
    Guid? JarId
);

/// <summary>Grant a viewer's explicit 18+ gambling consent (economy.md §4).</summary>
public sealed record GrantAgeConsentRequest(
    Guid ViewerUserId,
    string ConfirmationMethod,
    string? IpAddress,
    string? ConsentVersion
);

/// <summary>Upsert a game configuration (economy.md §4). <see cref="Category"/> is a GameCategory token.</summary>
public sealed record UpsertGameConfigRequest(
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
    int? MaxPlaysPerStream,
    string Permission,
    IReadOnlyDictionary<string, object?>? Config
);

/// <summary>Play a game (economy.md §4). <see cref="RoleLevel"/> is the caller's resolved community level.</summary>
public sealed record PlayGameRequest(
    Guid GameConfigId,
    Guid PlayerUserId,
    long BetAmount,
    int RoleLevel
);

/// <summary>Filter for the game-play history (economy.md §4).</summary>
public sealed record GameHistoryFilter(Guid? GameConfigId, Guid? PlayerUserId, string? Outcome);
