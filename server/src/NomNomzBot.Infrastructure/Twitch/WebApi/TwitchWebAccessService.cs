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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch.WebApi;

namespace NomNomzBot.Infrastructure.Twitch.WebApi;

/// <inheritdoc />
public sealed class TwitchWebAccessService(
    ITwitchWebTokenStore tokens,
    ITwitchWebCapabilityHealth health,
    ITwitchWebApiGateway gateway
) : ITwitchWebAccessService
{
    public async Task<Result<TwitchWebAccessDto>> GetAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    ) =>
        Result.Success(
            new TwitchWebAccessDto(
                await tokens.HasTokenAsync(broadcasterId, cancellationToken),
                await health.ListAsync(broadcasterId, cancellationToken)
            )
        );

    public async Task<Result<TwitchWebAccessDto>> SaveTokenAsync(
        Guid broadcasterId,
        Guid ownerUserId,
        string token,
        CancellationToken cancellationToken = default
    )
    {
        string trimmed = token.Trim();
        if (trimmed.Length == 0)
            return Result.Failure<TwitchWebAccessDto>("Enter a token.", "VALIDATION_FAILED");

        Result saved = await tokens.SaveAsync(
            broadcasterId,
            ownerUserId,
            trimmed,
            cancellationToken
        );
        if (saved.IsFailure)
            return saved.WithValue<TwitchWebAccessDto>(default!);

        await health.ResetAsync(broadcasterId, cancellationToken);
        foreach (string capability in TwitchWebCapabilities.All)
            await gateway.ProbeAsync(broadcasterId, capability, cancellationToken);

        return await GetAsync(broadcasterId, cancellationToken);
    }

    public async Task<Result<TwitchWebAccessDto>> RemoveTokenAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        Result removed = await tokens.RemoveAsync(broadcasterId, cancellationToken);
        if (removed.IsFailure)
            return removed.WithValue<TwitchWebAccessDto>(default!);

        await health.ResetAsync(broadcasterId, cancellationToken);
        return await GetAsync(broadcasterId, cancellationToken);
    }
}
