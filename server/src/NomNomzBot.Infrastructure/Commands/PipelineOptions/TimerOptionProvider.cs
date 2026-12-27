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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Pipeline;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Commands.PipelineOptions;

/// <summary>
/// Supplies the asking channel's timers for the <c>timer</c> picker kind. The saved value is the timer id; the
/// secondary text says whether the timer is on. A timer that is off can be picked: a step switches it on.
/// </summary>
internal sealed class TimerOptionProvider : IPipelineOptionProvider
{
    private readonly ITimerManagementService _timers;

    public TimerOptionProvider(ITimerManagementService timers)
    {
        _timers = timers;
    }

    public PipelineActionFieldKind Kind => PipelineActionFieldKind.Timer;

    public async Task<Result<PipelineOptionListResult>> GetOptionsAsync(
        Guid broadcasterId,
        PipelineOptionQuery request,
        CancellationToken ct = default
    )
    {
        Result<IReadOnlyList<TimerListItem>> read = await PipelineOptionPage.ReadAllAsync(page =>
            _timers.ListAsync(broadcasterId.ToString(), page, ct)
        );
        if (read.IsFailure)
            return PipelineOptionPage.Unavailable(read.ErrorMessage!);

        return PipelineOptionPage.Of(
            read.Value.Select(timer =>
                PipelineOptionPage.Switchable(timer.Id.ToString(), timer.Name, timer.IsEnabled)
            ),
            PipelineOptionPage.WithOwnedIdValue(request)
        );
    }
}
