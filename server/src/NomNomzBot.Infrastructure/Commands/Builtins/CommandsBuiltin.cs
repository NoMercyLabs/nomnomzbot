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
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// <c>!commands</c> (legacy parity, S068b) — lists the channel's currently enabled trigger words, both
/// authored custom commands (<see cref="ICommandService"/>) and code-defined built-ins
/// (<see cref="IBuiltinCommandService"/>). Reuses the same two read paths the dashboard's Commands screen
/// already queries — this never maintains its own copy of "what commands exist". Renders in the channel's
/// personality tone via <see cref="IBuiltinResponseComposer"/>, same as every other response built-in.
/// </summary>
public sealed class CommandsBuiltin : IBuiltinCommand
{
    private readonly ICommandService _commands;
    private readonly IServiceProvider _serviceProvider;
    private readonly IBuiltinResponseComposer _composer;

    // IBuiltinCommandService is resolved lazily from IServiceProvider rather than taken as a
    // constructor dependency: this built-in is itself collected into IBuiltinCommandCatalog's
    // IEnumerable<IBuiltinCommand>, which IBuiltinCommandService's own implementation depends on
    // (catalog -> this builtin -> builtin command service -> catalog). A direct constructor
    // dependency here creates a circular DI graph that fails ServiceProvider validation at
    // startup; deferring resolution to call time (this class never sits inside the catalog's own
    // construction path) breaks the cycle without changing runtime behavior.
    public CommandsBuiltin(
        ICommandService commands,
        IServiceProvider serviceProvider,
        IBuiltinResponseComposer composer
    )
    {
        _commands = commands;
        _serviceProvider = serviceProvider;
        _composer = composer;
    }

    /// <summary>How many triggers one reply lists: the most-used commands the viewer can run.</summary>
    private const int MaxListed = 8;

    public string BuiltinKey => "commands";
    public int DefaultCooldownSeconds => 120;
    public int DefaultMinPermissionLevel => 0;
    public IReadOnlyList<CommandArgument> Arguments => [];

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        IReadOnlyList<string> triggers = (await ResolveEnabledTriggersAsync(context, ct))
            .Take(MaxListed)
            .ToList();

        string reply = await ComposeListingAsync(context, triggers, ct);
        return Result.Success(reply);
    }

    /// <summary>
    /// Renders the tone-styled listing reply (or empty-state reply) for a resolved trigger set — shared by
    /// <see cref="CommandsBuiltin"/> and <see cref="HelpBuiltin"/>'s generic fallback so both phrase
    /// identically.
    /// </summary>
    internal Task<string> ComposeListingAsync(
        BuiltinCommandContext context,
        IReadOnlyList<string> triggers,
        CancellationToken ct
    )
    {
        if (triggers.Count == 0)
            return _composer.ComposeAsync(
                new()
                {
                    BroadcasterId = context.BroadcasterId,
                    Personality = context.Personality,
                    BuiltinKey = BuiltinResponseSlots.Commands.Key,
                    Slot = BuiltinResponseSlots.Commands.Empty,
                    NeutralFallback = "No commands available.",
                    Variables = new Dictionary<string, string>
                    {
                        ["user"] = context.TriggeringUserChatName,
                    },
                },
                ct
            );

        return _composer.ComposeAsync(
            new()
            {
                BroadcasterId = context.BroadcasterId,
                Personality = context.Personality,
                BuiltinKey = BuiltinResponseSlots.Commands.Key,
                Slot = BuiltinResponseSlots.Commands.List,
                NeutralFallback =
                    $"{string.Join(", ", triggers)} — Use {context.CommandPrefix}help <command> for details.",
                Variables = new Dictionary<string, string>
                {
                    ["user"] = context.TriggeringUserChatName,
                    ["commands"] = string.Join(", ", triggers),
                    ["prefix"] = context.CommandPrefix,
                },
            },
            ct
        );
    }

    /// <summary>
    /// The enabled authored commands and built-ins the caller's level may run, each written as it is typed
    /// in chat (its own prefix), sorted by name and de-duplicated. A Regex-matched command has no typeable
    /// trigger, so it is left out. Authored commands come first, most used first (then by name); built-ins
    /// follow by name. Shared by <see cref="CommandsBuiltin"/> and <see cref="HelpBuiltin"/>'s
    /// generic fallback.
    /// </summary>
    internal async Task<IReadOnlyList<string>> ResolveEnabledTriggersAsync(
        BuiltinCommandContext context,
        CancellationToken ct
    )
    {
        string broadcasterIdText = context.BroadcasterId.ToString();

        Result<PagedList<CommandListItem>> customResult = await _commands.ListAsync(
            broadcasterIdText,
            new PaginationParams(Page: 1, PageSize: PaginationParams.MaxPageSize),
            ct
        );
        IEnumerable<string> custom = customResult.IsSuccess switch
        {
            true => customResult
                .Value.Items.Where(c =>
                    c.IsEnabled
                    && c.MatchMode != "Regex"
                    && CallerMeets(context, c.MinPermissionLevel)
                )
                .OrderByDescending(c => c.UseCount)
                .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .Select(c => PrefixOf(c, context.CommandPrefix) + c.Name),
            false => [],
        };

        IBuiltinCommandService builtins =
            _serviceProvider.GetRequiredService<IBuiltinCommandService>();
        Result<IReadOnlyList<BuiltinCommandDto>> builtinResult = await builtins.ListAsync(
            broadcasterIdText,
            ct
        );
        IBuiltinCommandCatalog? catalog = _serviceProvider.GetService<IBuiltinCommandCatalog>();
        IBuiltinFeatureGate? gate = _serviceProvider.GetService<IBuiltinFeatureGate>();
        List<(string Name, string Trigger)> builtin = [];
        if (builtinResult.IsSuccess)
            foreach (BuiltinCommandDto b in builtinResult.Value)
            {
                if (
                    !b.IsEnabled
                    || !CallerMeets(
                        context,
                        b.MinPermissionLevelOverride ?? b.DefaultMinPermissionLevel
                    )
                )
                    continue;
                IBuiltinCommand? impl = catalog?.Get(b.BuiltinKey);
                if (impl is not null && !await impl.IsAvailableToAsync(context, ct))
                    continue;
                if (impl is not null && gate is not null)
                {
                    FeatureAreaStatus area = await gate.CheckAsync(impl, context.BroadcasterId, ct);
                    if (!area.IsActive)
                        continue;
                }

                builtin.Add((b.BuiltinKey, context.CommandPrefix + b.BuiltinKey));
            }

        return custom
            .Concat(
                builtin
                    .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(entry => entry.Trigger)
            )
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool CallerMeets(BuiltinCommandContext context, string floorName) =>
        (PermissionLevelNames.ToLevelValue(floorName) ?? 0) <= context.RoleLevel;

    // Mirrors the dispatcher's trigger model (ChatMessageHandler.ResolveAuthoredCommand).
    private static string PrefixOf(CommandListItem command, string channelPrefix) =>
        command.PrefixMode switch
        {
            "Custom" => command.CustomPrefix ?? string.Empty,
            "None" => string.Empty,
            _ => channelPrefix,
        };
}
