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
using Microsoft.Extensions.Configuration;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Services;
using NomNomzBot.Application.Supporters.Dtos;
using NomNomzBot.Application.Supporters.Services;
using NomNomzBot.Domain.Supporters.Entities;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Domain.Webhooks.Enums;
using NomNomzBot.Infrastructure.Supporters;
using NomNomzBot.Infrastructure.Supporters.Adapters;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Webhooks;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Supporters;

/// <summary>
/// Proves the connection surface (supporter-events.md §5): a connection is the enforced enable-toggle for a
/// provider — upsert validates the source + ingress mode, a webhook secret one-step provisions (then rotates)
/// the inbound endpoint whose ingest URL rides back on the DTO, a socket/ws/poll secret seals onto the
/// connection, reconnect-after-delete leaves a single row (no duplicate), disconnecting retires the
/// provisioned endpoint, and the events list filters + orders. Assertions are on the persisted rows and the
/// returned DTO shape.
/// </summary>
public sealed class SupporterConnectionServiceTests
{
    private static readonly Guid Tenant = Guid.Parse("019f2900-2222-7000-8000-000000000001");
    private static readonly Guid Actor = Guid.Parse("019f2900-2222-7000-8000-0000000000aa");

    private static async Task<(
        SupporterConnectionService Service,
        SupporterTestDbContext Db
    )> BuildAsync(ISupporterProviderProvisioner? provisioner = null)
    {
        SupporterTestDbContext db = SupporterTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = Tenant,
                TwitchChannelId = "1001",
                OwnerUserId = Guid.NewGuid(),
                Name = "c",
                NameNormalized = "c",
            }
        );
        await db.SaveChangesAsync();

        // The REAL endpoint service (over the same db + a transparent protector), so one-step provisioning is
        // proven by the actual endpoint row + its ingest URL — not a mock's say-so.
        ISubjectKeyService subjectKeys = Substitute.For<ISubjectKeyService>();
        subjectKeys
            .GetOrCreateSubjectKeyAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Guid.NewGuid()));
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?> { ["App:BaseUrl"] = "https://bot.example.test" }
            )
            .Build();
        InboundWebhookEndpointService endpoints = new(
            db,
            new PrefixingFakeProtector(),
            subjectKeys,
            config,
            TimeProvider.System,
            new RecordingEventBus()
        );

        return (
            new(
                db,
                [
                    new KofiSupporterSource(),
                    new DonordriveSupporterSource(),
                    new PatreonSupporterSource(),
                ],
                new PrefixingFakeProtector(),
                endpoints,
                provisioner is null ? [] : [provisioner]
            ),
            db
        );
    }

    /// <summary>
    /// A transparent stand-in for the AEAD protector: seals as <c>sealed:&lt;plaintext&gt;</c>. The service's
    /// behavior under test is WHAT it stores/keeps (the protector's output, preserved across re-upserts) —
    /// the envelope crypto itself is proven by the crypto suites.
    /// </summary>
    internal sealed class PrefixingFakeProtector : ITokenProtector
    {
        public Task<string> ProtectAsync(
            string plaintext,
            TokenProtectionContext context,
            CancellationToken cancellationToken = default
        ) => Task.FromResult($"sealed:{plaintext}");

        public Task<string?> TryUnprotectAsync(
            string? sealedEnvelope,
            TokenProtectionContext context,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                (sealedEnvelope is not null && sealedEnvelope.StartsWith("sealed:")) switch
                {
                    true => sealedEnvelope["sealed:".Length..],
                    false => null,
                }
            );
    }

    [Fact]
    public async Task UpsertAsync_CreatesEnabledKofiConnection()
    {
        (SupporterConnectionService service, SupporterTestDbContext db) = await BuildAsync();

        Result<SupporterConnectionDto> result = await service.UpsertAsync(
            Tenant,
            Actor,
            new("kofi", "webhook", null, null, IsEnabled: true)
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.SourceKey.Should().Be("kofi");
        result.Value.IsEnabled.Should().BeTrue();
        result.Value.HasSecret.Should().BeFalse();

        SupporterConnection stored = await db.SupporterConnections.SingleAsync();
        stored.SourceKey.Should().Be("kofi");
        stored.ConnectionMode.Should().Be("webhook");
        stored.IsEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task UpsertAsync_TurningASourceOff_KeepsTheConnectedAccount()
    {
        (SupporterConnectionService service, SupporterTestDbContext db) = await BuildAsync();
        Guid account = Guid.CreateVersion7();
        await service.UpsertAsync(Tenant, Actor, new("patreon", "webhook", null, account, true));

        Result<SupporterConnectionDto> result = await service.UpsertAsync(
            Tenant,
            Actor,
            new("patreon", "webhook", null, null, IsEnabled: false)
        );

        result.Value.IntegrationConnectionId.Should().Be(account);
        (await db.SupporterConnections.SingleAsync()).IntegrationConnectionId.Should().Be(account);
    }

    [Fact]
    public async Task UpsertAsync_ANewSecret_ForgetsTheOldErrorAndReadsHistoryAgain()
    {
        (SupporterConnectionService service, SupporterTestDbContext db) = await BuildAsync();
        await service.UpsertAsync(
            Tenant,
            Actor,
            new("donordrive", "poll", "https://feed.example.test/a", null, true)
        );
        (await db.SupporterConnections.SingleAsync()).Status = "error";
        await db.SaveChangesAsync();

        Result<SupporterConnectionDto> result = await service.UpsertAsync(
            Tenant,
            Actor,
            new("donordrive", "poll", "https://feed.example.test/b", null, true)
        );

        result.Value.Status.Should().Be("idle");
    }

    [Fact]
    public async Task UpsertAsync_WithAWebhookSecret_ProvisionsTheInboundEndpointInOneStep()
    {
        (SupporterConnectionService service, SupporterTestDbContext db) = await BuildAsync();

        Result<SupporterConnectionDto> result = await service.UpsertAsync(
            Tenant,
            Actor,
            new("kofi", "webhook", "kofi-verify-token", null, true)
        );

        result.IsSuccess.Should().BeTrue();
        // The real consequence: a live Ko-fi inbound endpoint exists, sealed with the pass-through secret…
        InboundWebhookEndpoint endpoint = await db.InboundWebhookEndpoints.SingleAsync();
        endpoint.AdapterKind.Should().Be(WebhookAdapterKind.Kofi);
        endpoint.IsEnabled.Should().BeTrue();
        endpoint.VerificationSecretEnvelope.Should().Be("sealed:kofi-verify-token");
        // …linked from the connection (which itself stores NO secret)…
        SupporterConnection stored = await db.SupporterConnections.SingleAsync();
        stored.InboundWebhookEndpointId.Should().Be(endpoint.Id);
        stored
            .AuthSecretCipher.Should()
            .BeNull("the webhook secret lives on the endpoint, never here");
        // …and the ingest URL to paste into Ko-fi rides back on the DTO.
        result
            .Value.EndpointUrl.Should()
            .Be($"https://bot.example.test/api/v1/webhooks/in/{endpoint.Token}");
        result.Value.HasSecret.Should().BeTrue();
    }

    [Fact]
    public async Task UpsertAsync_ASecondSecret_RotatesTheSameEndpoint_NeverDuplicates()
    {
        (SupporterConnectionService service, SupporterTestDbContext db) = await BuildAsync();
        await service.UpsertAsync(Tenant, Actor, new("kofi", "webhook", "first-token", null, true));

        Result<SupporterConnectionDto> rotated = await service.UpsertAsync(
            Tenant,
            Actor,
            new("kofi", "webhook", "second-token", null, true)
        );

        rotated.IsSuccess.Should().BeTrue();
        InboundWebhookEndpoint endpoint = await db.InboundWebhookEndpoints.SingleAsync();
        endpoint.VerificationSecretEnvelope.Should().Be("sealed:second-token");
    }

    [Fact]
    public async Task UpsertAsync_OAuthProvisionedProvider_RegistersProviderSide_WithAPlaceholderSealedEndpoint()
    {
        Guid oauthConnection = Guid.Parse("019f2900-2222-7000-8000-0000000000bb");
        RecordingProvisioner provisioner = new();
        (SupporterConnectionService service, SupporterTestDbContext db) = await BuildAsync(
            provisioner
        );

        Result<SupporterConnectionDto> result = await service.UpsertAsync(
            Tenant,
            Actor,
            new(
                "patreon",
                "webhook",
                null, // no manual secret — the PROVIDER mints it
                oauthConnection,
                IsEnabled: true
            )
        );

        result.IsSuccess.Should().BeTrue();
        // The endpoint was created before provisioning, sealed with an unguessable placeholder…
        InboundWebhookEndpoint endpoint = await db.InboundWebhookEndpoints.SingleAsync();
        endpoint.AdapterKind.Should().Be(WebhookAdapterKind.Patreon);
        endpoint.VerificationSecretEnvelope.Should().StartWith("sealed:");
        endpoint
            .VerificationSecretEnvelope.Length.Should()
            .BeGreaterThan(40, "a random 32-byte hex placeholder");
        // …and the provisioner was driven with the real endpoint id + its ingest URL + the OAuth connection.
        provisioner.Calls.Should().HaveCount(1);
        provisioner.Calls[0].EndpointId.Should().Be(endpoint.Id);
        provisioner.Calls[0].IntegrationConnectionId.Should().Be(oauthConnection);
        provisioner.Calls[0].IngestUrl.Should().Contain(endpoint.Token);
        result.Value.EndpointUrl.Should().Contain(endpoint.Token);
    }

    [Fact]
    public async Task UpsertAsync_ProviderProvisioningFailure_MarksErrorAndStaysRetryable()
    {
        RecordingProvisioner provisioner = new() { Fail = true };
        (SupporterConnectionService service, SupporterTestDbContext db) = await BuildAsync(
            provisioner
        );

        Result<SupporterConnectionDto> result = await service.UpsertAsync(
            Tenant,
            Actor,
            new("patreon", "webhook", null, Guid.NewGuid(), IsEnabled: true)
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("PROVISIONING_FAILED");
        // The row persists in error so a later re-upsert re-provisions — the connect is retryable, not lost.
        SupporterConnection stored = await db.SupporterConnections.SingleAsync();
        stored.Status.Should().Be("error");
        stored.InboundWebhookEndpointId.Should().NotBeNull();
    }

    /// <summary>Records provisioning calls; optionally fails — the provider-side API itself is proven in
    /// <see cref="PatreonWebhookProvisionerTests"/> against scripted Patreon responses.</summary>
    private sealed class RecordingProvisioner : ISupporterProviderProvisioner
    {
        public sealed record Call(Guid IntegrationConnectionId, Guid EndpointId, string IngestUrl);

        public bool Fail { get; init; }
        public List<Call> Calls { get; } = [];

        public string SourceKey => "patreon";

        public Task<Result> ProvisionAsync(
            Guid broadcasterId,
            Guid integrationConnectionId,
            Guid endpointId,
            string ingestUrl,
            CancellationToken ct = default
        )
        {
            Calls.Add(new(integrationConnectionId, endpointId, ingestUrl));
            return Task.FromResult(
                Fail ? Result.Failure("Patreon said no.", "PROVISIONING_FAILED") : Result.Success()
            );
        }
    }

    [Fact]
    public async Task DeleteAsync_RetiresTheProvisionedEndpointWithTheConnection()
    {
        (SupporterConnectionService service, SupporterTestDbContext db) = await BuildAsync();
        await service.UpsertAsync(
            Tenant,
            Actor,
            new("kofi", "webhook", "kofi-verify-token", null, true)
        );

        Result deleted = await service.DeleteAsync(Tenant, Actor, "kofi");

        deleted.IsSuccess.Should().BeTrue();
        // The dead ingest URL stops resolving: the auto-provisioned endpoint is soft-deleted too.
        (await db.InboundWebhookEndpoints.SingleAsync())
            .DeletedAt.Should()
            .NotBeNull();
    }

    [Fact]
    public async Task UpsertAsync_RejectsUnknownSourceAndWrongMode()
    {
        (SupporterConnectionService service, _) = await BuildAsync();

        Result<SupporterConnectionDto> unknown = await service.UpsertAsync(
            Tenant,
            Actor,
            new("bogus", "webhook", null, null, true)
        );
        unknown.IsFailure.Should().BeTrue();
        unknown.ErrorCode.Should().Be("VALIDATION_FAILED");

        // Ko-fi ingests via webhook, not socket — a mismatched mode is rejected.
        Result<SupporterConnectionDto> wrongMode = await service.UpsertAsync(
            Tenant,
            Actor,
            new("kofi", "socket", null, null, true)
        );
        wrongMode.IsFailure.Should().BeTrue();
        wrongMode.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task UpsertAsync_SealsAPollProviderSecret_AndKeepsItWhenOmittedOnReUpsert()
    {
        (SupporterConnectionService service, SupporterTestDbContext db) = await BuildAsync();

        Result<SupporterConnectionDto> created = await service.UpsertAsync(
            Tenant,
            Actor,
            new(
                "donordrive",
                "poll",
                "https://www.extra-life.org/api/participants/12345/donations",
                null,
                IsEnabled: true
            )
        );

        created.IsSuccess.Should().BeTrue();
        created.Value.HasSecret.Should().BeTrue();
        SupporterConnection stored = await db.SupporterConnections.SingleAsync();
        // Sealed via the protector — never the plaintext feed URL in the column.
        stored
            .AuthSecretCipher.Should()
            .Be("sealed:https://www.extra-life.org/api/participants/12345/donations");

        // A later toggle that omits the secret must keep the stored credential, not wipe it.
        Result<SupporterConnectionDto> toggled = await service.UpsertAsync(
            Tenant,
            Actor,
            new("donordrive", "poll", null, null, IsEnabled: false)
        );

        toggled.IsSuccess.Should().BeTrue();
        toggled.Value.HasSecret.Should().BeTrue();
        (await db.SupporterConnections.SingleAsync())
            .AuthSecretCipher.Should()
            .Be("sealed:https://www.extra-life.org/api/participants/12345/donations");
    }

    [Fact]
    public async Task DeleteThenReconnect_LeavesASingleRow()
    {
        (SupporterConnectionService service, SupporterTestDbContext db) = await BuildAsync();
        await service.UpsertAsync(Tenant, Actor, new("kofi", "webhook", null, null, true));

        Result deleted = await service.DeleteAsync(Tenant, Actor, "kofi");
        deleted.IsSuccess.Should().BeTrue();

        Result<SupporterConnectionDto> reconnected = await service.UpsertAsync(
            Tenant,
            Actor,
            new("kofi", "webhook", null, null, true)
        );
        reconnected.IsSuccess.Should().BeTrue();

        // Reconnect must not orphan a second row for the same (broadcaster, source).
        (await db.SupporterConnections.IgnoreQueryFilters().CountAsync())
            .Should()
            .Be(1);
    }

    [Fact]
    public async Task ListEventsAsync_FiltersByKind_NewestFirst()
    {
        (SupporterConnectionService service, SupporterTestDbContext db) = await BuildAsync();
        DateTime baseTime = new(2026, 7, 11, 0, 0, 0, DateTimeKind.Utc);
        db.SupporterEvents.AddRange(
            Event("tip", "t1", baseTime),
            Event("membership", "m1", baseTime.AddMinutes(1)),
            Event("tip", "t2", baseTime.AddMinutes(2))
        );
        await db.SaveChangesAsync();

        Result<PagedList<SupporterEventDto>> tips = await service.ListEventsAsync(
            Tenant,
            new(1, 25, "tip", null)
        );

        tips.IsSuccess.Should().BeTrue();
        tips.Value.TotalCount.Should().Be(2);
        tips.Value.Items.Select(e => e.SupporterDisplayName).Should().Equal("t2", "t1"); // newest first
    }

    private static SupporterEvent Event(string kind, string tx, DateTime receivedAt) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = Tenant,
            SourceKey = "kofi",
            Kind = kind,
            SupporterDisplayName = tx,
            ProviderTransactionId = tx,
            ReceivedAt = receivedAt,
        };
}
