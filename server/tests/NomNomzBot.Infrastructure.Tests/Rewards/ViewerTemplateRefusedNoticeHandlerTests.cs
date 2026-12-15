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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Notifications.Sources;
using NomNomzBot.Infrastructure.Rewards.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Rewards;

/// <summary>
/// A refused viewer template reaches the streamer: the real handler writes a durable notice through the real
/// notice service, and the real inbox source turns it into an item. State is asserted, not a mock call.
/// </summary>
public sealed class ViewerTemplateRefusedNoticeHandlerTests
{
    private static readonly FakeTimeProvider Clock = new(new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
    private static readonly Guid Channel = Guid.CreateVersion7();
    private static readonly Guid Viewer = Guid.CreateVersion7();

    [Theory]
    [InlineData("no_permission")]
    [InlineData("too_deep")]
    [InlineData("too_long")]
    public async Task Each_refusal_reason_writes_one_notice_naming_the_viewer_reason_and_text(
        string reason
    )
    {
        SecurityNoticeTestDbContext db = SecurityNoticeTestDbContext.New();

        await new ViewerTemplateRefusedNoticeHandler(
            new SecurityNoticeService(db, Clock, Substitute.For<IActionRequiredChangeNotifier>())
        ).HandleAsync(Refused(reason, "{text.upper:hi}"));

        SecurityNotice notice = (await db.SecurityNotices.ToListAsync())
            .Should()
            .ContainSingle()
            .Subject;
        notice.BroadcasterId.Should().Be(Channel);
        notice.NoticeType.Should().Be("viewer_template_refused");
        notice.TargetUserId.Should().Be(Viewer);
        notice.Scope.Should().Be("reward:input:template");
        notice.AcknowledgedAt.Should().BeNull();
        notice.Reason.Should().Be($"Chatty: \"{{text.upper:hi}}\" ({reason})");

        ActionRequiredItemDto item = (
            await new SecurityNoticeSource(db).GetItemsAsync(Channel, new HashSet<string>())
        )
            .Value.Should()
            .ContainSingle()
            .Subject;
        item.Kind.Should().Be("viewer_template_refused");
        item.Severity.Should().Be("info");
        item.TitleKey.Should().Be("attention_security_viewer_template_refused_title");
        item.Parameters["reason"].Should().Be(notice.Reason);
    }

    private static ViewerTemplateRefusedEvent Refused(string reason, string preview) =>
        new()
        {
            BroadcasterId = Channel,
            CallerUserId = Viewer,
            ActionKey = "reward:input:template",
            Reason = reason,
            InputLength = preview.Length,
            ViewerDisplayName = "Chatty",
            InputPreview = preview,
        };
}
