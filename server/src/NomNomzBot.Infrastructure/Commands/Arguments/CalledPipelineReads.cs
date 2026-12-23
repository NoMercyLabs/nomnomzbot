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

/// <summary>
/// The reads of a pipeline that another one starts. Its <c>{args.1}</c> is what the caller handed over first, so
/// the read goes to that value. What the caller did not hand over is the typed word itself, unless the called
/// pipeline runs on its own (<paramref name="sharesCaller"/> is false) and never sees it.
/// </summary>
internal sealed class CalledPipelineReads(
    IArgumentReads caller,
    TemplateArgumentReader templates,
    IReadOnlyList<string> handedOver,
    IReadOnlyDictionary<string, string> named,
    bool sharesCaller
) : IArgumentReads
{
    public void Word(int position, ArgumentUse use)
    {
        if (position >= 1 && position <= handedOver.Count)
            templates.Read(handedOver[position - 1], use, caller);
        else if (sharesCaller)
            caller.Word(position, use);
    }

    public void Rest(int from)
    {
        if (sharesCaller)
            caller.Rest(from);
    }

    public void Target()
    {
        if (sharesCaller)
            caller.Target();
    }

    public void Count()
    {
        if (sharesCaller)
            caller.Count();
    }

    public void Variable(string name, ArgumentUse use)
    {
        if (named.TryGetValue(name, out string? value))
            templates.Read(value, use, caller);
        else if (sharesCaller)
            caller.Variable(name, use);
    }
}
