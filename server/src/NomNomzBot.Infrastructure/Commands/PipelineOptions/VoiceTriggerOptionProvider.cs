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
/// Supplies the asking channel's voice triggers for the <c>voice_trigger</c> picker kind. The label is the word the
/// trigger listens for, the saved value its id; the secondary text says whether it is on.
/// </summary>
internal sealed class VoiceTriggerOptionProvider(IVoiceTriggerService triggers)
    : IPipelineOptionProvider
{
    public PipelineActionFieldKind Kind => PipelineActionFieldKind.VoiceTrigger;

    public async Task<Result<PipelineOptionListResult>> GetOptionsAsync(
        Guid broadcasterId,
        PipelineOptionQuery request,
        CancellationToken ct = default
    )
    {
        Result<IReadOnlyList<VoiceTriggerDto>> read = await triggers.ListAsync(
            broadcasterId.ToString(),
            ct
        );
        if (read.IsFailure)
            return PipelineOptionPage.Unavailable(read.ErrorMessage!);

        return PipelineOptionPage.Of(
            read.Value.Select(trigger =>
                PipelineOptionPage.Switchable(
                    trigger.Id.ToString(),
                    trigger.Word,
                    trigger.IsEnabled
                )
            ),
            PipelineOptionPage.WithOwnedIdValue(request)
        );
    }
}
