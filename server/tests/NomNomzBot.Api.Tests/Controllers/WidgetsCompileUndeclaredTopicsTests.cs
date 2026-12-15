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
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Compile-on-save warns (never refuses) when the source listens with <c>on('topic')</c> for a topic the widget's
/// event subscriptions do not declare.
/// </summary>
public sealed class WidgetsCompileUndeclaredTopicsTests
{
    private static async Task<(
        IActionResult Result,
        List<(LogLevel Level, string Message)> Logged
    )> Compile(string source, List<string> subscriptions)
    {
        Guid widgetId = Guid.CreateVersion7();
        WidgetVersionDetail version = new(
            Guid.CreateVersion7(),
            widgetId,
            1,
            "success",
            source,
            null,
            null,
            null,
            null,
            DateTime.UtcNow
        );
        WidgetDetail detail = new(
            widgetId,
            "w",
            null,
            "vanilla",
            "custom",
            true,
            null,
            null,
            null,
            new(),
            subscriptions,
            null,
            null,
            DateTime.UtcNow,
            DateTime.UtcNow,
            false,
            false,
            false
        );
        IWidgetService service = Substitute.For<IWidgetService>();
        service
            .CompileAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CompileWidgetRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(version));
        service
            .GetAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(detail));
        RecordingLogger logger = new();
        WidgetsController controller = new(service, new ConfigurationBuilder().Build(), logger)
        {
            ControllerContext = new(),
        };

        IActionResult result = await controller.CompileWidget(
            "chan",
            widgetId.ToString(),
            new() { SourceCode = source },
            CancellationToken.None
        );
        return (result, logger.Entries);
    }

    [Fact]
    public async Task A_topic_the_widget_does_not_declare_is_warned_and_the_compile_still_succeeds()
    {
        (IActionResult result, List<(LogLevel Level, string Message)> logged) = await Compile(
            "on('follow', f); on('cheer', c);",
            ["cheer"]
        );

        result.Should().BeOfType<OkObjectResult>();
        logged
            .Should()
            .ContainSingle(e => e.Level == LogLevel.Warning && e.Message.Contains("follow"));
        logged.Should().NotContain(e => e.Message.Contains("cheer"));
    }

    [Fact]
    public async Task Declared_topics_log_no_warning()
    {
        (IActionResult result, List<(LogLevel Level, string Message)> logged) = await Compile(
            "on('follow', f);",
            ["follow"]
        );

        result.Should().BeOfType<OkObjectResult>();
        logged.Should().BeEmpty();
    }

    private sealed class RecordingLogger : ILogger<WidgetsController>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        IDisposable? ILogger.BeginScope<TState>(TState state) => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Entries.Add((logLevel, formatter(state, exception)));
    }
}
