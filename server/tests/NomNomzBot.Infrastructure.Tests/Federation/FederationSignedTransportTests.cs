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

using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Federation;
using NomNomzBot.Domain.Federation.Entities;
using NomNomzBot.Domain.Federation.Enums;
using NomNomzBot.Domain.Federation.Events;
using NomNomzBot.Infrastructure.Federation;
using NomNomzBot.Infrastructure.Platform.Deployment;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;

namespace NomNomzBot.Infrastructure.Tests.Federation;

/// <summary>
/// WP-XTR-12: server A signs every envelope it sends; server B's inbound receiver applies only a signed envelope
/// from a trusted peer, and refuses an unsigned, tampered, stale or revoked one before anything is journaled.
/// </summary>
public sealed class FederationSignedTransportTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const string BanType = "moderation.ban.shared";

    private sealed class Link
    {
        public required FederationOutboundSender SenderOnA { get; init; }
        public required RoutingHttpHandler Wire { get; init; }
        public required FederationInboundReceiver ReceiverOnB { get; init; }
        public required RecordingJournal JournalOnB { get; init; }
        public required CountingTranslator TranslatorOnB { get; init; }
        public required CapturingEventBus BusOnB { get; init; }
        public required AuthDbContext DbOnA { get; init; }
        public required AuthDbContext DbOnB { get; init; }
        public required Guid PeerBOnA { get; init; }
        public required Guid PeerAOnB { get; init; }
        public required FederationTestKey KeyA { get; init; }
        public required FakeTimeProvider Clock { get; init; }
    }

    private static async Task<FederationPeer> AddPeerAsync(
        AuthDbContext db,
        string instanceId,
        string baseUrl,
        string trustState,
        FederationTestKey key
    )
    {
        FederationPeer peer = new()
        {
            InstanceId = instanceId,
            BaseUrl = baseUrl,
            DeploymentMode = "self_host_full",
            TrustState = trustState,
            FirstSeenAt = Now.UtcDateTime,
        };
        db.FederationPeers.Add(peer);
        db.FederationPeerKeys.Add(
            new()
            {
                PeerId = peer.Id,
                PublicKey = key.PublicPem,
                Algorithm = FederationKeyAlgorithm.RsaSha256,
                KeyId = key.KeyId,
                ValidFrom = Now.UtcDateTime.AddDays(-1),
                IsActive = true,
            }
        );
        await db.SaveChangesAsync();
        return peer;
    }

    private static async Task<Link> BuildAsync(
        string trustOfBOnA = FederationTrustState.Trusted,
        bool senderHasKey = true
    )
    {
        FakeTimeProvider clock = new(Now);
        FederationTestKey keyA = new("key-a");
        FederationTestKey keyB = new("key-b");

        AuthDbContext dbOnA = AuthTestBuilder.NewContext();
        FederationPeer peerBOnA = await AddPeerAsync(
            dbOnA,
            "server-b",
            "https://b.example/",
            trustOfBOnA,
            keyB
        );

        AuthDbContext dbOnB = AuthTestBuilder.NewContext();
        FederationPeer peerAOnB = await AddPeerAsync(
            dbOnB,
            "server-a",
            "https://a.example",
            FederationTrustState.Trusted,
            keyA
        );

        RecordingJournal journal = new(BanType, Now.UtcDateTime);
        CountingTranslator translator = new();
        CapturingEventBus bus = new();
        FederationInboundGateway gatewayOnB = new(
            dbOnB,
            new FederationEventSigner(dbOnB, keyB.Provider(), clock),
            new FederationOptInService(dbOnB, new CapturingEventBus(), clock),
            translator,
            journal,
            bus,
            [new AcceptSetHandler(BanType)]
        );
        FederationInboundReceiver receiverOnB = new(
            dbOnB,
            gatewayOnB,
            new InMemoryRateLimiterPartitionStore(clock),
            clock
        );

        RoutingHttpHandler wire = new(
            (_, _) => Task.FromResult(FederationHttp.Status(HttpStatusCode.Accepted, "{}"))
        );
        FederationOutboundSender senderOnA = new(
            dbOnA,
            new FederationEventSigner(
                dbOnA,
                senderHasKey ? keyA.Provider() : new MissingSigningKeyProvider(),
                clock
            ),
            new SingleClientFactory(wire)
        );

        return new()
        {
            SenderOnA = senderOnA,
            Wire = wire,
            ReceiverOnB = receiverOnB,
            JournalOnB = journal,
            TranslatorOnB = translator,
            BusOnB = bus,
            DbOnA = dbOnA,
            DbOnB = dbOnB,
            PeerBOnA = peerBOnA.Id,
            PeerAOnB = peerAOnB.Id,
            KeyA = keyA,
            Clock = clock,
        };
    }

    private static FederationEventEnvelope Envelope(DateTimeOffset occurredAt) =>
        new(
            Guid.CreateVersion7(),
            "server-a",
            OriginBroadcasterId: null,
            TargetBroadcasterId: null,
            BanType,
            SchemaVersion: 1,
            PayloadJson: """{"targetTwitchUserId":"9001"}""",
            OccurredAt: occurredAt
        );

    /// <summary>Reads one wire request the way the inbound controller binds it: four headers and the JSON body.</summary>
    private static FederationInboundRequest AsInbound(HttpRequestMessage request, string body) =>
        new(
            Header(request, FederationHeaders.Instance),
            Header(request, FederationHeaders.KeyId),
            Header(request, FederationHeaders.Algorithm),
            Header(request, FederationHeaders.Signature),
            JsonSerializer.Deserialize<FederationEventEnvelope>(body, Json)!
        );

    private static string? Header(HttpRequestMessage request, string name) =>
        request.Headers.Contains(name) switch
        {
            true => request.Headers.GetValues(name).Single(),
            false => null,
        };

    private static async Task<FederationInboundRequest> SendOneAsync(
        Link link,
        FederationEventEnvelope envelope
    )
    {
        Result sent = await link.SenderOnA.SendAsync(link.PeerBOnA, envelope);
        sent.IsSuccess.Should().BeTrue(sent.ErrorMessage);
        (HttpRequestMessage request, string body) = link.Wire.Requests[^1];
        return AsInbound(request, body);
    }

    private static void NothingStored(Link link)
    {
        link.JournalOnB.Appended.Should().BeEmpty();
        link.TranslatorOnB.Calls.Should().Be(0);
        link.BusOnB.EventsOf<FederatedEventReceivedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task The_sender_signs_every_envelope_and_the_receiver_applies_each_one()
    {
        Link link = await BuildAsync();
        FederationEventEnvelope first = Envelope(Now);
        FederationEventEnvelope second = Envelope(Now);

        FederationInboundRequest wireFirst = await SendOneAsync(link, first);
        FederationInboundRequest wireSecond = await SendOneAsync(link, second);

        link.Wire.Requests.Should().HaveCount(2);
        foreach ((HttpRequestMessage request, string _) in link.Wire.Requests)
        {
            request.Method.Should().Be(HttpMethod.Post);
            request
                .RequestUri!.ToString()
                .Should()
                .Be("https://b.example/api/v1/federation/inbound");
        }
        foreach (FederationInboundRequest wire in new[] { wireFirst, wireSecond })
        {
            wire.InstanceId.Should().Be("server-a");
            wire.KeyId.Should().Be("key-a");
            wire.Algorithm.Should().Be(FederationKeyAlgorithm.RsaSha256);
            wire.Signature.Should().NotBeNullOrEmpty();
        }

        Result<FederationInboundOutcome> appliedFirst = await link.ReceiverOnB.ReceiveAsync(
            wireFirst
        );
        Result<FederationInboundOutcome> appliedSecond = await link.ReceiverOnB.ReceiveAsync(
            wireSecond
        );

        appliedFirst.IsSuccess.Should().BeTrue(appliedFirst.ErrorMessage);
        appliedSecond.IsSuccess.Should().BeTrue(appliedSecond.ErrorMessage);
        link.JournalOnB.Appended.Select(a => a.EventId)
            .Should()
            .Equal(first.EventId, second.EventId);
        link.TranslatorOnB.Calls.Should().Be(2);
        link.BusOnB.EventsOf<FederatedEventReceivedEvent>()
            .Select(e => e.PeerId)
            .Should()
            .Equal(link.PeerAOnB, link.PeerAOnB);
    }

    [Fact]
    public async Task A_peer_that_is_not_trusted_gets_nothing()
    {
        Link link = await BuildAsync(trustOfBOnA: FederationTrustState.Pending);

        Result sent = await link.SenderOnA.SendAsync(link.PeerBOnA, Envelope(Now));

        sent.ErrorCode.Should().Be("peer_untrusted");
        link.Wire.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task A_sender_that_cannot_sign_sends_nothing()
    {
        Link link = await BuildAsync(senderHasKey: false);

        Result sent = await link.SenderOnA.SendAsync(link.PeerBOnA, Envelope(Now));

        sent.IsFailure.Should().BeTrue();
        link.Wire.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task The_reason_of_a_failed_send_is_kept_until_a_send_succeeds()
    {
        Link link = await BuildAsync();
        Queue<HttpResponseMessage> answers = new([
            FederationHttp.Status(HttpStatusCode.Forbidden, """{"reason":"peer_untrusted"}"""),
            FederationHttp.Status(HttpStatusCode.Forbidden, """{"reason":"text we do not know"}"""),
            FederationHttp.Status(HttpStatusCode.Accepted, "{}"),
        ]);
        FederationOutboundSender sender = new(
            link.DbOnA,
            new FederationEventSigner(link.DbOnA, link.KeyA.Provider(), link.Clock),
            new SingleClientFactory(
                new RoutingHttpHandler((_, _) => Task.FromResult(answers.Dequeue()))
            )
        );
        FederationPeer peer = (await link.DbOnA.FederationPeers.FindAsync(link.PeerBOnA))!;

        await sender.SendAsync(link.PeerBOnA, Envelope(Now));
        peer.LastSendFailure.Should().Be("peer_untrusted");
        await sender.SendAsync(link.PeerBOnA, Envelope(Now));
        peer.LastSendFailure.Should().Be("UPSTREAM_ERROR");
        await sender.SendAsync(link.PeerBOnA, Envelope(Now));
        peer.LastSendFailure.Should().BeNull();
    }

    [Fact]
    public async Task An_unsigned_request_is_refused_and_nothing_is_stored()
    {
        Link link = await BuildAsync();
        FederationInboundRequest signed = await SendOneAsync(link, Envelope(Now));

        Result<FederationInboundOutcome> result = await link.ReceiverOnB.ReceiveAsync(
            signed with
            {
                Signature = null,
            }
        );

        result.ErrorCode.Should().Be("signature_missing");
        NothingStored(link);
    }

    [Fact]
    public async Task A_tampered_body_is_refused_and_nothing_is_stored()
    {
        Link link = await BuildAsync();
        FederationInboundRequest signed = await SendOneAsync(link, Envelope(Now));

        Result<FederationInboundOutcome> result = await link.ReceiverOnB.ReceiveAsync(
            signed with
            {
                Envelope = signed.Envelope with { PayloadJson = """{"targetTwitchUserId":"1"}""" },
            }
        );

        result.ErrorCode.Should().Be("signature_invalid");
        NothingStored(link);
    }

    [Fact]
    public async Task A_request_from_an_unknown_server_is_refused_and_nothing_is_stored()
    {
        Link link = await BuildAsync();
        FederationInboundRequest signed = await SendOneAsync(link, Envelope(Now));

        Result<FederationInboundOutcome> result = await link.ReceiverOnB.ReceiveAsync(
            signed with
            {
                InstanceId = "server-x",
            }
        );

        result.ErrorCode.Should().Be("key_unknown");
        NothingStored(link);
    }

    [Fact]
    public async Task A_revoked_peer_is_refused_and_nothing_is_stored()
    {
        Link link = await BuildAsync();
        FederationInboundRequest signed = await SendOneAsync(link, Envelope(Now));
        FederationPeerService peersOnB = new(link.DbOnB, new CapturingEventBus(), link.Clock);
        (
            await peersOnB.RevokePeerAsync(
                link.PeerAOnB,
                new("key leaked", Blocked: false),
                Guid.CreateVersion7()
            )
        )
            .IsSuccess.Should()
            .BeTrue();

        Result<FederationInboundOutcome> result = await link.ReceiverOnB.ReceiveAsync(signed);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().BeOneOf("key_unknown", "peer_untrusted");
        NothingStored(link);
    }

    [Fact]
    public async Task A_signed_envelope_older_than_ten_minutes_is_refused_as_replay()
    {
        Link link = await BuildAsync();
        FederationInboundRequest signed = await SendOneAsync(link, Envelope(Now.AddMinutes(-11)));

        Result<FederationInboundOutcome> result = await link.ReceiverOnB.ReceiveAsync(signed);

        result.ErrorCode.Should().Be("replay");
        NothingStored(link);
    }
}
