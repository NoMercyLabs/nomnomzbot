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
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.PickLists.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.PickLists.PipelineActions;

/// <summary>
/// Pipeline action <c>pick_from_list</c> — draws one random entry from a named pick list, resolves the entry
/// through <see cref="ITemplateResolver"/>, and stores the RESOLVED text in a pipeline variable (default
/// <c>pick</c>) for later steps to reference as <c>{pick}</c> (single braces — that is what
/// <c>TemplateResolver</c>'s variable pattern matches; a doubled brace does not resolve). Resolving before storing matters twice over:
/// the engine's substitution is single-pass, so a stored entry like <c>"{user} is {list.pick.adjectives}"</c>
/// would otherwise stay literal when a later step substitutes <c>{pick}</c>; and it makes the block's promise
/// real — one pick is rolled ONCE, fully resolved (nested <c>{list.pick.*}</c>, <c>{user}</c>, grammar vars),
/// and reused verbatim across every later step (a bare <c>{list.pick.name}</c> re-rolls on every occurrence).
/// Fails with the service's reason when the list is missing/empty, so the pipeline log is truthful.
/// </summary>
public sealed class PickFromListAction : ICommandAction
{
    private readonly IPickListService _lists;
    private readonly ITemplateResolver _resolver;
    private readonly IChannelRegistry _channels;

    public PickFromListAction(
        IPickListService lists,
        ITemplateResolver resolver,
        IChannelRegistry channels
    )
    {
        _lists = lists;
        _resolver = resolver;
        _channels = channels;
    }

    public string ActionType => "pick_from_list";

    public LocalizedText Category => new("pipeline.category.pick_lists");

    public LocalizedText Description => new("pipeline.pick_from_list.description");
    public bool ResolvesOwnTemplates => true;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "list",
                PipelineActionFieldKind.PickList,
                Required: true,
                Description: new("pipeline.pick_from_list.list.help")
            ),
            new(
                "variable",
                PipelineActionFieldKind.Text,
                Description: new("pipeline.pick_from_list.variable.help"),
                DeclaresVariable: true,
                DeclaredVariableDefault: "pick"
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? list = action.GetString("list");
        if (string.IsNullOrWhiteSpace(list))
            return ActionResult.Failure(
                "pick_from_list requires a 'list' parameter (the name of a random response)."
            );

        string variable =
            action.GetString("variable") is { } v && !string.IsNullOrWhiteSpace(v)
                ? v.Trim()
                : "pick";

        Result<string> picked = await _lists.PickRandomAsync(
            PipelineConfigChannel.Of(_channels, ctx),
            list.Trim(),
            ctx.CancellationToken
        );
        if (picked.IsFailure)
            return ActionResult.Failure(
                picked.ErrorMessage ?? $"pick_from_list couldn't pick from '{list}'."
            );

        // Resolve the picked entry NOW, against the pipeline's current variables — the roll happens once,
        // and every later read of the variable sees the same fully-resolved string.
        string resolved = await _resolver.ResolveAsync(
            picked.Value,
            ctx.Variables,
            ctx.BroadcasterId,
            ctx.CancellationToken
        );

        ctx.Variables[variable] = resolved;
        return ActionResult.Success($"pick_from_list:{list}");
    }
}
