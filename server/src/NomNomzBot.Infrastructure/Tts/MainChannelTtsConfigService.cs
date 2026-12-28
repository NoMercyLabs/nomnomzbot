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
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// Speech has one set of settings per streamer (PRODUCT-ALIGNMENT D1): a linked Kick or YouTube channel reads
/// and saves those of the main channel.
/// </summary>
public sealed class MainChannelTtsConfigService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] ITtsConfigService inner,
    IChannelRegistry channels,
    IApplicationDbContext db,
    ICurrentTenantService tenant
) : ITtsConfigService
{
    public Task<Result<TtsConfigDto>> GetConfigAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main => inner.GetConfigAsync(main, cancellationToken),
            cancellationToken
        );

    public Task<Result<TtsConfigDto>> UpdateConfigAsync(
        Guid broadcasterId,
        UpdateTtsConfigDto request,
        CancellationToken cancellationToken = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main => inner.UpdateConfigAsync(main, request, cancellationToken),
            cancellationToken
        );

    public Task<Result<TtsConfigDto>> GetDefaultConfigAsync(
        CancellationToken cancellationToken = default
    ) => inner.GetDefaultConfigAsync(cancellationToken);

    public Task<Result<TtsConfigDto>> ResetConfigAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main => inner.ResetConfigAsync(main, cancellationToken),
            cancellationToken
        );

    public Task<Result<TtsConfigDto>> SetByokKeyAsync(
        Guid broadcasterId,
        string provider,
        SetTtsByokKeyDto request,
        CancellationToken cancellationToken = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main => inner.SetByokKeyAsync(main, provider, request, cancellationToken),
            cancellationToken
        );

    public Task<Result<TtsConfigDto>> ClearByokKeyAsync(
        Guid broadcasterId,
        string provider,
        CancellationToken cancellationToken = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main => inner.ClearByokKeyAsync(main, provider, cancellationToken),
            cancellationToken
        );

    public Task<Result<PagedList<TtsVoiceDto>>> SearchVoicesAsync(
        TtsVoiceQuery query,
        CancellationToken cancellationToken = default
    ) => inner.SearchVoicesAsync(query, cancellationToken);

    public Task<Result<PagedList<TtsVoiceDto>>> SearchOwnVoicesAsync(
        Guid broadcasterId,
        TtsVoiceQuery query,
        CancellationToken cancellationToken = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main => inner.SearchOwnVoicesAsync(main, query, cancellationToken),
            cancellationToken
        );

    public Task<Result<TtsTestResultDto>> TestVoiceAsync(
        Guid broadcasterId,
        TtsTestRequestDto request,
        CancellationToken cancellationToken = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main => inner.TestVoiceAsync(main, request, cancellationToken),
            cancellationToken
        );

    public Task<Result<UserTtsVoiceDto>> GetUserVoiceAsync(
        Guid broadcasterId,
        string platform,
        string userId,
        CancellationToken cancellationToken = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main => inner.GetUserVoiceAsync(main, platform, userId, cancellationToken),
            cancellationToken
        );

    public Task<Result<UserTtsVoiceDto>> SetUserVoiceAsync(
        Guid broadcasterId,
        string platform,
        string userId,
        SetUserVoiceDto request,
        CancellationToken cancellationToken = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main => inner.SetUserVoiceAsync(main, platform, userId, request, cancellationToken),
            cancellationToken
        );

    public Task<Result<TtsVoiceImportResultDto>> ImportUserVoiceAssignmentsAsync(
        Guid broadcasterId,
        IReadOnlyList<TtsVoiceAssignmentRowDto> rows,
        bool createMissing = false,
        CancellationToken cancellationToken = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main =>
                inner.ImportUserVoiceAssignmentsAsync(main, rows, createMissing, cancellationToken),
            cancellationToken
        );

    public Task<Result> ClearUserVoiceAsync(
        Guid broadcasterId,
        string platform,
        string userId,
        CancellationToken cancellationToken = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main => inner.ClearUserVoiceAsync(main, platform, userId, cancellationToken),
            cancellationToken
        );

    public Task<Result<UserTtsVoiceDto>> SetOwnVoiceAsync(
        Guid broadcasterId,
        string platform,
        string viewerUserId,
        SetUserVoiceDto request,
        CancellationToken cancellationToken = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main =>
                inner.SetOwnVoiceAsync(main, platform, viewerUserId, request, cancellationToken),
            cancellationToken
        );

    public Task<Result<UserTtsVoiceDto?>> GetOwnVoiceAsync(
        Guid broadcasterId,
        string platform,
        string viewerUserId,
        CancellationToken cancellationToken = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main => inner.GetOwnVoiceAsync(main, platform, viewerUserId, cancellationToken),
            cancellationToken
        );

    public Task<Result> ClearOwnVoiceAsync(
        Guid broadcasterId,
        string platform,
        string viewerUserId,
        CancellationToken cancellationToken = default
    ) =>
        OnMainAsync(
            broadcasterId,
            main => inner.ClearOwnVoiceAsync(main, platform, viewerUserId, cancellationToken),
            cancellationToken
        );

    private Task<T> OnMainAsync<T>(
        Guid broadcasterId,
        Func<Guid, Task<T>> run,
        CancellationToken ct
    ) =>
        LinkedChannelRun.RunAsync(
            tenant,
            db,
            broadcasterId,
            async () => await run(await ConfigOwner.ResolveAsync(channels, db, broadcasterId, ct)),
            ct
        );
}
