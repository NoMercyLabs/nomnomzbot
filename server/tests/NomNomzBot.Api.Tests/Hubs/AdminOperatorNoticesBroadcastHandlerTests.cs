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

using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Clients;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Events;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>Proves who may use the operator notices, and that a change reaches every open operator page.</summary>
public sealed class AdminOperatorNoticesBroadcastHandlerTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f101");

    [Fact]
    public async Task A_read_notice_pushes_the_change_and_its_channel()
    {
        IHubContext<AdminHub, IAdminClient> hub = Substitute.For<
            IHubContext<AdminHub, IAdminClient>
        >();
        IAdminClient all = Substitute.For<IAdminClient>();
        hub.Clients.All.Returns(all);
        object? payload = null;
        all.ReceiveOperatorNoticesChanged(Arg.Do<object>(pushed => payload = pushed))
            .Returns(Task.CompletedTask);

        await new AdminOperatorNoticesBroadcastHandler(hub).HandleAsync(
            new OperatorNoticesChangedEvent
            {
                BroadcasterId = Channel,
                NoticeId = Guid.CreateVersion7(),
                Change = "read",
            }
        );

        payload.Should().BeEquivalentTo(new { Change = "read", BroadcasterId = Channel });
    }

    [Theory]
    [InlineData(nameof(AdminOperatorNoticesController.ListNotices), IamPermissionKeys.TenantRead)]
    [InlineData(nameof(AdminOperatorNoticesController.SendNotice), IamPermissionKeys.TenantNotice)]
    [InlineData(
        nameof(AdminOperatorNoticesController.TakeBackNotice),
        IamPermissionKeys.TenantNotice
    )]
    public void Every_notice_action_needs_its_platform_key(string methodName, string key)
    {
        typeof(AdminOperatorNoticesController)
            .GetMethod(methodName)!
            .GetCustomAttribute<AuthorizeAttribute>()!
            .Policy.Should()
            .Be(key);
    }
}
