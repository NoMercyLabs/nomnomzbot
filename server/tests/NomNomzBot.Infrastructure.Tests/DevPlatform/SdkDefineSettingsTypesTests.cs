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
using NomNomzBot.Application.DevPlatform;
using NomNomzBot.Infrastructure.DevPlatform;

namespace NomNomzBot.Infrastructure.Tests.DevPlatform;

/// <summary>
/// Both surfaces carry the written settings types (<c>Sdk/settings.d.ts</c>) next to the <c>defineSettings</c> that uses
/// them. What the types accept is proven by the TypeScript compiler, in the dashboard's defineSettingsTypes.spec.ts.
/// </summary>
public sealed class SdkDefineSettingsTypesTests
{
    [Theory]
    [InlineData(SdkContext.Widget)]
    [InlineData(SdkContext.Script)]
    public void The_sdk_types_hold_the_settings_file_once_and_without_its_license_header(
        SdkContext context
    )
    {
        string dts = new SdkTypeEmitter(new EventCatalog())
            .EmitTypeScript(context)
            .ReplaceLineEndings("\n");

        dts.Should()
            .Contain(
                "  defineSettings<const F extends NnzSettingsForm>(form: F & NnzCheckedForm<F>): NnzDeclaredSettings<F>;"
            );
        dts.Split("\ndeclare const field: {\n").Length.Should().Be(2);
        dts.Split("\ninterface NnzSettingsForm {\n").Length.Should().Be(2);
        dts.Should().NotContain("This file is part of NomNomzBot.");
    }
}
