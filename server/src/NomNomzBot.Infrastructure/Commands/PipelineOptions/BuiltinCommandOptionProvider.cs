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
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Pipeline;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Commands.PipelineOptions;

/// <summary>
/// Supplies the built-in commands the asking channel can switch for the <c>builtin_command</c> picker kind. The
/// saved value is the built-in's key. A built-in that is always on is left out, because no one can switch it.
/// </summary>
internal sealed class BuiltinCommandOptionProvider : IPipelineOptionProvider
{
    private readonly IBuiltinCommandService _builtins;

    public BuiltinCommandOptionProvider(IBuiltinCommandService builtins)
    {
        _builtins = builtins;
    }

    public PipelineActionFieldKind Kind => PipelineActionFieldKind.BuiltinCommand;

    public async Task<Result<PipelineOptionListResult>> GetOptionsAsync(
        Guid broadcasterId,
        PipelineOptionQuery request,
        CancellationToken ct = default
    )
    {
        Result<IReadOnlyList<BuiltinCommandDto>> read = await _builtins.ListAsync(
            broadcasterId.ToString(),
            ct
        );
        if (read.IsFailure)
            return PipelineOptionPage.Unavailable(read.ErrorMessage!);

        return PipelineOptionPage.Of(
            read.Value.Where(builtin => builtin is { IsReserved: false, IsAlwaysOn: false })
                .Select(builtin =>
                    PipelineOptionPage.Switchable(
                        builtin.BuiltinKey,
                        builtin.Name,
                        builtin.IsEnabled
                    )
                ),
            request
        );
    }
}
