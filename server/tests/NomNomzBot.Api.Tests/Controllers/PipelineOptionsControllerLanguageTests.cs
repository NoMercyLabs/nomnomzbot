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

using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Pipeline;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>A picker is asked in the language of the person who reads it.</summary>
public sealed class PipelineOptionsControllerLanguageTests
{
    [Theory]
    [InlineData("nl", "nl")]
    [InlineData("nl-NL,nl;q=0.9,en;q=0.8", "nl")]
    [InlineData("de;q=0.5,en-US", "en")]
    [InlineData("", null)]
    public async Task GetOptions_PassesTheFirstChoiceOfTheReader(string header, string? language)
    {
        IPipelineOptionRegistry registry = Substitute.For<IPipelineOptionRegistry>();
        registry
            .GetOptionsAsync(
                Arg.Any<PipelineActionFieldKind>(),
                Arg.Any<Guid>(),
                Arg.Any<PipelineOptionQuery>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(PipelineOptionListResult.Of([], 0)));
        ICurrentTenantService tenant = Substitute.For<ICurrentTenantService>();
        tenant.BroadcasterId.Returns(Guid.CreateVersion7());
        DefaultHttpContext http = new();
        http.Request.Headers.AcceptLanguage = header;
        PipelineOptionsController controller = new(registry, tenant)
        {
            ControllerContext = new() { HttpContext = http },
        };

        await controller.GetOptions("widget_setting", new(), null, null, CancellationToken.None);

        await registry
            .Received(1)
            .GetOptionsAsync(
                PipelineActionFieldKind.WidgetSetting,
                Arg.Any<Guid>(),
                Arg.Is<PipelineOptionQuery>(query => query.Language == language),
                Arg.Any<CancellationToken>()
            );
    }
}
