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
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.PipelineActions;

/// <summary>A report names the right two people, and a report without a reason is never filed.</summary>
public sealed class ReportViewerStepTests : IDisposable
{
    private static readonly Guid Caller = Guid.Parse("019f2802-5c77-7dc8-b6f6-000000003003");
    private static readonly Guid Viewer = Guid.Parse("019f2802-5c77-7dc8-b6f6-000000005005");
    private static readonly Guid Moderator = Guid.Parse("019f2802-5c77-7dc8-b6f6-000000004004");

    private readonly PersonStepChannel _channel = new();
    private readonly ReportViewerAction _step;

    public ReportViewerStepTests()
    {
        _channel.Db.Users.Add(
            new()
            {
                Id = Caller,
                TwitchUserId = PersonStepChannel.CallerId,
                Username = "caller",
                UsernameNormalized = "caller",
                DisplayName = "caller",
            }
        );
        _channel.Db.Users.Add(
            new()
            {
                Id = Moderator,
                TwitchUserId = PersonStepChannel.ModeratorId,
                Username = "mod",
                UsernameNormalized = "mod",
                DisplayName = "mod",
            }
        );
        _channel.Db.ChannelModerators.Add(
            new() { ChannelId = PersonStepChannel.Tenant, UserId = Moderator }
        );
        _channel.Db.SaveChanges();

        IUserService users = Substitute.For<IUserService>();
        users
            .GetOrCreateAsync(
                PersonStepChannel.ViewerId,
                "viewer",
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new UserDto(Viewer.ToString(), "viewer", "viewer", null, null, default, default)
                )
            );
        ViewerReportService reports = new(
            _channel.Db,
            users,
            Substitute.For<IEventBus>(),
            TimeProvider.System,
            Substitute.For<IModerationProjectionService>()
        );
        _step = new(_channel.People, new PipelineReportService(_channel.Db, reports));
    }

    public void Dispose() => _channel.Dispose();

    [Fact]
    public async Task TheReport_NamesTheViewerAndTheCaller()
    {
        ActionResult result = await ReportAsync("spams links");

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        ViewerReport report = await _channel.Db.ViewerReports.SingleAsync();
        report.ReportedTwitchUserId.Should().Be(PersonStepChannel.ViewerId);
        report.ReportedUserId.Should().Be(Viewer);
        report.ReporterUserId.Should().Be(Caller);
        report.Reason.Should().Be("spams links");
        report.Status.Should().Be("open");
    }

    [Theory]
    [InlineData("  ")]
    [InlineData("{args.2+}")]
    public async Task WithoutAReason_NothingIsFiled(string reason)
    {
        ActionResult result = await ReportAsync(reason);

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        (await _channel.Db.ViewerReports.CountAsync()).Should().Be(0);
    }

    [Theory]
    [InlineData("@streamer", "CANNOT_MODERATE_BROADCASTER", "broadcaster can't be reported")]
    [InlineData("@thebot", "CANNOT_MODERATE_BOT", "bot can't be reported")]
    [InlineData("@mod", "CANNOT_MODERATE_MODERATOR", "of the channel can't be reported")]
    public async Task TheStreamerAModeratorAndTheBot_AreNeverReported(
        string name,
        string code,
        string why
    )
    {
        ActionResult result = await ReportAsync("spams links", name);

        result.Succeeded.Should().BeFalse();
        result.ErrorCode.Should().Be(code);
        result.ErrorMessage.Should().Contain(why);
        (await _channel.Db.ViewerReports.CountAsync()).Should().Be(0);
    }

    private Task<ActionResult> ReportAsync(string reason, string name = "@viewer") =>
        PersonStepChannel.RunAsync(
            _step,
            PersonStepChannel.Run(),
            ("user_id", name),
            ("reason", reason)
        );
}
