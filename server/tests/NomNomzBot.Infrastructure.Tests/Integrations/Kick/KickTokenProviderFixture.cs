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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Integrations.Kick;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Integrations.Kick;

/// <summary>
/// A real vault and a real <see cref="KickAccessTokenProvider"/> over one database. Every stored token is
/// still valid, so a call to Kick is a test failure by itself.
/// </summary>
internal sealed class KickTokenProviderFixture
{
    private readonly IntegrationTokenVault _vault;

    public KickTokenProviderFixture()
    {
        Db = AuthTestBuilder.NewContext(Guid.NewGuid().ToString());
        ITokenProtector protector = AuthTestBuilder.RealTokenProtector(
            Db,
            out ISubjectKeyService keys
        );
        IScopeGrantService scopes = Substitute.For<IScopeGrantService>();
        scopes
            .ReconcileGrantedScopesAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success<IReadOnlyList<string>>([]));
        _vault = new(
            Db,
            protector,
            keys,
            scopes,
            new RecordingEventBus(),
            TimeProvider.System,
            NullLogger<IntegrationTokenVault>.Instance
        );
        Provider = new(
            Db,
            _vault,
            AuthTestBuilder.CredentialsProvider(Db, protector, new ConfigurationBuilder().Build()),
            TimeProvider.System,
            new NeverCalledClientFactory(),
            NullLogger<KickAccessTokenProvider>.Instance,
            new ConnectionRefreshGate(),
            Substitute.For<IProviderTokenRejections>()
        );
    }

    public AuthDbContext Db { get; }

    public KickAccessTokenProvider Provider { get; }

    public async Task<Guid> AddChannelAsync(string platform, string accountId, Guid ownerId)
    {
        Channel channel = new()
        {
            Id = Guid.CreateVersion7(),
            Provider = platform,
            ExternalChannelId = accountId,
            Name = $"{platform}-{accountId}",
            NameNormalized = $"{platform}-{accountId}",
            OwnerUserId = ownerId,
        };
        Db.Channels.Add(channel);
        await Db.SaveChangesAsync();
        return channel.Id;
    }

    /// <summary>Stores a connection with a token that is valid for another hour.</summary>
    public async Task<Guid> ConnectAsync(
        Guid? channelId,
        string provider,
        string accountId,
        string accessToken
    )
    {
        Result<IntegrationConnectionDto> stored = await _vault.UpsertConnectionAsync(
            new(
                BroadcasterId: channelId,
                Provider: provider,
                ProviderAccountId: accountId,
                ProviderAccountName: accountId,
                Scopes: ["chat:write"],
                ClientId: null,
                IsByok: false,
                ConnectedByUserId: null,
                SettingsJson: null
            )
        );
        stored.IsSuccess.Should().BeTrue(stored.ErrorMessage);
        await _vault.StoreTokensAsync(
            stored.Value.Id,
            new(accessToken, "refresh-token", null, DateTime.UtcNow.AddHours(1))
        );
        return stored.Value.Id;
    }

    public Task<Guid> ConnectStreamerAsync(Guid? channelId, string accountId, string accessToken) =>
        ConnectAsync(channelId, AuthEnums.IntegrationProvider.Kick, accountId, accessToken);

    public Task<Guid> ConnectOwnBotAsync(Guid channelId, string accountId, string accessToken) =>
        ConnectAsync(channelId, AuthEnums.IntegrationProvider.KickBot, accountId, accessToken);

    private sealed class NeverCalledClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new(new ThrowingHandler(), disposeHandler: false);

        private sealed class ThrowingHandler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken
            ) => throw new InvalidOperationException("No Kick refresh is expected here.");
        }
    }
}
