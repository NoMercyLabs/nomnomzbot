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

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <inheritdoc />
public sealed class MassBanConsentService : IMassBanConsentService
{
    private const int MaxTargets = 1000;
    private const int MaxReasonLength = 500;
    private const int MaxNoteLength = 500;
    private const int MaxNoticesScanned = 50;
    private static readonly TimeSpan NoticeGiveUpAfter = TimeSpan.FromMinutes(10);

    private readonly MassBanChannelPlanner _planner;
    private readonly IOperatorModeratedChannelResolver _channels;
    private readonly IApplicationDbContext _db;
    private readonly IBuiltinResponseComposer _composer;
    private readonly IChatProvider _chat;
    private readonly MassBanLiveChannels _liveChannels;
    private readonly TimeProvider _clock;
    private readonly ILogger<MassBanConsentService> _logger;

    public MassBanConsentService(
        MassBanChannelPlanner planner,
        IOperatorModeratedChannelResolver channels,
        IApplicationDbContext db,
        IBuiltinResponseComposer composer,
        IChatProvider chat,
        MassBanLiveChannels liveChannels,
        TimeProvider clock,
        ILogger<MassBanConsentService> logger
    )
    {
        _planner = planner;
        _channels = channels;
        _db = db;
        _composer = composer;
        _chat = chat;
        _liveChannels = liveChannels;
        _clock = clock;
        _logger = logger;
    }

    public async Task<Result<IReadOnlyList<MassBanChannelPreview>>> PreviewAsync(
        Guid operatorUserId,
        MassBanScope scope,
        CancellationToken ct = default
    )
    {
        Result<IReadOnlyList<MassBanChannelPlan>> plan = await _planner.PlanAsync(
            operatorUserId,
            scope,
            ct: ct
        );
        if (plan.IsFailure)
            return plan.WithValue<IReadOnlyList<MassBanChannelPreview>>(default!);

        return Result.Success<IReadOnlyList<MassBanChannelPreview>>([
            .. plan.Value.Select(p => new MassBanChannelPreview(
                p.Channel.BroadcasterId,
                p.Channel.BroadcasterLogin,
                p.Status,
                p.OptIn,
                p.IsOwnChannel,
                p.IsAttacked,
                p.IsLive,
                p.ServedChannel is not null
            )),
        ]);
    }

    public async Task<Result<MassBanSweepResult>> RequestAsync(
        Guid operatorUserId,
        string operatorDisplayName,
        IReadOnlyList<MassBanTarget> targets,
        MassBanScope scope,
        CancellationToken ct = default
    )
    {
        Result<List<MassBanTarget>> cleaned = Clean(targets);
        if (cleaned.IsFailure)
            return cleaned.WithValue<MassBanSweepResult>(default!);

        Result<IReadOnlyList<MassBanChannelPlan>> plan = await _planner.PlanAsync(
            operatorUserId,
            scope,
            [.. cleaned.Value.Select(t => t.TwitchUserId)],
            ct
        );
        if (plan.IsFailure)
            return plan.WithValue<MassBanSweepResult>(default!);

        DateTime now = _clock.GetUtcNow().UtcDateTime;
        List<(MassBanChannelPlan Plan, MassBanBatch? Batch)> rows = [];
        foreach (MassBanChannelPlan channel in plan.Value)
        {
            MassBanBatch? batch = channel switch
            {
                { IsIncluded: true } => NewBatch(
                    operatorUserId,
                    operatorDisplayName,
                    channel,
                    cleaned.Value,
                    now
                ),
                { HeldByUs.Count: > 0 } => NoteAsHeld(
                    NewBatch(
                        operatorUserId,
                        operatorDisplayName,
                        channel,
                        [.. cleaned.Value.Where(t => channel.HeldByUs.Contains(t.TwitchUserId))],
                        now
                    )
                ),
                _ => null,
            };
            if (batch is not null)
                _db.MassBanBatches.Add(batch);
            rows.Add((channel, batch));
        }
        await _db.SaveChangesAsync(ct);

        // The notices are not sent here: SendPendingNoticesAsync sends them in the background at the chat rate.
        return Result.Success(
            new MassBanSweepResult([
                .. rows.Select(row => new MassBanChannelOutcome(
                    row.Plan.Channel.BroadcasterLogin,
                    row.Plan.Status,
                    row.Plan.IsIncluded ? cleaned.Value.Count : 0
                )),
            ])
        );
    }

