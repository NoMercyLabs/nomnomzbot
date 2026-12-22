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
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Federation;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// WP-XTR-12: the inbound endpoint takes no user login, hands the four signature headers and the body to the
/// receiver unchanged, and answers each refusal with its own status and only the reason code.
/// </summary>
public sealed class FederationInboundControllerTests
{
    private static readonly FederationEventEnvelope Envelope = new(
        Guid.CreateVersion7(),
        "server-a",
        OriginBroadcasterId: null,
        TargetBroadcasterId: null,
        "moderation.ban.shared",
        SchemaVersion: 1,
        PayloadJson: "{}",
        OccurredAt: DateTimeOffset.UnixEpoch
    );

    private sealed class RecordingReceiver(Result<FederationInboundOutcome> answer)
        : IFederationInboundReceiver
    {
        public List<FederationInboundRequest> Received { get; } = [];

        public Task<Result<FederationInboundOutcome>> ReceiveAsync(
            FederationInboundRequest request,
            CancellationToken cancellationToken = default
        )
        {
            Received.Add(request);
            return Task.FromResult(answer);
        }
    }

    private static async Task<(IActionResult Result, RecordingReceiver Receiver)> PostAsync(
        Result<FederationInboundOutcome> answer
    )
    {
        RecordingReceiver receiver = new(answer);
        FederationInboundController controller = new(receiver)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() },
        };
        IActionResult result = await controller.Receive(
            "server-a",
            "key-a",
            "rsa-sha256",
            "c2lnbmF0dXJl",
            Envelope,
            CancellationToken.None
        );
        return (result, receiver);
    }

    [Fact]
    public void The_endpoint_needs_no_user_login()
    {
        typeof(FederationInboundController)
            .GetCustomAttributes(typeof(AllowAnonymousAttribute), inherit: true)
            .Should()
            .ContainSingle();
    }

    [Fact]
    public async Task A_signed_envelope_is_accepted_and_the_headers_reach_the_receiver_unchanged()
    {
        (IActionResult result, RecordingReceiver receiver) = await PostAsync(
            Result.Success(new FederationInboundOutcome(Envelope.EventId, 7, Applied: true))
        );

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(202);
        receiver
            .Received.Should()
            .ContainSingle()
            .Which.Should()
            .Be(
                new FederationInboundRequest(
                    "server-a",
                    "key-a",
                    "rsa-sha256",
                    "c2lnbmF0dXJl",
                    Envelope
                )
            );
    }

    [Theory]
    [InlineData("signature_missing", 401)]
    [InlineData("signature_invalid", 401)]
    [InlineData("algorithm_unsupported", 401)]
    [InlineData("key_unknown", 401)]
    [InlineData("peer_untrusted", 403)]
    [InlineData("no_opt_in", 403)]
    [InlineData("replay", 409)]
    [InlineData("schema_invalid", 422)]
    [InlineData("RATE_LIMITED", 429)]
    public async Task Each_refusal_answers_its_own_status_with_only_the_reason(
        string reason,
        int status
    )
    {
        (IActionResult result, RecordingReceiver _) = await PostAsync(
            Result.Failure<FederationInboundOutcome>("refused", reason)
        );

        ObjectResult objectResult = result.Should().BeOfType<ObjectResult>().Subject;
        objectResult.StatusCode.Should().Be(status);
        objectResult.Value.Should().BeEquivalentTo(new FederationInboundRefusal(reason));
    }
}
