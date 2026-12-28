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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// Speech is one queue per streamer (PRODUCT-ALIGNMENT D1): a line from a linked Kick or YouTube chat runs on
/// the main channel. The request keeps the chat it came from in <see cref="TtsSpeakRequest.OriginChannelId"/>.
/// </summary>
public sealed class MainChannelTtsDispatchService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] ITtsDispatchService inner,
    IChannelRegistry channels,
    IApplicationDbContext db,
    ICurrentTenantService tenant
) : ITtsDispatchService
{
    public Task<Result<TtsDispatchOutcome>> RequestSpeakAsync(
        TtsSpeakRequest request,
        CancellationToken ct = default
    ) =>
        OnMainAsync(
            request.BroadcasterId,
            main => inner.RequestSpeakAsync(MoveTo(main, request), ct),
            ct
        );

    /// <summary>
    /// Runs next to other steps on the same database context and tenant, so it may not read or switch either
    /// here. A line that would need that is made at its own turn.
    /// </summary>
    public Task<TtsPreparation> PrepareSpeakAsync(
        TtsSpeakRequest request,
        CancellationToken ct = default
    )
    {
        if (channels.Get(request.BroadcasterId)?.ConfigBroadcasterId is not { } mainChannelId)
            return Task.FromResult(TtsPreparation.Skipped);

        bool switchesTenant =
            tenant.BroadcasterId is not null && mainChannelId != request.BroadcasterId;
        if (switchesTenant)
            return Task.FromResult(TtsPreparation.Skipped);

        return inner.PrepareSpeakAsync(MoveTo(mainChannelId, request), ct);
    }

    public Task<Result<TtsDispatchOutcome>> RequestPreparedSpeakAsync(
        TtsSpeakRequest request,
        TtsPreparedClip? prepared,
        CancellationToken ct = default
    ) =>
        OnMainAsync(
            request.BroadcasterId,
            main => inner.RequestPreparedSpeakAsync(MoveTo(main, request), prepared, ct),
            ct
        );

    public Task<string?> ResolveVoiceAsync(
        Guid broadcasterId,
        string requestedByTwitchUserId,
        string? voiceIdOverride,
        TtsSpeaker speaker = TtsSpeaker.Bot,
        CancellationToken ct = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main =>
                inner.ResolveVoiceAsync(
                    main,
                    requestedByTwitchUserId,
                    voiceIdOverride,
                    speaker,
                    ct
                ),
            ct
        );

    public Task<Result> ApproveAsync(
        Guid broadcasterId,
        Guid queueEntryId,
        Guid reviewedByUserId,
        CancellationToken ct = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main => inner.ApproveAsync(main, queueEntryId, reviewedByUserId, ct),
            ct
        );

    public Task<Result> RejectAsync(
        Guid broadcasterId,
        Guid queueEntryId,
        Guid reviewedByUserId,
        CancellationToken ct = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main => inner.RejectAsync(main, queueEntryId, reviewedByUserId, ct),
            ct
        );

    public Task<Result<PagedList<TtsQueueEntryDto>>> GetPendingQueueAsync(
        Guid broadcasterId,
        int page,
        int pageSize,
        CancellationToken ct = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main => inner.GetPendingQueueAsync(main, page, pageSize, ct),
            ct
        );

    public Task<Result<TtsHeldLine>> FindHeldLineAsync(
        Guid broadcasterId,
        TtsHeldLineQuery wanted,
        CancellationToken ct = default
    ) => OnMainAsync(broadcasterId, main => inner.FindHeldLineAsync(main, wanted, ct), ct);

    private static TtsSpeakRequest MoveTo(Guid main, TtsSpeakRequest request) =>
        request with
        {
            BroadcasterId = main,
            OriginChannelId = request.OriginChannelId ?? request.BroadcasterId,
        };

    private Task<T> OnMainAsync<T>(
        Guid broadcasterId,
        Func<Guid, Task<T>> run,
        CancellationToken ct
    )
    {
        if (channels.Get(broadcasterId)?.ConfigBroadcasterId == broadcasterId)
            return run(broadcasterId);

        return LinkedChannelRun.RunAsync(
            tenant,
            db,
            broadcasterId,
            async () => await run(await ConfigOwner.ResolveAsync(channels, db, broadcasterId, ct)),
            ct
        );
    }
}