    // Finished from the start: no hold, no notice and no call. It only lets the older list or nuke hand over.
    private static MassBanBatch NoteAsHeld(MassBanBatch batch)
    {
        batch.CompletedAt = batch.RequestedAt;
        foreach (MassBanBatchTarget target in batch.Targets)
            target.NoteAsHeld(batch.RequestedAt);
        return batch;
    }

    public async Task<int> SendPendingNoticesAsync(CancellationToken ct = default)
    {
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        DateTime windowStart = now - MassBanNoticePacer.Window;
        int free = MassBanNoticePacer.FreeSlots(
            await _db.MassBanBatches.CountAsync(b => b.NoticeSentAt > windowStart, ct)
        );
        if (free == 0)
            return 0;

        DateTime giveUpBefore = now - NoticeGiveUpAfter;
        // A notice the chat refused stays unstamped and is tried again each pass, for ten minutes; the oldest go first.
        var pending = await _db
            .MassBanBatches.Where(b =>
                b.NoticeSentAt == null
                && b.ChannelId != null
                && b.CompletedAt == null
                && b.DeclinedAt == null
                && b.RequestedAt >= giveUpBefore
            )
            .OrderBy(b => b.RequestedAt)
            .Take(MaxNoticesScanned)
            .Select(b => new { Batch = b, Accounts = b.Targets.Count })
            .ToListAsync(ct);
        if (pending.Count == 0)
            return 0;

        List<MassBanBatch> batches = [.. pending.Select(p => p.Batch)];
        HashSet<string>? live = await LiveHeldChannelsAsync(batches, ct);
        List<Guid> channelIds = [.. batches.Select(b => b.ChannelId).OfType<Guid>()];
        Dictionary<Guid, Channel> channels = await _db
            .Channels.Where(c => channelIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);

        int sent = 0;
        foreach (var row in pending)
        {
            if (sent == free)
                break;
            if (
                row.Batch.ChannelId is not { } channelId
                || !channels.TryGetValue(channelId, out Channel? channel)
            )
                continue;

            string slot = NoticeSlot(row.Batch, live);
            if (await SendNoticeAsync(channel, row.Batch, row.Accounts, slot, ct))
                sent++;
        }

        return sent;
    }

    // The channels among the held batches that are live now. Null when Twitch cannot say: a held batch then
    // counts as live, the same safe side the executor takes.
    private async Task<HashSet<string>?> LiveHeldChannelsAsync(
        List<MassBanBatch> batches,
        CancellationToken ct
    )
    {
        List<string> held =
        [
            .. batches
                .Where(b => b is { HoldWhileLive: true, ApprovedAt: null })
                .Select(b => b.ChannelTwitchId),
        ];
        if (held.Count == 0)
            return [];

        Result<HashSet<string>> lookup = await _liveChannels.FindLiveAsync(held, ct);
        return lookup.IsSuccess ? lookup.Value : null;
    }

    // A batch that waits for the streamer's yes asks for it; every other batch says who started it.
    private static string NoticeSlot(MassBanBatch batch, HashSet<string>? live)
    {
        bool awaiting =
            batch is { HoldWhileLive: true, ApprovedAt: null }
            && (live is null || live.Contains(batch.ChannelTwitchId));
        return (awaiting, batch.Action == MassBanAction.Ban) switch
        {
            (true, _) => BuiltinResponseSlots.MassBan.Request,
            (false, true) => BuiltinResponseSlots.MassBan.Started,
            (false, false) => BuiltinResponseSlots.MassBan.StartedRestrict,
        };
    }

