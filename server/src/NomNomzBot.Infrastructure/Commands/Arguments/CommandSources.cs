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

using NomNomzBot.Domain.Commands.Entities;

namespace NomNomzBot.Infrastructure.Commands.Arguments;

/// <summary>
/// Everything a channel's commands are made of: its enabled commands and pipelines, the enabled steps by pipeline
/// id, the lines of its pick lists by name, and what each of its scripts reads, by script id.
/// </summary>
internal sealed record CommandSources(
    IReadOnlyDictionary<Guid, Command> Commands,
    IReadOnlyDictionary<Guid, Pipeline> Pipelines,
    ILookup<Guid, PipelineStep> Steps,
    IReadOnlyDictionary<string, IReadOnlyList<string>> PickLists,
    IReadOnlyDictionary<Guid, ArgumentReads> Scripts
);
