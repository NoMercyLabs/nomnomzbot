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
using NomNomzBot.Application.PickLists.Dtos;
using NomNomzBot.Application.PickLists.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.PickLists.PipelineActions;

/// <summary>
/// Pipeline action <c>change_pick_list</c>: adds one entry to a random response, or takes it out. The other
/// entries stay.
/// Usage example: { "type": "change_pick_list", "list": "snacks", "change": "add", "entry": "{args}" }
/// </summary>
public sealed class ChangePickListAction(IChannelRegistry channels, IPickListService lists)
    : ICommandAction
{
    public string ActionType => "change_pick_list";

    public LocalizedText Category => new("pipeline.category.pick_lists");

    public LocalizedText Description => new("pipeline.change_pick_list.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "list",
                PipelineActionFieldKind.PickList,
                Required: true,
                Description: new("pipeline.change_pick_list.list.help")
            ),
            new(
                "change",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: ["add", "remove"],
                Description: new("pipeline.change_pick_list.change.help")
            ),
            new(
                "entry",
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.change_pick_list.entry.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string list = action.GetText("list");
        string change = action.GetText("change").ToLowerInvariant();
        bool ready = list.Length > 0 && change is "add" or "remove";
        if (!ready)
            return ActionResult.Failure(
                "Choose a random response, and add or remove, in this step.",
                "VALIDATION_FAILED"
            );

        string entry = action.GetText("entry");
        // Words nobody typed after the command stay as written; they would end up in the list.
        if (entry.Length == 0 || entry.Contains("{args"))
            return ActionResult.Failure(
                "No entry was typed after the command.",
                "VALIDATION_FAILED"
            );

        Result<PickListDto> changed = await lists.ChangeEntryAsync(
            PipelineConfigChannel.Of(channels, ctx),
            list,
            entry,
            add: change == "add",
            ctx.CancellationToken
        );
        return changed.IsSuccess switch
        {
            true => ActionResult.Success($"Random response '{changed.Value.Name}' is up to date"),
            false => ActionResult.Failure(
                changed.ErrorMessage ?? "The random response is not changed.",
                changed.ErrorCode
            ),
        };
    }
}