    public async Task<Result<MassBanSweepResult>> RequestConfirmedAsync(
        Guid operatorUserId,
        string operatorDisplayName,
        IReadOnlyList<MassBanTarget> targets,
        MassBanScope scope,
        int? confirmedCount,
        CancellationToken ct = default
    )
    {
        Result<List<MassBanTarget>> cleaned = Clean(targets);
        if (cleaned.IsFailure)
            return cleaned.WithValue<MassBanSweepResult>(default!);

        if (confirmedCount is null)
            return Result.Failure<MassBanSweepResult>(
                "Confirm the number of accounts to ban first.",
                "VALIDATION_FAILED"
            );
        if (confirmedCount != cleaned.Value.Count)
            return Result.Failure<MassBanSweepResult>(
                $"The list now holds {cleaned.Value.Count} accounts, not the {confirmedCount} you confirmed. Check it and confirm again.",
                "CONFLICT"
            );

        return await RequestAsync(operatorUserId, operatorDisplayName, targets, scope, ct);
    }

    public Task<MassBanDecision> ApproveAsync(
        Guid channelId,
        string decidedByDisplayName,
        CancellationToken ct = default
    ) => DecideAsync(channelId, decidedByDisplayName, MassBanDecisionStatus.Approved, ct);

    public Task<MassBanDecision> DeclineAsync(
        Guid channelId,
        string decidedByDisplayName,
        CancellationToken ct = default
    ) => DecideAsync(channelId, decidedByDisplayName, MassBanDecisionStatus.Declined, ct);

    public async Task<Result<ModeratorMassBanOptInRecord>> OptInChannelAsync(
        Guid operatorUserId,
        string broadcasterLogin,
        string note,
        CancellationToken ct = default
    )
    {
        string trimmed = note.Trim();
        if (trimmed.Length == 0)
            return Result.Failure<ModeratorMassBanOptInRecord>(
                "Say where the streamer's permission came from.",
                "VALIDATION_FAILED"
            );
        if (trimmed.Length > MaxNoteLength)
            trimmed = trimmed[..MaxNoteLength];

        // Only a channel Twitch lists this moderator on can be opted in: the ban rides their moderator token.
        Result<IReadOnlyList<TwitchModeratedChannel>> moderated = await _channels.ResolveAsync(
            operatorUserId,
            ct
        );
        if (moderated.IsFailure)
            return moderated.WithValue<ModeratorMassBanOptInRecord>(default!);
        TwitchModeratedChannel? channel = moderated.Value.FirstOrDefault(c =>
            string.Equals(c.BroadcasterLogin, broadcasterLogin, StringComparison.OrdinalIgnoreCase)
        );
        if (channel is null)
            return Result.Failure<ModeratorMassBanOptInRecord>(
                "You are not a moderator of that channel on Twitch.",
                "NOT_FOUND"
            );
        if ((await _planner.FindDecidedByStreamerAsync([channel.BroadcasterId], ct)).Count > 0)
            return Result.Failure<ModeratorMassBanOptInRecord>(
                "This streamer uses the bot, so only they can switch mass bans on for their channel.",
                "FORBIDDEN"
            );

        ModeratorMassBanOptIn? existing = await _db.ModeratorMassBanOptIns.FirstOrDefaultAsync(
            o =>
                o.OperatorUserId == operatorUserId
                && o.BroadcasterTwitchId == channel.BroadcasterId,
            ct
        );
        ModeratorMassBanOptIn optIn =
            existing
            ?? new ModeratorMassBanOptIn
            {
                OperatorUserId = operatorUserId,
                BroadcasterTwitchId = channel.BroadcasterId,
            };
        optIn.BroadcasterLogin = channel.BroadcasterLogin;
        optIn.Note = trimmed;
        optIn.RecordedAt = _clock.GetUtcNow().UtcDateTime;
        if (existing is null)
            _db.ModeratorMassBanOptIns.Add(optIn);
        await _db.SaveChangesAsync(ct);
        return Result.Success(ToRecord(optIn));
    }

