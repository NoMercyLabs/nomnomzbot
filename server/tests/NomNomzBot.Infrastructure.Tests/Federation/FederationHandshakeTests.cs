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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Federation;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Federation.Entities;
using NomNomzBot.Domain.Federation.Enums;
using NomNomzBot.Infrastructure.Federation;
using NomNomzBot.Infrastructure.Platform.Deployment;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;

namespace NomNomzBot.Infrastructure.Tests.Federation;

/// <summary>
/// WP-XTR-12: two servers exchange their keys through the hosted origin, the way a Stream Deck pairs. Each side
/// ends with the other as a Pending peer holding the other's public key; trust is never set by the handshake.
/// </summary>
public sealed class FederationHandshakeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed class Server
    {
        public required AuthDbContext Db { get; init; }
        public required FederationHandshakeClient Client { get; init; }
        public required FederationDescriptorSigner Signer { get; init; }
        public required FederationTestKey Key { get; init; }
    }

    private sealed class World
    {
        public required FakeTimeProvider Clock { get; init; }
        public required DictionaryCache OriginCache { get; init; }
        public required FederationHandshakeOriginService Origin { get; init; }
        public required RoutingHttpHandler Wire { get; init; }

        public Server NewServer(string instanceId, string baseUrl)
        {
            FederationTestKey key = new($"{instanceId}-key");
            AuthDbContext db = AuthTestBuilder.NewContext();
            FederationDescriptorSigner signer = new(
                key.Provider(),
                key.Configuration(instanceId, baseUrl),
                new DeploymentContext(DeploymentMode.SelfHostFull),
                Clock
            );
            FederationHandshakeClient client = new(
                new SingleClientFactory(Wire),
                key.Configuration(instanceId, baseUrl),
                signer,
                new FederationPeerIntake(
                    signer,
                    new FederationPeerService(db, new CapturingEventBus(), Clock),
                    db,
                    key.Configuration(instanceId, baseUrl),
                    Clock
                )
            );
            return new()
            {
                Db = db,
                Client = client,
                Signer = signer,
                Key = key,
            };
        }
    }

    private static World BuildWorld(DeploymentMode originMode = DeploymentMode.Saas)
    {
        FakeTimeProvider clock = new(Now);
        DictionaryCache cache = new(clock);
        FederationTestKey originKey = new("origin-key");
        FederationHandshakeOriginService origin = new(
            cache,
            new InMemoryRateLimiterPartitionStore(clock),
            new FederationDescriptorSigner(
                originKey.Provider(),
                originKey.Configuration("origin", "https://origin.test"),
                new DeploymentContext(originMode),
                clock
            ),
            new DeploymentContext(originMode)
        );
        RoutingHttpHandler wire = new((request, body) => RouteToOriginAsync(origin, request, body));
        return new()
        {
            Clock = clock,
            OriginCache = cache,
            Origin = origin,
            Wire = wire,
        };
    }

    /// <summary>Plays the origin's three HTTP routes: the JSON in and out the origin controller speaks.</summary>
    private static async Task<HttpResponseMessage> RouteToOriginAsync(
        FederationHandshakeOriginService origin,
        HttpRequestMessage request,
        string body
    )
    {
        string path = request.RequestUri!.AbsolutePath;
        request.RequestUri.GetLeftPart(UriPartial.Authority).Should().Be("https://origin.test");
        return path switch
        {
            FederationHandshakeRoutes.Init => Answer(
                await origin.InitAsync(Read<SignedFederationDescriptor>(body))
            ),
            FederationHandshakeRoutes.Accept => Answer(
                await origin.AcceptAsync(Read<FederationHandshakeAcceptRequest>(body), "client")
            ),
            FederationHandshakeRoutes.Poll => Answer(
                await origin.PollAsync(Read<FederationHandshakePollRequest>(body).HandshakeCode)
            ),
            _ => FederationHttp.Status(HttpStatusCode.NotFound, "{}"),
        };
    }

    private static T Read<T>(string body) => JsonSerializer.Deserialize<T>(body, Json)!;

    private static HttpResponseMessage Answer<T>(Result<T> result) =>
        result.IsSuccess switch
        {
            true => FederationHttp.Status(
                HttpStatusCode.OK,
                JsonSerializer.Serialize(result.Value, Json)
            ),
            false => FederationHttp.Status(
                HttpStatusCode.BadRequest,
                JsonSerializer.Serialize(new { reason = result.ErrorCode }, Json)
            ),
        };

    private static async Task<(FederationPeer Peer, FederationPeerKey Key)> SinglePeerAsync(
        AuthDbContext db
    )
    {
        FederationPeer peer = await db.FederationPeers.SingleAsync();
        FederationPeerKey key = await db.FederationPeerKeys.SingleAsync(k => k.PeerId == peer.Id);
        return (peer, key);
    }

    [Fact]
    public async Task Two_servers_exchange_keys_through_the_origin_and_each_stores_the_other_as_pending()
    {
        World world = BuildWorld();
        Server serverA = world.NewServer("server-a", "https://a.example");
        Server serverB = world.NewServer("server-b", "https://b.example");

        Result<FederationHandshakeStarted> started = await serverA.Client.StartAsync();
        started.IsSuccess.Should().BeTrue(started.ErrorMessage);
        started.Value.UserCode.Should().HaveLength(8);
        started.Value.Fingerprint.Should().Be(FederationKeyFingerprint.Of(serverA.Key.PublicPem));
        started.Value.Fingerprint.Split(' ').Should().HaveCount(8);

        // Before B joins, A's poll is pending and A stores nothing.
        Result<FederationHandshakeProgress> early = await serverA.Client.PollAsync(
            started.Value.HandshakeCode
        );
        early.Value.Status.Should().Be(FederationHandshakeStatus.Pending);
        (await serverA.Db.FederationPeers.CountAsync()).Should().Be(0);

        Result<FederationHandshakePeer> joined = await serverB.Client.JoinAsync(
            started.Value.UserCode
        );
        joined.IsSuccess.Should().BeTrue(joined.ErrorMessage);
        joined.Value.Fingerprint.Should().Be(FederationKeyFingerprint.Of(serverA.Key.PublicPem));

        Result<FederationHandshakeProgress> done = await serverA.Client.PollAsync(
            started.Value.HandshakeCode
        );
        done.Value.Status.Should().Be(FederationHandshakeStatus.Complete);
        done.Value.Peer!.Fingerprint.Should()
            .Be(FederationKeyFingerprint.Of(serverB.Key.PublicPem));

        (FederationPeer peerOnB, FederationPeerKey keyOnB) = await SinglePeerAsync(serverB.Db);
        peerOnB.InstanceId.Should().Be("server-a");
        peerOnB.BaseUrl.Should().Be("https://a.example");
        peerOnB.TrustState.Should().Be(FederationTrustState.Pending);
        peerOnB.LastHandshakeAt.Should().Be(Now.UtcDateTime);
        keyOnB.PublicKey.Should().Be(serverA.Key.PublicPem);
        keyOnB.KeyId.Should().Be("server-a-key");
        keyOnB.Algorithm.Should().Be(FederationKeyAlgorithm.RsaSha256);

        (FederationPeer peerOnA, FederationPeerKey keyOnA) = await SinglePeerAsync(serverA.Db);
        peerOnA.InstanceId.Should().Be("server-b");
        peerOnA.BaseUrl.Should().Be("https://b.example");
        peerOnA.TrustState.Should().Be(FederationTrustState.Pending);
        keyOnA.PublicKey.Should().Be(serverB.Key.PublicPem);

        // The origin keeps nothing once A has collected B's descriptor; a second poll finds no offer.
        world.OriginCache.Keys.Should().BeEmpty();
        Result<FederationHandshakeProgress> again = await serverA.Client.PollAsync(
            started.Value.HandshakeCode
        );
        again.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task A_user_code_works_once_and_a_second_server_gets_nothing()
    {
        World world = BuildWorld();
        Server serverA = world.NewServer("server-a", "https://a.example");
        Server serverB = world.NewServer("server-b", "https://b.example");
        Server serverC = world.NewServer("server-c", "https://c.example");

        Result<FederationHandshakeStarted> started = await serverA.Client.StartAsync();
        (await serverB.Client.JoinAsync(started.Value.UserCode)).IsSuccess.Should().BeTrue();

        Result<FederationHandshakePeer> second = await serverC.Client.JoinAsync(
            started.Value.UserCode
        );

        second.IsFailure.Should().BeTrue();
        (await serverC.Db.FederationPeers.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Two_joins_that_both_still_read_the_code_give_one_winner()
    {
        World world = BuildWorld();
        Server serverA = world.NewServer("server-a", "https://a.example");
        Server serverB = world.NewServer("server-b", "https://b.example");
        Server serverC = world.NewServer("server-c", "https://c.example");
        Result<FederationHandshakeStarted> started = await serverA.Client.StartAsync();
        world.OriginCache.KeepsRemovedEntries = true;

        Result<FederationHandshakePeer> first = await serverB.Client.JoinAsync(
            started.Value.UserCode
        );
        Result<FederationHandshakePeer> second = await serverC.Client.JoinAsync(
            started.Value.UserCode
        );

        first.IsSuccess.Should().BeTrue(first.ErrorMessage);
        second.ErrorCode.Should().Be("HANDSHAKE_CODE_INVALID");
        Result<FederationHandshakeProgress> done = await serverA.Client.PollAsync(
            started.Value.HandshakeCode
        );
        done.Value.Peer!.Peer.InstanceId.Should().Be("server-b");
    }

    [Fact]
    public async Task A_code_older_than_ten_minutes_connects_nothing()
    {
        World world = BuildWorld();
        Server serverA = world.NewServer("server-a", "https://a.example");
        Server serverB = world.NewServer("server-b", "https://b.example");
        Result<FederationHandshakeStarted> started = await serverA.Client.StartAsync();
        world.Clock.Advance(TimeSpan.FromMinutes(11));

        Result<FederationHandshakePeer> late = await serverB.Client.JoinAsync(
            started.Value.UserCode
        );

        late.ErrorCode.Should().Be("HANDSHAKE_CODE_INVALID");
        (await serverB.Db.FederationPeers.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task After_five_wrong_codes_in_a_minute_the_right_code_is_refused_too()
    {
        World world = BuildWorld();
        Server serverA = world.NewServer("server-a", "https://a.example");
        Server serverB = world.NewServer("server-b", "https://b.example");
        Result<FederationHandshakeStarted> started = await serverA.Client.StartAsync();
        for (int attempt = 0; attempt < 5; attempt++)
            (await serverB.Client.JoinAsync("WRONG"))
                .ErrorCode.Should()
                .Be("HANDSHAKE_CODE_INVALID");

        Result<FederationHandshakePeer> blocked = await serverB.Client.JoinAsync(
            started.Value.UserCode
        );

        blocked.ErrorCode.Should().Be("RATE_LIMITED");
        (await serverB.Db.FederationPeers.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task The_origin_refuses_a_tampered_descriptor_and_keeps_no_offer()
    {
        World world = BuildWorld();
        Server serverA = world.NewServer("server-a", "https://a.example");
        SignedFederationDescriptor signed = serverA.Signer.SignOwn().Value;
        SignedFederationDescriptor tampered = signed with
        {
            Descriptor = signed.Descriptor with { BaseUrl = "https://evil.example" },
        };

        Result<FederationHandshakeOffer> result = await world.Origin.InitAsync(tampered);

        result.ErrorCode.Should().Be("signature_invalid");
        world.OriginCache.Keys.Should().BeEmpty();
    }

    [Fact]
    public async Task The_origin_refuses_a_descriptor_signed_more_than_two_minutes_ago()
    {
        World world = BuildWorld();
        Server serverA = world.NewServer("server-a", "https://a.example");
        SignedFederationDescriptor signed = serverA.Signer.SignOwn().Value;
        world.Clock.Advance(TimeSpan.FromMinutes(3));

        Result<FederationHandshakeOffer> result = await world.Origin.InitAsync(signed);

        result.ErrorCode.Should().Be("replay");
        world.OriginCache.Keys.Should().BeEmpty();
    }

    [Fact]
    public async Task A_server_that_is_not_the_hosted_one_answers_not_found_as_origin()
    {
        World world = BuildWorld(DeploymentMode.SelfHostFull);
        Server serverA = world.NewServer("server-a", "https://a.example");

        Result<FederationHandshakeOffer> result = await world.Origin.InitAsync(
            serverA.Signer.SignOwn().Value
        );

        result.ErrorCode.Should().Be("NOT_FOUND");
        world.OriginCache.Keys.Should().BeEmpty();
    }
}
