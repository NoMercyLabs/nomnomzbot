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

using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Infrastructure.Commands;

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// Built-in commands from the real <see cref="IBuiltinCommand"/> registrations. The second method is the
/// <see cref="BuiltinCommandCatalog"/> built over the same set: it de-duplicates by key. The model has no
/// aliases and no argument list.
/// </summary>
public static class BuiltinCommandExtractor
{
    public static RawList Extract()
    {
        List<(Type Type, IBuiltinCommand Command)> commands =
        [
            .. CapabilityContainer
                .RegisteredImplementationsOf(typeof(IBuiltinCommand))
                .Select(t => (t, CapabilityContainer.Create<IBuiltinCommand>(t))),
        ];

        List<object> entries =
        [
            .. commands
                .OrderBy(c => c.Command.BuiltinKey, StringComparer.Ordinal)
                .Select<(Type Type, IBuiltinCommand Command), object>(c => new
                {
                    Name = "!" + c.Command.BuiltinKey,
                    Kind = "do",
                    Source = c.Type.FullName,
                    Aliases = "not modeled: the built-in model has no alias list",
                    Arguments = "not modeled: the built-in model has no argument list",
                    c.Command.DefaultCooldownSeconds,
                    c.Command.DefaultUserCooldownSeconds,
                    c.Command.DefaultMinPermissionLevel,
                    c.Command.IsReserved,
                    c.Command.IsAlwaysOn,
                    c.Command.WhisperSafe,
                }),
        ];

        int catalogCount = new BuiltinCommandCatalog(commands.Select(c => c.Command))
            .GetAll()
            .Count;
        List<string> duplicateKeys =
        [
            .. commands
                .GroupBy(c => c.Command.BuiltinKey, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key),
        ];
        string explanation =
            $"implementers {commands.Count}, catalog {catalogCount}; keys implemented more than once: "
            + (duplicateKeys.Count == 0 ? "none" : string.Join(", ", duplicateKeys));
        return new(
            "builtin-commands.json",
            "builtin-commands",
            entries,
            "BuiltinCommandCatalog.GetAll() over the same implementers (de-duplicates by key)",
            catalogCount,
            explanation
        );
    }
}