    public async Task<bool> RemoveOptInAsync(
        Guid operatorUserId,
        string broadcasterLogin,
        CancellationToken ct = default
    )
    {
        List<ModeratorMassBanOptIn> rows = await _db
            .ModeratorMassBanOptIns.Where(o =>
                o.OperatorUserId == operatorUserId
                && o.BroadcasterLogin.ToLower() == broadcasterLogin.ToLower()
            )
            .ToListAsync(ct);
        if (rows.Count == 0)
            return false;
        _db.ModeratorMassBanOptIns.RemoveRange(rows);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<MassBanBatchReport>> ListBatchesAsync(
        Guid operatorUserId,
        CancellationToken ct = default
    )
    {
        List<MassBanBatch> batches = await _db
            .MassBanBatches.AsNoTracking()
            .Include(b => b.Targets)
            .Where(b =>
                b.OperatorUserId == operatorUserId
                // A streamer sees every batch made in their own channels, whoever started it.
                || _db.Channels.Any(c => c.Id == b.ChannelId && c.OwnerUserId == operatorUserId)
            )
            .OrderByDescending(b => b.RequestedAt)
            .Take(50)
            .ToListAsync(ct);

        return
        [
            .. batches.Select(b => new MassBanBatchReport(
                b.Id,
                b.ChannelLogin,
                b.OperatorDisplayName,
                b.OperatorUserId == operatorUserId,
                b.RequestedAt,
                b.CompletedAt,
                b.Targets.Count,
                b.Targets.Count(t => t.Banned),
                b.Targets.Count(t => TargetStatus(t) == MassBanTargetStatus.Failed),
                b.Targets.Count(t => t.ProcessedAt == null && t.Attempts > 0),
                b.Targets.Count(t => t.ProcessedAt == null && t.Attempts == 0),
                [
                    .. b
                        .Targets.Where(t => TargetStatus(t) != MassBanTargetStatus.Banned)
                        .Select(t => new MassBanTargetReport(
                            t.TwitchUserId,
                            TargetStatus(t),
                            t.Attempts,
                            t.Error,
                            t.NextAttemptAt
                        )),
                ]
            )),
        ];
    }

    private static string TargetStatus(MassBanBatchTarget target) =>
        target switch
        {
            { ProcessedAt: null, Attempts: > 0 } => MassBanTargetStatus.Retrying,
            { ProcessedAt: null } => MassBanTargetStatus.Waiting,
            { Banned: true, NextAttemptAt: not null } => MassBanTargetStatus.TakingBack,
            { Banned: true, Error: null or MassBanTargetMark.HeldBefore } =>
                MassBanTargetStatus.Banned,
            { Banned: true } => MassBanTargetStatus.TakeBackFailed,
            { Error: null } => MassBanTargetStatus.Free,
            { Error: { } note } when MassBanTargetMark.Released.Contains(note) =>
                MassBanTargetStatus.Free,
            _ => MassBanTargetStatus.Failed,
        };

    public async Task<IReadOnlyList<ModeratorMassBanOptInRecord>> ListOptInsAsync(
        Guid operatorUserId,
        CancellationToken ct = default
    )
    {
        List<ModeratorMassBanOptIn> rows = await _db
            .ModeratorMassBanOptIns.AsNoTracking()
            .Where(o => o.OperatorUserId == operatorUserId)
            .OrderBy(o => o.BroadcasterLogin)
            .ToListAsync(ct);
        return [.. rows.Select(ToRecord)];
    }

    private static ModeratorMassBanOptInRecord ToRecord(ModeratorMassBanOptIn o) =>
        new(o.BroadcasterTwitchId, o.BroadcasterLogin, o.Note, o.RecordedAt);

    // One row per account, a numeric Twitch id each, and a reason Twitch accepts.
    private static Result<List<MassBanTarget>> Clean(IReadOnlyList<MassBanTarget> targets)
    {
        List<MassBanTarget> distinct =
        [
            .. targets
                .DistinctBy(t => t.TwitchUserId)
                .Select(t =>
                    t with
                    {
                        Reason = (t.Reason.Length > MaxReasonLength) switch
                        {
                            true => t.Reason[..MaxReasonLength],
                            false => t.Reason,
                        },
                    }
                ),
        ];
        if (distinct.Count is 0 or > MaxTargets)
            return Result.Failure<List<MassBanTarget>>(
                $"A mass ban takes 1 to {MaxTargets} accounts.",
                "VALIDATION_FAILED"
            );
        if (distinct.Any(t => t.TwitchUserId.Length == 0 || !t.TwitchUserId.All(char.IsAsciiDigit)))
            return Result.Failure<List<MassBanTarget>>(
                "Every account must be a numeric Twitch user id.",
                "VALIDATION_FAILED"
            );
        return Result.Success(distinct);
    }

    private static MassBanBatch NewBatch(
        Guid operatorUserId,
        string operatorDisplayName,
        MassBanChannelPlan channel,
        IReadOnlyList<MassBanTarget> targets,
        DateTime now
    ) =>
        new()
        {
            OperatorUserId = operatorUserId,
            OperatorDisplayName = operatorDisplayName,
            ChannelTwitchId = channel.Channel.BroadcasterId,
            ChannelLogin = channel.Channel.BroadcasterLogin,
            ChannelId = channel.ServedChannel?.Id,
            HoldWhileLive = channel.HoldsWhileLive,
            Action = channel.Action,
            RequestedAt = now,
            Targets =
            [
                .. targets.Select(t => new MassBanBatchTarget
                {
                    TwitchUserId = t.TwitchUserId,
                    // A reason can accuse someone, so it never leaves the moderator's own channel.
                    Reason = channel.IsOwnChannel ? t.Reason : string.Empty,
                }),
            ],
        };

    // The one place a mass-ban notice goes out: attacked, own and other channels all pass through here, and a
    // notice that was accepted stamps the batch so the executor and a repeat call know it was sent.
    private async Task<bool> SendNoticeAsync(
        Channel channel,
        MassBanBatch batch,
        int count,
        string slot,
        CancellationToken ct
    )
    {
        string message = await _composer.ComposeAsync(
            new BuiltinResponseRequest
            {
                BroadcasterId = channel.Id,
                Personality = channel.Personality,
                BuiltinKey = BuiltinResponseSlots.MassBan.Key,
                Slot = slot,
                NeutralFallback =
                    ToneTemplateCatalog.ShippedTemplate(BuiltinResponseSlots.MassBan.Key, slot)
                    ?? string.Empty,
                Variables = new Dictionary<string, string>
                {
                    ["massban.channel"] = channel.Name,
                    ["massban.moderator"] = batch.OperatorDisplayName,
                    ["massban.count"] = count.ToString(CultureInfo.InvariantCulture),
                    ["prefix"] = channel.CommandPrefix,
                },
            },
            ct
        );

        if (batch.NoticeSentAt is not null)
            return true;

        bool sent = message.Length > 0 && await _chat.SendMessageAsync(channel.Id, message, ct);
        if (!sent)
        {
            _logger.LogWarning(
                "Mass-ban notice was not accepted in channel {Channel}; its bans wait for the stream to end",
                channel.Name
            );
            return false;
        }

        batch.NoticeSentAt = _clock.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    private async Task<MassBanDecision> DecideAsync(
        Guid channelId,
        string decidedByDisplayName,
        MassBanDecisionStatus decision,
        CancellationToken ct
    )
    {
        List<MassBanBatch> open = await _db
            .MassBanBatches.Include(b => b.Targets)
            .Where(b =>
                b.ChannelId == channelId
                && b.HoldWhileLive
                && b.CompletedAt == null
                && b.ApprovedAt == null
                && b.DeclinedAt == null
            )
            .ToListAsync(ct);
        if (open.Count == 0)
            return new(MassBanDecisionStatus.NothingPending, 0);

        DateTime now = _clock.GetUtcNow().UtcDateTime;
        foreach (MassBanBatch batch in open)
        {
            batch.DecidedByDisplayName = decidedByDisplayName;
            if (decision == MassBanDecisionStatus.Approved)
                batch.ApprovedAt = now;
            else
                batch.DeclinedAt = now;
        }
        await _db.SaveChangesAsync(ct);

        int accounts = open.SelectMany(b => b.Targets)
            .Where(t => t.ProcessedAt == null)
            .Select(t => t.TwitchUserId)
            .Distinct()
            .Count();
        return new(decision, accounts);
    }
}
