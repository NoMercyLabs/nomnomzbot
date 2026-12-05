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
/// A setting field is a union on its type, so a default of the wrong type, a min on a text field and an unknown picker
/// name fail in the editor instead of at parse time.
/// </summary>
public sealed class SdkSettingFieldTypesTests
{
    private static string Dts(SdkContext context) =>
        new SdkTypeEmitter(new EventCatalog()).EmitTypeScript(context).ReplaceLineEndings("\n");

    public static TheoryData<SdkContext> Contexts => [SdkContext.Script, SdkContext.Widget];

    [Theory]
    [MemberData(nameof(Contexts))]
    public void A_setting_field_is_a_union_with_one_member_per_field_type(SdkContext context)
    {
        string dts = Dts(context);

        string valueComment = "\n  /** The value used until the streamer saves another. */\n";
        dts.Should().Contain($"  type: 'bool';{valueComment}  default: boolean;");
        dts.Should().Contain($"  type: 'number';{valueComment}  default: number;");
        dts.Should()
            .Contain(
                $"  type: 'multiselect';{valueComment}  default: readonly string[];\n  /** The choices. At least one is required. */\n  options: readonly NnzSettingOption[];"
            );
        dts.Should().Contain("default: readonly string[];");
        dts.Should().Contain("type NnzSettingField =");
        dts.Should().Contain("| NnzGroupSettingField;");
        dts.Should().NotContain("default: unknown;");
    }

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Min_max_and_step_sit_on_the_number_member_only(SdkContext context)
    {
        string dts = Dts(context);

        dts.Split("  min?: number;").Length.Should().Be(2, "only the number member takes min");
        dts.Split("  max?: number;").Length.Should().Be(2);
        dts.Split("  step?: number;").Length.Should().Be(2);
    }

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Picker_is_the_union_of_the_real_picker_kinds(SdkContext context)
    {
        string dts = Dts(context);

        dts.Should().NotContain("picker?: string;");
        dts.Should().Contain("picker?: NnzSettingPicker;");
        foreach (
            PipelineActionFieldKind kind in Enum.GetValues<PipelineActionFieldKind>()
                .Where(k => k.IsResourcePicker())
        )
            dts.Should().Contain($"'{kind.ToWireName()}'");
        dts.Should().NotContain("'text' | 'number' | 'boolean' | 'enum' | 'resource_id'");
    }
}
