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

using FluentAssertions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.DevPlatform;
using NomNomzBot.Infrastructure.DevPlatform;

namespace NomNomzBot.Infrastructure.Tests.DevPlatform;

/// <summary>
/// The names field.pick takes come from the bot's own pickers, so an unknown one fails in the editor.
/// </summary>
public sealed class SdkSettingFieldTypesTests
{
    private static string Dts(SdkContext context) =>
        new SdkTypeEmitter(new EventCatalog()).EmitTypeScript(context).ReplaceLineEndings("\n");

    public static TheoryData<SdkContext> Contexts => [SdkContext.Script, SdkContext.Widget];

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Picker_is_the_union_of_the_real_picker_kinds(SdkContext context)
    {
        string dts = Dts(context);

        dts.Should().Contain("  pick(kind: NnzSettingPicker, ");
        foreach (
            PipelineActionFieldKind kind in Enum.GetValues<PipelineActionFieldKind>()
                .Where(k => k.IsResourcePicker())
        )
            dts.Should().Contain($"'{kind.ToWireName()}'");
        dts.Should().NotContain("'text' | 'number' | 'boolean' | 'enum' | 'resource_id'");
    }
}
