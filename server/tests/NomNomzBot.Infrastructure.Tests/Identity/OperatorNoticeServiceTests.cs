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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Notifications;
using NomNomzBot.Infrastructure.Notifications.Sources;
using NomNomzBot.Infrastructure.Tests.Notifications;
using NomNomzBot.Infrastructure.Tests.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// The operator's notice from send to read, on the production database model: the real service, the real inbox
/// and the real permission check. Only the bus and the hub signal are recorded.
/// </summary>
public sealed class OperatorNoticeServiceTests : IAsyncLifetime
{
    private const string Text = "Please unban the bot.\nIt cannot chat in your channel.";

    private readonly FakeTimeProvider _clock = new(
        new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero)
    );
    private readonly RecordingEventBus _bus = new();
    private readonly RecordingChangeNotifier _inboxSignal = new();
    private readonly Guid _reader = Guid.CreateVersion7();
    private RealSchemaStore _store = null!;
    private Guid _operator;
    private Guid _channel;
    private Guid _otherChannel;

    public async Task InitializeAsync()
    {
        _store = await RealSchemaStore.OpenAsync("sqlite");
        await _store.Db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
        _channel = AddChannel("channel_a");
        _otherChannel = AddChannel("channel_b");
        _operator = AddOperator(IamPermissionKeys.TenantNotice, IamPermissionKeys.TenantRead);
        await _store.Db.SaveChangesAsync();
    }

    public async Task DisposeAsync() => await _store.DisposeAsync();

    [Fact]
    public async Task A_sent_notice_reaches_the_inbox_of_that_channel_only_with_its_line_breaks()
    {
        Result<OperatorNoticeDto> sent = await Service().SendAsync(_operator, _channel, Text);

        sent.IsSuccess.Should().BeTrue(sent.ErrorMessage);
        ActionRequiredItemDto item = (await Inbox().GetItemsAsync(_channel))
            .Value.Should()
            .ContainSingle()
            .Subject;
        item.Id.Should().Be($"operator-notice:{sent.Value.Id}");
        item.Kind.Should().Be("operator_notice");
        item.Parameters.Should().Equal(new Dictionary<string, string> { ["text"] = Text });
        item.DeepLinkRoute.Should().BeEmpty("the notice has only its close button");
        (await Inbox().GetItemsAsync(_otherChannel)).Value.Should().BeEmpty();
        _inboxSignal.Signalled.Should().Equal([_channel], "open dashboards refetch right away");
        Changes().Should().Equal("sent");
    }

    [Fact]
    public async Task A_person_without_the_key_is_refused_and_nothing_is_stored()
    {
        Guid supportReader = AddOperator(IamPermissionKeys.TenantRead);
        await _store.Db.SaveChangesAsync();

        Result<OperatorNoticeDto> sent = await Service().SendAsync(supportReader, _channel, Text);

        sent.ErrorCode.Should().Be("FORBIDDEN");
        (await _store.Db.SecurityNotices.CountAsync()).Should().Be(0);
        _inboxSignal.Signalled.Should().BeEmpty();
    }

    /// <summary>A self-hosted bot writes no audit row in the permission check, so both modes are proved.</summary>
    [Theory]
    [InlineData(DeploymentMode.Saas)]
    [InlineData(DeploymentMode.SelfHostLite)]
    public async Task The_audit_log_holds_the_sender_the_channel_and_the_text(DeploymentMode mode)
    {
        await Service(mode).SendAsync(_operator, _channel, Text);

        IamAuditLog entry = await _store.Db.IamAuditLogs.SingleAsync(log =>
            log.Permission == "operator_notice:send"
        );
        entry.PrincipalId.Should().Be(_operator);
        entry.TargetBroadcasterId.Should().Be(_channel);
        entry.Justification.Should().Be(Text);
        entry.Outcome.Should().Be(IamOutcome.Allowed);
    }

    [Fact]
    public async Task Closing_the_notice_marks_it_read_and_the_operator_sees_that()
    {
        Result<OperatorNoticeDto> sent = await Service().SendAsync(_operator, _channel, Text);
        OperatorNoticeDto unread = (await ListAsync()).Single();
        _clock.Advance(TimeSpan.FromMinutes(5));

        await Inbox().DismissAsync(_channel, _reader, [$"operator-notice:{sent.Value.Id}"]);

        unread.ReadAt.Should().BeNull();
        unread.SentBy.Should().Be("Support Sam");
        unread.Text.Should().Be(Text);
        OperatorNoticeDto read = (await ListAsync()).Single();
        read.ReadAt.Should().Be(new DateTime(2026, 12, 26, 12, 5, 0, DateTimeKind.Utc));
        (await _store.Db.SecurityNotices.AsNoTracking().SingleAsync())
            .AcknowledgedByUserId.Should()
            .Be(_reader);
        (await Inbox().GetItemsAsync(_channel)).Value.Should().BeEmpty();
        Changes().Should().Equal("sent", "read");
    }

    [Fact]
    public async Task Taking_back_an_unread_notice_removes_it_live_and_from_the_list()
    {
        Result<OperatorNoticeDto> sent = await Service().SendAsync(_operator, _channel, Text);

        Result takenBack = await Service().TakeBackAsync(_operator, _channel, sent.Value.Id);

        takenBack.IsSuccess.Should().BeTrue(takenBack.ErrorMessage);
        (await Inbox().GetItemsAsync(_channel)).Value.Should().BeEmpty();
        (await ListAsync()).Should().BeEmpty();
        _inboxSignal.Signalled.Should().Equal(_channel, _channel);
        Changes().Should().Equal("sent", "taken_back");
        (
            await _store.Db.IamAuditLogs.SingleAsync(log =>
                log.Permission == "operator_notice:take_back"
            )
        )
            .Justification.Should()
            .Be(Text);
    }

    [Fact]
    public async Task A_read_notice_cannot_be_taken_back()
    {
        Result<OperatorNoticeDto> sent = await Service().SendAsync(_operator, _channel, Text);
        await Inbox().DismissAsync(_channel, _reader, [$"operator-notice:{sent.Value.Id}"]);

        Result takenBack = await Service().TakeBackAsync(_operator, _channel, sent.Value.Id);

        takenBack.ErrorCode.Should().Be("NOTICE_ALREADY_READ");
        (await ListAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task A_text_of_501_characters_is_refused_and_500_is_sent()
    {
        Result<OperatorNoticeDto> tooLong = await Service()
            .SendAsync(_operator, _channel, new string('a', 501));
        Result<OperatorNoticeDto> longest = await Service()
            .SendAsync(_operator, _channel, new string('b', 500));

        tooLong.ErrorCode.Should().Be("VALIDATION_FAILED");
        tooLong
            .ErrorMessage.Should()
            .Be("A notice can have at most 500 characters. This one has 501.");
        longest.IsSuccess.Should().BeTrue(longest.ErrorMessage);
        (await ListAsync()).Single().Text.Should().Be(new string('b', 500));
    }

    [Fact]
    public async Task The_list_shows_the_newest_notice_first_and_no_other_security_notice()
    {
        await Service().SendAsync(_operator, _channel, "first");
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Service().SendAsync(_operator, _channel, "second");
        _store.Db.SecurityNotices.Add(
            new()
            {
                BroadcasterId = _channel,
                NoticeType = "moderator_added",
                Summary = "Somebody became a moderator.",
            }
        );
        await _store.Db.SaveChangesAsync();

        (await ListAsync()).Select(notice => notice.Text).Should().Equal("second", "first");
    }

    private async Task<IReadOnlyList<OperatorNoticeDto>> ListAsync() =>
        [.. (await Service().ListAsync(_operator, _channel, new PaginationParams())).Value.Items];

    private IEnumerable<string> Changes() =>
        _bus.Published.OfType<OperatorNoticesChangedEvent>().Select(change => change.Change);

    private OperatorNoticeService Service(DeploymentMode mode = DeploymentMode.Saas) =>
        new(
            _store.Db,
            new PlatformIamService(_store.Db, _bus, _clock, new(mode)),
            Notices(),
            _inboxSignal,
            _bus,
            _clock
        );

    private SecurityNoticeService Notices() => new(_store.Db, _clock, _inboxSignal);

    private ActionRequiredInboxService Inbox() =>
        new(
            [
                new SecurityNoticeSource(_store.Db),
                new OperatorNoticeSource(_store.Db, Notices(), _bus),
            ],
            _store.Db,
            _clock,
            new RecordingChangeNotifier(),
            NullLogger<ActionRequiredInboxService>.Instance
        );

    private Guid AddChannel(string name)
    {
        Channel channel = new()
        {
            Id = Guid.CreateVersion7(),
            OwnerUserId = Guid.CreateVersion7(),
            Provider = AuthEnums.Platform.Twitch,
            ExternalChannelId = $"external-{name}",
            Name = name,
            NameNormalized = name,
            IsOnboarded = true,
            OverlayToken = Guid.NewGuid().ToString(),
        };
        _store.Db.Channels.Add(channel);
        return channel.Id;
    }

    private Guid AddOperator(params string[] keys)
    {
        IamPrincipal principal = new()
        {
            PrincipalType = IamPrincipalType.Employee,
            Name = "Support Sam",
            IsActive = true,
        };
        IamRole role = new() { Name = $"role-{principal.Id}", IsSystem = true };
        _store.Db.IamPrincipals.Add(principal);
        _store.Db.IamRoles.Add(role);
        foreach (string key in keys)
        {
            IamPermission permission =
                _store.Db.IamPermissions.Local.FirstOrDefault(known => known.Key == key)
                ?? _store
                    .Db.IamPermissions.Add(new() { Key = key, Category = IamCategory.Tenant })
                    .Entity;
            _store.Db.IamRolePermissions.Add(
                new() { RoleId = role.Id, PermissionId = permission.Id }
            );
        }
        _store.Db.IamRoleAssignments.Add(
            new()
            {
                PrincipalId = principal.Id,
                RoleId = role.Id,
                AssignedByPrincipalId = principal.Id,
            }
        );
        return principal.Id;
    }
}
