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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Webhooks;
using NomNomzBot.Application.CustomEvents.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Application.Supporters.Dtos;
using NomNomzBot.Domain.CustomEvents.Entities;
using NomNomzBot.Domain.Giveaways.Entities;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Domain.Supporters.Entities;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Infrastructure.CustomEvents;
using NomNomzBot.Infrastructure.Giveaways;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Supporters;
using NomNomzBot.Infrastructure.Supporters.Adapters;
using NomNomzBot.Infrastructure.Tests.Commands;
using NomNomzBot.Infrastructure.Tests.Persistence;
using NomNomzBot.Infrastructure.Tests.Supporters;
using NomNomzBot.Infrastructure.Webhooks;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

/// <summary>
/// What a streamer disconnects or removes leaves no stored secret. Every assertion reads the stored row,
/// deleted rows included, on the production context with its soft-delete interceptor.
/// </summary>
public sealed class RemovedSecretTests : IDisposable
{
    private readonly RealCommandsDb _database = new();

    public void Dispose() => _database.Dispose();

    private static SupporterConnectionServiceTests.PrefixingFakeProtector Protector() => new();

    private InboundWebhookEndpointService Endpoints()
    {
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
        return new(
            _database.Db,
            Protector(),
            subjectKeys,
            config,
            TimeProvider.System,
            _database.Bus
        );
    }

    private SupporterConnectionService Supporters() =>
        new(_database.Db, [new KofiSupporterSource()], Protector(), Endpoints(), []);

    private Task<Result<SupporterConnectionDto>> ConnectKofiAsync(string secret) =>
        Supporters()
            .UpsertAsync(
                RealCommandsDb.Channel,
                RealCommandsDb.Owner,
                new("kofi", "webhook", secret, IntegrationConnectionId: null, IsEnabled: true)
            );

    [Fact]
    public async Task A_removed_supporter_source_keeps_no_secret_in_either_row()
    {
        (await ConnectKofiAsync("first-value")).IsSuccess.Should().BeTrue();
        SupporterConnection live = await _database.Db.SupporterConnections.SingleAsync();
        live.AuthSecretCipher = "sealed:left-on-the-connection";
        await _database.Db.SaveChangesAsync();

        Result removed = await Supporters()
            .DeleteAsync(RealCommandsDb.Channel, RealCommandsDb.Owner, "kofi");

        removed.IsSuccess.Should().BeTrue(removed.ErrorMessage);
        SupporterConnection connection = await _database
            .Db.SupporterConnections.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync();
        connection.DeletedAt.Should().NotBeNull();
        connection.AuthSecretCipher.Should().BeNull();
        connection.InboundWebhookEndpointId.Should().BeNull();
        InboundWebhookEndpoint endpoint = await _database
            .Db.InboundWebhookEndpoints.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync();
        endpoint.DeletedAt.Should().NotBeNull();
        endpoint.VerificationSecretEnvelope.Should().BeEmpty();
    }

    [Fact]
    public async Task Connect_remove_and_connect_with_a_secret_succeeds()
    {
        (await ConnectKofiAsync("first-value")).IsSuccess.Should().BeTrue();
        await Supporters().DeleteAsync(RealCommandsDb.Channel, RealCommandsDb.Owner, "kofi");

        Result<SupporterConnectionDto> again = await ConnectKofiAsync("second-value");

        again.IsSuccess.Should().BeTrue(again.ErrorMessage);
        InboundWebhookEndpoint endpoint = await _database
            .Db.InboundWebhookEndpoints.AsNoTracking()
            .SingleAsync();
        endpoint.VerificationSecretEnvelope.Should().Be("sealed:second-value");
        again.Value.HasSecret.Should().BeTrue();
        again.Value.EndpointUrl.Should().EndWith(endpoint.Token);
    }

