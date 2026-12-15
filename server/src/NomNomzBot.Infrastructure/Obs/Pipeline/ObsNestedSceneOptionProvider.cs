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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Pipeline;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;

namespace NomNomzBot.Infrastructure.Obs.Pipeline;

/// <summary>
/// Supplies the nested scenes of the channel's connected OBS for the <c>obs_nested_scene</c> picker kind: the scenes
/// the scene layout shows as a layer inside another scene. A plain source, a group and a scene that stands alone are
/// not listed. The secondary text names the scene that holds the layer. With OBS not connected the list is
/// unavailable, with the reason OBS gave.
/// </summary>
internal sealed class ObsNestedSceneOptionProvider : IPipelineOptionProvider
{
    private readonly IObsControlService _obs;

    public ObsNestedSceneOptionProvider(IObsControlService obs)
    {
        _obs = obs;
    }

    public PipelineActionFieldKind Kind => PipelineActionFieldKind.ObsNestedScene;

    public async Task<Result<PipelineOptionListResult>> GetOptionsAsync(
        Guid broadcasterId,
        PipelineOptionQuery request,
        CancellationToken ct = default
    )
    {
        Result<ObsSceneLayoutDto> layout = await _obs.GetSceneLayoutAsync(broadcasterId, ct);
        if (layout.IsFailure)
            return ObsOptionPage.Unavailable(layout.ErrorMessage!);

        HashSet<string> sceneNames = [.. layout.Value.Scenes.Select(s => s.Name)];
        IEnumerable<PipelineOption> options = layout
            .Value.Scenes.SelectMany(host =>
                host.Items.Where(i => !i.IsGroup && i.InputKind is null)
                    .Where(i => sceneNames.Contains(i.SourceName))
                    .Select(i => (Nested: i.SourceName, Host: host.Name))
            )
            .GroupBy(layer => layer.Nested)
            .Select(g => ObsOptionPage.Named(g.Key, $"in {g.First().Host}"));

        return ObsOptionPage.Of(options, request);
    }
}
