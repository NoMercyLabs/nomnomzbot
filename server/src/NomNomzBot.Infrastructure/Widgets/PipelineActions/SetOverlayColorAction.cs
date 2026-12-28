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

using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Widgets.PipelineActions;

/// <summary>
/// Pipeline action <c>set_overlay_color</c>: sets the channel's one theme color for all overlays. An empty color
/// gives each overlay its own theme's color back.
/// Usage example: { "type": "set_overlay_color", "color": "#ff8800" }
/// </summary>
public sealed class SetOverlayColorAction(IChannelRegistry channels, IOverlayLookService look)
    : ICommandAction
{
    public string ActionType => "set_overlay_color";

    public LocalizedText Category => new("pipeline.category.widgets");

    public LocalizedText Description => new("pipeline.set_overlay_color.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "color",
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.set_overlay_color.color.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string color = action.GetText("color");
        if (color.Length > 0 && !OverlayThemeColorService.HexColor().IsMatch(color))
            return ActionResult.Failure(
                $"'{color}' is not a color. Write it as # and six characters, like #ff8800.",
                "VALIDATION_FAILED"
            );

        Result<OverlayThemeColor> saved = await look.SetThemeColorAsync(
            PipelineConfigChannel.Of(channels, ctx),
            new UpdateOverlayThemeColorRequest(color),
            ctx.CancellationToken
        );
        return saved.IsSuccess switch
        {
            true => ActionResult.Success("The overlay color is changed"),
            false => ActionResult.Failure(
                saved.ErrorMessage ?? "The overlay color is not changed.",
                saved.ErrorCode
            ),
        };
    }
}
