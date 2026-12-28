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

using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Proves a model change reaches the dashboard as a VTS status message, which makes the page read the
/// hotkey and expression lists again. Other VTS events send nothing.
/// </summary>
public sealed class VtsModelLoadedBroadcastHandlerTests
{
    [Theory]
    [InlineData("ModelLoadedEvent", 1)]
    [InlineData("HotkeyTriggeredEvent", 0)]
    public async Task Only_a_model_change_refreshes_the_dashboard(string eventType, int messages)
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        Guid channel = Guid.CreateVersion7();
        VtsModelLoadedBroadcastHandler handler = new(notifier, Controllers.ApiTestDbContext.New());

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                EventType = eventType,
                PayloadJson = "{}",
            }
        );

        await notifier
            .Received(messages)
            .SendVtsStatusAsync(
                channel.ToString(),
                Arg.Is<VtsStatusDto>(dto => dto.Status == "connected"),
                Arg.Any<CancellationToken>()
            );
    }
}
