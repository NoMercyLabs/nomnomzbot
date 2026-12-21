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

namespace NomNomzBot.Api.Tests.Controllers;

// A moderation removal reached only the audio page. The chat box and the alerts widget listen for the "retract"
// widget event, so the page must hand the hub's Retract push to them as well.
public sealed class OverlaySdkWidgetRetractTests
{
    [Fact]
    public void A_retract_push_reaches_the_widget_handler_with_the_author_and_message_ids()
    {
        OverlaySdkRuntime page = OverlaySdkRuntime.Connected();
        page.Evaluate("var got = null; NomNomz.on('retract', function (data) { got = data; });");

        page.Deliver(
            "Retract",
            new
            {
                sourceMessageId = "msg-1",
                authorUserId = "viewer-9",
                reason = "user_ban",
            }
        );

        page.Text("got.authorUserId").Should().Be("viewer-9");
        page.Text("got.sourceMessageId").Should().Be("msg-1");
        page.Text("got.reason").Should().Be("user_ban");
    }
}