    [Fact]
    public async Task A_source_linked_to_a_deleted_endpoint_heals_on_setup()
    {
        (await ConnectKofiAsync("first-value")).IsSuccess.Should().BeTrue();
        InboundWebhookEndpoint old = await _database.Db.InboundWebhookEndpoints.SingleAsync();
        old.DeletedAt = DateTime.UtcNow;
        await _database.Db.SaveChangesAsync();

        Result<SupporterConnectionDto> again = await ConnectKofiAsync("second-value");

        again.IsSuccess.Should().BeTrue(again.ErrorMessage);
        SupporterConnection connection = await _database
            .Db.SupporterConnections.AsNoTracking()
            .SingleAsync();
        connection.InboundWebhookEndpointId.Should().NotBe(old.Id);
        again.Value.EndpointUrl.Should().NotBeNull();
    }

    [Fact]
    public async Task A_revoked_connection_keeps_no_token_cipher_not_even_on_an_older_deleted_token()
    {
        IntegrationConnection connection = new()
        {
            BroadcasterId = RealCommandsDb.Channel,
            Provider = "spotify",
            Status = "connected",
        };
        _database.Db.IntegrationConnections.Add(connection);
        _database.Db.IntegrationTokens.AddRange(
            new IntegrationToken
            {
                ConnectionId = connection.Id,
                TokenType = "access",
                CipherText = "sealed:access",
            },
            new IntegrationToken
            {
                ConnectionId = connection.Id,
                TokenType = "refresh",
                CipherText = "sealed:refresh",
                DeletedAt = DateTime.UtcNow.AddDays(-1),
            }
        );
        await _database.Db.SaveChangesAsync();
        IntegrationTokenVault vault = new(
            _database.Db,
            Protector(),
            Substitute.For<ISubjectKeyService>(),
            Substitute.For<IScopeGrantService>(),
            _database.Bus,
            TimeProvider.System,
            NullLogger<IntegrationTokenVault>.Instance
        );

        Result revoked = await vault.RevokeConnectionAsync(connection.Id, "user_disconnect");

        revoked.IsSuccess.Should().BeTrue(revoked.ErrorMessage);
        List<IntegrationToken> tokens = await _database
            .Db.IntegrationTokens.IgnoreQueryFilters()
            .AsNoTracking()
            .ToListAsync();
        tokens.Should().HaveCount(2);
        tokens.Should().OnlyContain(token => token.CipherText == "" && token.DeletedAt != null);
    }

    [Fact]
    public async Task A_deleted_outbound_webhook_keeps_no_signing_secret()
    {
        OutboundWebhookEndpoint endpoint = new()
        {
            BroadcasterId = RealCommandsDb.Channel,
            Name = "out",
            Fqdn = "hooks.example.test",
            SigningSecretEnvelope = "sealed:primary",
            SecondarySigningSecretEnvelope = "sealed:secondary",
        };
        _database.Db.OutboundWebhookEndpoints.Add(endpoint);
        await _database.Db.SaveChangesAsync();
        OutboundWebhookEndpointService service = new(
            _database.Db,
            Protector(),
            Substitute.For<ISubjectKeyService>(),
            TimeProvider.System,
            _database.Bus,
            null!,
            null!,
            null!
        );

        Result deleted = await service.DeleteAsync(RealCommandsDb.Channel, endpoint.Id);

        deleted.IsSuccess.Should().BeTrue(deleted.ErrorMessage);
        OutboundWebhookEndpoint stored = await _database
            .Db.OutboundWebhookEndpoints.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync();
        stored.SigningSecretEnvelope.Should().BeEmpty();
        stored.SecondarySigningSecretEnvelope.Should().BeNull();
    }

    [Fact]
    public async Task A_deleted_custom_data_source_keeps_no_sign_in_secret()
    {
        CustomDataSource source = new()
        {
            BroadcasterId = RealCommandsDb.Channel,
            Name = "heart",
            DisplayName = "Heart",
            SourceKind = "poll",
            AuthSecretCipher = "sealed:source",
            CreatedByUserId = RealCommandsDb.Owner,
        };
        _database.Db.CustomDataSources.Add(source);
        await _database.Db.SaveChangesAsync();
        CustomDataSourceService service = new(
            _database.Db,
            Protector(),
            Substitute.For<ICustomDataIngestService>(),
            Substitute.For<ICustomDataEgressFetcher>(),
            [],
            Substitute.For<IInboundWebhookEndpointService>(),
            _database.Bus
        );

        Result deleted = await service.DeleteAsync(
            RealCommandsDb.Channel,
            source.Id,
            RealCommandsDb.Owner
        );

        deleted.IsSuccess.Should().BeTrue(deleted.ErrorMessage);
        CustomDataSource stored = await _database
            .Db.CustomDataSources.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync();
        stored.AuthSecretCipher.Should().BeNull();
    }

