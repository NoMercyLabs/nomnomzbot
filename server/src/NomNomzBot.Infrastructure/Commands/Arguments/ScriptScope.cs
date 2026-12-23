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

namespace NomNomzBot.Infrastructure.Commands.Arguments;

/// <summary>The names one block of a script declares, inside the names around it.</summary>
internal sealed class ScriptScope(ScriptScope? parent, bool isFunction)
{
    private readonly Dictionary<string, ScriptValue?> _names = new(StringComparer.Ordinal);

    public void Declare(string name, ScriptValue? value) => _names[name] = value;

    /// <summary><c>var</c> belongs to the whole function, not to the block it is written in.</summary>
    public void DeclareInFunction(string name, ScriptValue? value)
    {
        if (isFunction || parent is null)
            Declare(name, value);
        else
            parent.DeclareInFunction(name, value);
    }

    public void Assign(string name, ScriptValue? value)
    {
        if (parent is null || _names.ContainsKey(name))
            Declare(name, value);
        else
            parent.Assign(name, value);
    }

    public bool TryFind(string name, out ScriptValue? value) =>
        _names.TryGetValue(name, out value) || (parent?.TryFind(name, out value) ?? false);
}
