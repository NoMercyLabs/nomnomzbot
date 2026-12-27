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

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// The shared-chat ban trust web (moderation.md §3.5, schema J.9/J.9a). Reads are plain; every WRITE
/// re-verifies the SuperMod floor in-process (<see cref="IRoleResolver"/> effective level ≥ LeadModerator(20))
/// — defense in depth beside the Gate-2 <c>moderation:sharedban:write</c> policy, never the gate alone.
/// A channel with no settings row reads as the safe defaults: accept OFF, share OFF, empty trust list.
/// The inbound apply enforces the full trust predicate here (accept + trusted origin + same live session).
/// </summary>
public sealed class SharedBanService(
    IApplicationDbContext db,
    IRoleResolver roles,
    ISharedChatSessionTracker sessions,
    ITwitchModerationApi twitchModeration,
    IEventBus eventBus
) : ISharedBanService
{
    private const string SharedChatOrigin = "shared_chat";
    private const string FederationOrigin = "federation";

    private static readonly int SuperModFloor = ManagementRole.LeadModerator.ToLevel();

    public async Task<Result<SharedBanSettingsDto>> GetSettingsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        SharedBanSettings? settings = await db.SharedBanSettings.FirstOrDefaultAsync(
            s => s.BroadcasterId == broadcasterId,
            ct
        );
        return Result.Success(
            new SharedBanSettingsDto(
                settings?.AcceptSharedChatBans ?? SharedBanDefaults.AcceptSharedChatBans,
                settings?.ShareOutgoingBans ?? SharedBanDefaults.ShareOutgoingBans,
                await TrustedListAsync(broadcasterId, ct)
            )
        );
    }

    public async Task<Result<SharedBanSettingsDto>> SaveSettingsAsync(
        Guid broadcasterId,
        Guid actorUserId,
        SaveSharedBanSettingsRequest request,
        CancellationToken ct = default
    )
    {
        Result floor = await RequireSuperModAsync(broadcasterId, actorUserId, ct);
        if (floor.IsFailure)
            return floor.WithValue<SharedBanSettingsDto>(null!);

        SharedBanSettings? settings = await db.SharedBanSettings.FirstOrDefaultAsync(
            s => s.BroadcasterId == broadcasterId,
            ct
        );
        if (settings is null)
        {
            settings = new() { BroadcasterId = broadcasterId };
            db.SharedBanSettings.Add(settings);
        }
        settings.AcceptSharedChatBans = request.AcceptSharedChatBans;
        settings.ShareOutgoingBans = request.ShareOutgoingBans;
        await db.SaveChangesAsync(ct);

        return Result.Success(
            new SharedBanSettingsDto(
                settings.AcceptSharedChatBans,
                settings.ShareOutgoingBans,
                await TrustedListAsync(broadcasterId, ct)
            )
        );
    }

    public async Task<Result<SharedBanTrustedChannelDto>> AddTrustedChannelAsync(
        Guid broadcasterId,
        Guid actorUserId,
        Guid trustedChannelId,
        CancellationToken ct = default
    )
    {
        Result floor = await RequireSuperModAsync(broadcasterId, actorUserId, ct);
        if (floor.IsFailure)
            return floor.WithValue<SharedBanTrustedChannelDto>(null!);

        if (trustedChannelId == broadcasterId)
            return Result.Failure<SharedBanTrustedChannelDto>(
                "A channel cannot trust itself.",
                "VALIDATION_FAILED"
            );
        if (!await db.Channels.AnyAsync(c => c.Id == trustedChannelId, ct))
            return Result.Failure<SharedBanTrustedChannelDto>("Unknown channel.", "NOT_FOUND");

        // Idempotent add: re-trusting an existing partner returns the existing row unchanged.
        SharedBanTrustedChannel? existing = await db.SharedBanTrustedChannels.FirstOrDefaultAsync(
            t => t.BroadcasterId == broadcasterId && t.TrustedChannelId == trustedChannelId,
            ct
        );
        if (existing is null)
        {
            existing = new()
            {
                BroadcasterId = broadcasterId,
                TrustedChannelId = trustedChannelId,
                AddedByUserId = actorUserId,
            };
            db.SharedBanTrustedChannels.Add(existing);
            await db.SaveChangesAsync(ct);
        }

        string name =
            await db
                .Channels.Where(c => c.Id == trustedChannelId)
                .Select(c => c.Name)
                .FirstOrDefaultAsync(ct)
            ?? "";
        return Result.Success(
            new SharedBanTrustedChannelDto(
                existing.TrustedChannelId,
                name,
                existing.AddedByUserId,
                existing.CreatedAt
            )
        );
    }

    public async Task<Result> RemoveTrustedChannelAsync(
        Guid broadcasterId,
        Guid actorUserId,
        Guid trustedChannelId,
        CancellationToken ct = default
    )
    {
        Result floor = await RequireSuperModAsync(broadcasterId, actorUserId, ct);
        if (floor.IsFailure)
            return floor;

        SharedBanTrustedChannel? entry = await db.SharedBanTrustedChannels.FirstOrDefaultAsync(
            t => t.BroadcasterId == broadcasterId && t.TrustedChannelId == trustedChannelId,
            ct
        );
        if (entry is null)
            return Result.Failure("That channel is not on the trust list.", "NOT_FOUND");

        db.SharedBanTrustedChannels.Remove(entry);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<SharedBanApplicationResult>> ApplyInboundSharedBanAsync(
        Guid partnerBroadcasterId,
        SharedChatBanIssuedEvent inbound,
        CancellationToken ct = default
    )
    {
        // The double opt-in predicate — enforced HERE, never assumed from the caller.
        SharedBanSettings? settings = await db.SharedBanSettings.FirstOrDefaultAsync(
            s => s.BroadcasterId == partnerBroadcasterId,
            ct
        );
        if (!(settings?.AcceptSharedChatBans ?? SharedBanDefaults.AcceptSharedChatBans))
            // The channel's own choice (default-deny): a failure for the caller, never a report to the streamer.
            return Result.Failure<SharedBanApplicationResult>(
                "This channel does not accept shared-chat bans.",
                SharedBanNotAppliedReasons.NotAccepting
            );

        bool trusted = await db.SharedBanTrustedChannels.AnyAsync(
            t =>
                t.BroadcasterId == partnerBroadcasterId
                && t.TrustedChannelId == inbound.OriginChannelId,
            ct
        );
        if (!trusted)
            return await NotAppliedAsync(
                partnerBroadcasterId,
                SharedChatOrigin,
                inbound,
                SharedBanNotAppliedReasons.OriginNotTrusted,
                "The channel that banned this viewer is not on this channel's trust list.",
                null,
                ct
            );

        // The session verification: the partner must be LIVE in the SAME shared-chat session.
        SharedChatSessionInfo? session = sessions.GetActiveSession(partnerBroadcasterId);
        if (session is null || session.SessionId != inbound.SharedChatSessionId)
            return await NotAppliedAsync(
                partnerBroadcasterId,
                SharedChatOrigin,
                inbound,
                SharedBanNotAppliedReasons.NoSharedSession,
                "This channel is not in the same live shared-chat session as the channel that banned this viewer.",
                null,
                ct
            );

        // Ban on the partner's OWN tenant token (broadcaster = moderator = the channel) — system-
        // initiated, no operator involved.
        Result<TwitchBanResult> banned = await twitchModeration.BanUnlessProtectedAsync(
            db,
            partnerBroadcasterId,
            inbound.TargetTwitchUserId,
            inbound.Reason ?? $"Shared-chat ban from a trusted partner channel.",
            ct
        );
        if (ProtectedAccounts.IsRefusal(banned.ErrorCode))
            return banned.WithValue<SharedBanApplicationResult>(null!);
        if (banned.IsFailure)
            return await TwitchRefusedAsync(
                partnerBroadcasterId,
                SharedChatOrigin,
                inbound,
                banned,
                ct
            );

        // The provenance row: same RecordType + JSON shape ModerationService writes, plus the
        // federation origin fields (moderation.md §3.5) — the mod log shows WHERE the ban came from.
        Domain.Platform.Entities.Record record = new()
        {
            BroadcasterId = partnerBroadcasterId,
            RecordType = ModerationActionRecord.RecordType,
            Data = JsonSerializer.Serialize(
                new SharedBanActionData
                {
                    Action = "ban",
                    TargetUserId = inbound.TargetTwitchUserId,
                    TargetUsername = inbound.TargetDisplayName,
                    Reason = inbound.Reason,
                    Origin = "shared_chat",
                    OriginChannelId = inbound.OriginChannelId,
                }
            ),
            UserId = inbound.OriginChannelId.ToString(), // the origin channel is the actor of record
        };
        db.Records.Add(record);
        await db.SaveChangesAsync(ct);

        return Result.Success(new SharedBanApplicationResult(record.Id));
    }

    public async Task<Result<SharedBanApplicationResult>> ApplyInboundFederatedBanAsync(
        Guid targetBroadcasterId,
        SharedChatBanIssuedEvent inbound,
        CancellationToken ct = default
    )
    {
        // No Twitch-session and no local trust-list gate: the federation trust plane (verified peer + signed
        // envelope + the channel's federation opt-in) already authorized this upstream (federation-oidc.md §6).
        // Ban on the channel's OWN tenant token — system-initiated, no operator involved.
        Result<TwitchBanResult> banned = await twitchModeration.BanUnlessProtectedAsync(
            db,
            targetBroadcasterId,
            inbound.TargetTwitchUserId,
            inbound.Reason ?? "Federated ban from a trusted NomNomzBot instance.",
            ct
        );
        if (ProtectedAccounts.IsRefusal(banned.ErrorCode))
            return banned.WithValue<SharedBanApplicationResult>(null!);
        if (banned.IsFailure)
            return await TwitchRefusedAsync(
                targetBroadcasterId,
                FederationOrigin,
                inbound,
                banned,
                ct
            );

        // Provenance row — same shape ModerationService writes, tagged Origin=federation (distinct from the
        // Twitch-native shared_chat origin) so the mod log shows the ban came across the federation trust plane.
        Domain.Platform.Entities.Record record = new()
        {
            BroadcasterId = targetBroadcasterId,
            RecordType = ModerationActionRecord.RecordType,
            Data = JsonSerializer.Serialize(
                new SharedBanActionData
                {
                    Action = "ban",
                    TargetUserId = inbound.TargetTwitchUserId,
                    TargetUsername = inbound.TargetDisplayName,
                    Reason = inbound.Reason,
                    Origin = "federation",
                    OriginChannelId = inbound.OriginChannelId,
                }
            ),
            UserId = inbound.OriginChannelId.ToString(),
        };
        db.Records.Add(record);
        await db.SaveChangesAsync(ct);

        return Result.Success(new SharedBanApplicationResult(record.Id));
    }

    /// <summary>Twitch said no: fail with the platform's own code and message, and tell the streamer.</summary>
    private Task<Result<SharedBanApplicationResult>> TwitchRefusedAsync(
        Guid channelId,
        string origin,
        SharedChatBanIssuedEvent inbound,
        Result<TwitchBanResult> refused,
        CancellationToken ct
    ) =>
        NotAppliedAsync(
            channelId,
            origin,
            inbound,
            SharedBanNotAppliedReasons.TwitchBanFailed,
            $"Twitch refused the ban: {refused.ErrorMessage}",
            $"{refused.ErrorCode}: {refused.ErrorMessage}",
            ct
        );

    /// <summary>
    /// A ban that should have been placed was not. Publishes the report the action-required inbox reads, then
    /// fails with the reason as the error code — a skipped or refused ban is never a success.
    /// </summary>
    private async Task<Result<SharedBanApplicationResult>> NotAppliedAsync(
        Guid channelId,
        string origin,
        SharedChatBanIssuedEvent inbound,
        string reason,
        string message,
        string? detail,
        CancellationToken ct
    )
    {
        await eventBus.PublishAsync(
            new SharedChatBanNotAppliedEvent
            {
                BroadcasterId = channelId,
                Reason = reason,
                Origin = origin,
                OriginChannelId = inbound.OriginChannelId,
                TargetTwitchUserId = inbound.TargetTwitchUserId,
                TargetDisplayName = inbound.TargetDisplayName,
                Detail = detail,
            },
            ct
        );
        return Result.Failure<SharedBanApplicationResult>(message, reason);
    }

    /// <summary>The recorded shape — a superset of ModerationService's action data (same JSON reader).</summary>
    private sealed class SharedBanActionData
    {
        public string Action { get; set; } = null!;
        public string TargetUserId { get; set; } = null!;
        public string Provider { get; set; } = AuthEnums.Platform.Twitch;
        public string? TargetUsername { get; set; }
        public string? Reason { get; set; }
        public string? Origin { get; set; }
        public Guid? OriginChannelId { get; set; }
    }

    /// <summary>The in-process SuperMod floor re-check (§5 footnote: never trust the gate alone).</summary>
    private async Task<Result> RequireSuperModAsync(
        Guid broadcasterId,
        Guid actorUserId,
        CancellationToken ct
    )
    {
        Result<int> level = await roles.ResolveEffectiveLevelAsync(actorUserId, broadcasterId, ct);
        if (level.IsFailure)
            return level;
        return (level.Value >= SuperModFloor) switch
        {
            true => Result.Success(),
            false => Result.Failure(
                "Shared-ban settings require the SuperMod tier or above.",
                "FORBIDDEN"
            ),
        };
    }

    private async Task<IReadOnlyList<SharedBanTrustedChannelDto>> TrustedListAsync(
        Guid broadcasterId,
        CancellationToken ct
    ) =>
        await db
            .SharedBanTrustedChannels.Where(t => t.BroadcasterId == broadcasterId)
            .Join(db.Channels, t => t.TrustedChannelId, c => c.Id, (t, c) => new { t, c })
            .OrderBy(joined => joined.t.CreatedAt)
            .Select(joined => new SharedBanTrustedChannelDto(
                joined.t.TrustedChannelId,
                joined.c.Name,
                joined.t.AddedByUserId,
                joined.t.CreatedAt
            ))
            .ToListAsync(ct);
}
