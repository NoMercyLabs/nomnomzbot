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

using System.Text.Json;
using FluentAssertions;
using NomNomzBot.Application.Abstractions.Pipeline;

namespace NomNomzBot.Application.Tests.Common;

public sealed class ActionDefinitionStringListTests
{
    private static ActionDefinition Parse(string parametersJson) =>
        JsonSerializer.Deserialize<ActionDefinition>($$"""{"type":"x",{{parametersJson}}}""")!;

    [Fact]
    public void AnArrayOfStrings_ComesBackInOrder()
    {
        ActionDefinition action = Parse("\"messages\":[\"a\",\"b\"]");

        action.GetStringList("messages").Should().Equal("a", "b");
    }

    [Fact]
    public void BlankEntriesAndNonStrings_AreDropped()
    {
        ActionDefinition action = Parse("\"messages\":[\"a\",\"\",\"  \",1,null,\"b\"]");

        action.GetStringList("messages").Should().Equal("a", "b");
    }

    [Fact]
    public void AnAbsentKey_GivesAnEmptyList()
    {
        ActionDefinition action = Parse("\"other\":[\"a\"]");

        action.GetStringList("messages").Should().BeEmpty();
        new ActionDefinition { Type = "x" }
            .GetStringList("messages")
            .Should()
            .BeEmpty();
    }

    [Fact]
    public void AText_FromTheStepEditorBox_GivesOneEntryPerLine()
    {
        ActionDefinition action = Parse("\"messages\":\"a\\r\\n\\n  \\nb\"");

        action.GetStringList("messages").Should().Equal("a", "b");
    }

    [Fact]
    public void AWrongShape_GivesAnEmptyList()
    {
        Parse("\"messages\":{\"k\":\"v\"}").GetStringList("messages").Should().BeEmpty();
        Parse("\"messages\":5").GetStringList("messages").Should().BeEmpty();
    }
}