    [Fact]
    public async Task Startup_clears_rows_removed_earlier_and_leaves_live_rows_alone()
    {
        SupporterConnection removed = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = RealCommandsDb.Channel,
            SourceKey = "kofi",
            AuthSecretCipher = "sealed:old",
            DeletedAt = DateTime.UtcNow.AddDays(-2),
        };
        SupporterConnection live = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = RealCommandsDb.Channel,
            SourceKey = "patreon",
            AuthSecretCipher = "sealed:live",
        };
        _database.Db.SupporterConnections.AddRange(removed, live);
        _database.Db.Services.Add(
            new()
            {
                Name = "spotify",
                BroadcasterId = RealCommandsDb.Channel,
                AccessToken = "sealed:copy",
            }
        );
        _database.Db.IntegrationConnections.Add(
            new()
            {
                BroadcasterId = RealCommandsDb.Channel,
                Provider = "spotify",
                Status = "revoked",
            }
        );
        await _database.Db.SaveChangesAsync();
        RemovedSecretShredSeeder seeder = new(
            _database.Db,
            new MusicProviderTokenMirror(
                _database.Db,
                Protector(),
                NullLogger<MusicProviderTokenMirror>.Instance
            )
        );

        await seeder.SeedAsync();

        Dictionary<string, string?> ciphers = await _database
            .Db.SupporterConnections.IgnoreQueryFilters()
            .AsNoTracking()
            .ToDictionaryAsync(row => row.SourceKey, row => row.AuthSecretCipher);
        ciphers["kofi"].Should().BeNull();
        ciphers["patreon"].Should().Be("sealed:live");
        (await _database.Db.Services.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Startup_keeps_the_music_copy_of_a_connected_login()
    {
        _database.Db.Services.Add(
            new()
            {
                Name = "spotify",
                BroadcasterId = RealCommandsDb.Channel,
                AccessToken = "sealed:copy",
            }
        );
        _database.Db.IntegrationConnections.Add(
            new()
            {
                BroadcasterId = RealCommandsDb.Channel,
                Provider = "spotify",
                Status = "connected",
            }
        );
        await _database.Db.SaveChangesAsync();
        RemovedSecretShredSeeder seeder = new(
            _database.Db,
            new MusicProviderTokenMirror(
                _database.Db,
                Protector(),
                NullLogger<MusicProviderTokenMirror>.Instance
            )
        );

        await seeder.SeedAsync();

        (await _database.Db.Services.SingleAsync()).AccessToken.Should().Be("sealed:copy");
    }

    [Fact]
    public async Task A_deleted_code_pool_keeps_no_code()
    {
        GiveawayCodePool pool = new() { BroadcasterId = RealCommandsDb.Channel, Name = "keys" };
        _database.Db.GiveawayCodePools.Add(pool);
        _database.Db.GiveawayCodes.Add(
            new()
            {
                BroadcasterId = RealCommandsDb.Channel,
                CodePoolId = pool.Id,
                CodeCipher = "sealed:code",
            }
        );
        await _database.Db.SaveChangesAsync();
        GiveawayCodePoolService service = new(
            _database.Db,
            Protector(),
            TimeProvider.System,
            new PassThroughUnitOfWork()
        );

        Result deleted = await service.DeletePoolAsync(RealCommandsDb.Channel, pool.Id);

        deleted.IsSuccess.Should().BeTrue(deleted.ErrorMessage);
        GiveawayCode stored = await _database
            .Db.GiveawayCodes.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync();
        stored.CodeCipher.Should().BeEmpty();
    }
}
