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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Federation;
using NomNomzBot.Application.DTOs.Federation;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Infrastructure.Federation;
using NomNomzBot.Infrastructure.Platform.Deployment;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;

namespace NomNomzBot.Infrastructure.Tests.Federation;

/// <summary>
/// WP-XTR-12b: a server is added by address or pasted descriptor. It lands as Pending, a new key of a known
/// server waits for a person, and an address never leads to an internal host.
/// </summary>
public sealed class FederationPeerImportTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Actor = Guid.Parse("0192a000-0000-7000-8000-000000000f12");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed class Home
    {
        public required AuthDbContext Db { get; init; }
        public required FederationPeerService Peers { get; init; }
        public required FederationPeerImporter Importer { get; init; }
        public required RoutingHttpHandler Wire { get; init; }
    }

    private static FederationDescriptorSigner SignerOf(string instanceId, FederationTestKey key) =>
        new(
            key.Provider(),
            key.Configuration(instanceId, $"https://{instanceId}.example"),
            new DeploymentContext(DeploymentMode.SelfHostFull),
            new FakeTimeProvider(Now)
        );

    private static Home BuildHome(string answer = "{}")
    {
        FakeTimeProvider clock = new(Now);
        FederationTestKey key = new("home-key");
        AuthDbContext db = AuthTestBuilder.NewContext();
        FederationPeerService peers = new(db, new CapturingEventBus(), clock);
        RoutingHttpHandler wire = new(
            (_, _) => Task.FromResult(FederationHttp.Status(HttpStatusCode.OK, answer))
        );
        FederationPeerIntake intake = new(
            SignerOf("home", key),
            peers,
            db,
            key.Configuration("home", "https://home.example"),
            clock
        );
        return new()
        {
            Db = db,
            Peers = peers,
            Importer = new(new SingleClientFactory(wire), intake),
            Wire = wire,
        };
    }

    [Fact]
    public async Task A_server_added_by_address_is_stored_as_pending_with_the_key_it_publishes()
    {
        FederationTestKey key = new("other-key");
        PublishedFederationDescriptor published = new FederationDescriptorPublisher(
            SignerOf("other", key)
        )
            .Publish()
            .Value;
        string body = JsonSerializer.Serialize(published, Json);
        Home home = BuildHome(body);

        Result<FederationHandshakePeer> added = await home.Importer.ImportAsync(
            new("https://other.example", Descriptor: null)
        );

        added.IsSuccess.Should().BeTrue(added.ErrorMessage);
        home.Wire.Requests.Should()
            .ContainSingle()
            .Which.Request.RequestUri!.ToString()
            .Should()
            .Be("https://other.example/.well-known/federation-descriptor");
        added.Value.Fingerprint.Should().Be(published.Fingerprint);
        added.Value.Peer.TrustState.Should().Be("pending");
        added.Value.Peer.ActiveKeys.Should().ContainSingle(stored => stored.KeyId == "other-key");
        body.Should().NotContain("PRIVATE");
        published.ProtocolVersion.Should().Be(1);
    }

    [Fact]
    public async Task A_new_key_of_a_trusted_server_is_not_active_until_a_person_accepts_it()
    {
        Home home = BuildHome();
        SignedFederationDescriptor first = SignerOf("other", new("key-1")).SignOwn().Value;
        SignedFederationDescriptor rotated = SignerOf("other", new("key-2")).SignOwn().Value;
        Guid peerId = (await home.Importer.ImportAsync(new(Address: null, first))).Value.Peer.Id;
        await home.Peers.TrustPeerAsync(peerId, Actor);

        FederationPeerDto waiting = (await home.Importer.ImportAsync(new(Address: null, rotated)))
            .Value
            .Peer;

        waiting.ActiveKeys.Should().ContainSingle(key => key.KeyId == "key-1");
        waiting.AwaitingKeys.Should().ContainSingle(key => key.KeyId == "key-2" && !key.IsActive);

        await home.Peers.AcceptPeerKeyAsync(peerId, "key-2");

        FederationPeerDto accepted = (await home.Peers.GetPeerAsync(peerId)).Value;
        accepted.ActiveKeys.Select(key => key.KeyId).Should().BeEquivalentTo("key-1", "key-2");
        accepted.AwaitingKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task Another_key_under_a_known_key_id_is_refused_and_the_stored_key_stays()
    {
        Home home = BuildHome();
        FederationTestKey original = new("same-id");
        await home.Importer.ImportAsync(
            new(Address: null, SignerOf("other", original).SignOwn().Value)
        );

        Result<FederationHandshakePeer> swapped = await home.Importer.ImportAsync(
            new(Address: null, SignerOf("other", new("same-id")).SignOwn().Value)
        );

        swapped.ErrorCode.Should().Be("ALREADY_EXISTS");
        (await home.Db.FederationPeerKeys.SingleAsync()).PublicKey.Should().Be(original.PublicPem);
    }

    [Fact]
    public async Task A_blocked_server_cannot_offer_a_key_again()
    {
        Home home = BuildHome();
        SignedFederationDescriptor signed = SignerOf("other", new("key-1")).SignOwn().Value;
        Guid peerId = (await home.Importer.ImportAsync(new(Address: null, signed))).Value.Peer.Id;
        await home.Peers.RevokePeerAsync(peerId, new("abuse", Blocked: true), Actor);

        Result<FederationHandshakePeer> again = await home.Importer.ImportAsync(
            new(Address: null, signed)
        );

        again.ErrorCode.Should().Be("PEER_BLOCKED");
        (await home.Db.FederationPeerKeys.SingleAsync()).IsAwaitingAcceptance.Should().BeFalse();
    }

    [Fact]
    public async Task This_server_itself_is_refused_and_nothing_is_stored()
    {
        Home home = BuildHome();

        Result<FederationHandshakePeer> self = await home.Importer.ImportAsync(
            new(Address: null, SignerOf("home", new("home-key")).SignOwn().Value)
        );

        self.ErrorCode.Should().Be("VALIDATION_FAILED");
        (await home.Db.FederationPeers.CountAsync()).Should().Be(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("other.example")]
    [InlineData("http://other.example")]
    [InlineData("https://localhost")]
    [InlineData("https://127.0.0.1")]
    [InlineData("https://10.0.0.5:5080")]
    [InlineData("https://[::1]")]
    [InlineData("https://bot.internal")]
    [InlineData("https://name:word@other.example")]
    public async Task An_address_that_is_not_public_https_sends_no_request(string? address)
    {
        Home home = BuildHome();

        Result<FederationHandshakePeer> refused = await home.Importer.ImportAsync(
            new(address, Descriptor: null)
        );

        refused.ErrorCode.Should().Be("VALIDATION_FAILED");
        home.Wire.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task The_registered_peer_client_refuses_an_internal_answer_and_follows_no_redirect()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Encryption:Key"] = Convert.ToBase64String(new byte[32]),
                    ["Jwt:Secret"] = "test-secret-key-at-least-32-characters-long!!",
                    ["ConnectionStrings:DefaultConnection"] =
                        "Host=localhost;Database=federation_peer;Username=test;Password=test",
                }
            )
            .Build();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton(configuration);
        services.AddInfrastructure(configuration);
        await using ServiceProvider provider = services.BuildServiceProvider();

        // "localhost" is a name that resolves to an internal address, as a changed DNS answer would.
        using HttpRequestMessage request = new(HttpMethod.Get, "https://localhost/");
        Result<HttpResponseMessage> sent = await FederationWire.SendAsync(
            provider
                .GetRequiredService<IHttpClientFactory>()
                .CreateClient(FederationWire.PeerHttpClientName),
            request,
            CancellationToken.None
        );
        sent.ErrorCode.Should().Be("EGRESS_NOT_ALLOWED");

        HttpMessageHandler? handler = provider
            .GetRequiredService<IHttpMessageHandlerFactory>()
            .CreateHandler(FederationWire.PeerHttpClientName);
        while (handler is DelegatingHandler outer)
            handler = outer.InnerHandler;
        handler.Should().BeOfType<SocketsHttpHandler>().Which.AllowAutoRedirect.Should().BeFalse();
    }
}
