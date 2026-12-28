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

using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Pipeline;

namespace NomNomzBot.Application.AutomationApi.Services;

/// <summary>The choices of a step field for an automation key, such as the channel's rewards.</summary>
public interface IAutomationStepOptionService
{
    /// <summary>
    /// The choices of one kind (a field's <c>optionsFrom</c>), from the streamer's main channel. Fails with
    /// <c>VALIDATION_FAILED</c> for a kind that has no choices, and with <c>FORBIDDEN</c> when no step this key
    /// can run now has such a field or its maker lost the right of those steps.
    /// </summary>
    Task<Result<PipelineOptionListResult>> ListAsync(
        AutomationPrincipal principal,
        string kindName,
        PipelineOptionQuery query,
        CancellationToken ct = default
    );
}
