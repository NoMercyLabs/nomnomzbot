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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Obs.Transport;
using NomNomzBot.Infrastructure.Platform.Security;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>The real OBS control service behind the real broadcast guard, for one channel and one helper.</summary>
internal static class GuardedObs
{
    private const string BroadcastRight = "obs:control:broadcast";
    public static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000d020");
    public static readonly Guid Helper = Guid.Parse("0192a000-0000-7000-8000-00000000d021");
    public static readonly OutboundSanctionAccessor Sanctions = new();

    public static ObsControlService Build(RecordingObs obs, bool mayBroadcast)
    {
        IActionAuthorizationService authorization = Substitute.For<IActionAuthorizationService>();
        authorization
            .AuthorizeActionAsync(Helper, Channel, BroadcastRight, Arg.Any<CancellationToken>())
            .Returns(Result.Success(mayBroadcast));
        ServiceProvider provider = new ServiceCollection()
            .AddSingleton(authorization)
            .BuildServiceProvider();
        return new(
            new BroadcastGuardedObsTransport(
                obs,
                new(Sanctions, provider.GetRequiredService<IServiceScopeFactory>())
            )
        );
    }

    public static OutboundSanction HelperAction() =>
        OutboundSanction.UserAction("obs:control", Helper);
}

/// <summary>Stands where OBS stands: keeps each request that got through.</summary>
internal sealed class RecordingObs : IObsTransport
{
    public List<string> Received { get; } = [];

    public Task<Result<ObsResponse>> SendAsync(
        Guid broadcasterId,
        Guid commandId,
        ObsRequest request,
        CancellationToken ct = default
    )
    {
        Received.Add(request.RequestType);
        return Task.FromResult(Result.Success(new ObsResponse(true, null, null)));
    }

    public Task<Result<IReadOnlyList<ObsResponse>>> SendBatchAsync(
        Guid broadcasterId,
        Guid commandId,
        ObsRequestBatch batch,
        CancellationToken ct = default
    )
    {
        Received.AddRange(batch.Requests.Select(request => request.RequestType));
        IReadOnlyList<ObsResponse> responses =
        [
            .. batch.Requests.Select(_ => new ObsResponse(true, null, null)),
        ];
        return Task.FromResult(Result.Success(responses));
    }
}
