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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Obs.Entities;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Platform.Security;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// Proves the P.14 secret-custody rules (obs-control.md §1/§9): the OBS-WS password is sealed on
/// write (the stored column never carries the plaintext) and NO read path returns it — the DTO only
/// says whether one exists; null keeps and empty clears the stored secret; only the transport-facing
/// accessor can open it. Bridge setup mints the credential once and rotate replaces it so the old
/// setup URL dies. Reads never write; defaults surface when nothing is stored.
/// </summary>
public sealed class ObsConnectionServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f601");
    private const string Backend = "https://bot-dev-api.nomercy.tv";

    private static (ObsConnectionService Sut, ObsTestDbContext Db) Build() =>
        Build(new FakeTimeProvider());

    private static (ObsConnectionService Sut, ObsTestDbContext Db) Build(TimeProvider clock)
    {
        ObsTestDbContext db = ObsTestDbContext.New();

        // Reversible fake vault: seal = wrap, open = unwrap — lets tests prove what was stored
        // without a real DEK chain.
        ITokenProtector protector = Substitute.For<ITokenProtector>();
        protector
            .ProtectAsync(
                Arg.Any<string>(),
                Arg.Any<TokenProtectionContext>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci => $"sealed({ci.ArgAt<string>(0)})");
        protector
            .TryUnprotectAsync(
                Arg.Any<string?>(),
                Arg.Any<TokenProtectionContext>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
            {
                string? envelope = ci.ArgAt<string?>(0);
                return (envelope is not null && envelope.StartsWith("sealed(")) switch
                {
                    true => envelope["sealed(".Length..^1],
                    false => null,
                };
            });

        return (new(db, protector, clock, new(DeploymentMode.SelfHostFull)), db);
    }

    [Fact]
    public async Task Get_without_a_row_returns_defaults_and_creates_nothing()
    {
        (ObsConnectionService sut, ObsTestDbContext db) = Build();

        Result<ObsConnectionDto> result = await sut.GetAsync(Channel);

        result.IsSuccess.Should().BeTrue();
        result.Value.Mode.Should().Be("direct");
        result.Value.Host.Should().Be("127.0.0.1");
        result.Value.Port.Should().Be(4455);
        result.Value.HasPassword.Should().BeFalse();
        result.Value.IsEnabled.Should().BeFalse();
        (await db.ObsConnections.CountAsync()).Should().Be(0, "reads never write");
    }

    [Fact]
    public async Task The_password_is_sealed_at_rest_and_never_readable_through_the_api()
    {
        (ObsConnectionService sut, ObsTestDbContext db) = Build();

        Result<ObsConnectionDto> upserted = await sut.UpsertAsync(
            Channel,
            new()
            {
                Mode = "direct",
                Password = "obs-ws-secret",
                IsEnabled = true,
            }
        );

        upserted.IsSuccess.Should().BeTrue(upserted.ErrorMessage);
        upserted.Value.HasPassword.Should().BeTrue();

        ObsConnection row = await db.ObsConnections.SingleAsync();
        row.PasswordCipher.Should().Be("sealed(obs-ws-secret)");
        row.PasswordCipher.Should().NotBe("obs-ws-secret", "the column never carries plaintext");

        // The management read exposes only the presence flag; the transport accessor opens it.
        Result<ObsConnectionDto> read = await sut.GetAsync(Channel);
        read.Value.HasPassword.Should().BeTrue();
        (await sut.GetPasswordForTransportAsync(Channel)).Should().Be("obs-ws-secret");
    }

    [Fact]
    public async Task Password_null_keeps_and_empty_clears_the_stored_secret()
    {
        (ObsConnectionService sut, ObsTestDbContext db) = Build();
        await sut.UpsertAsync(Channel, new() { Mode = "direct", Password = "keep-me" });

        // Null = leave the secret alone (an ordinary settings save never wipes it).
        await sut.UpsertAsync(Channel, new() { Mode = "direct", Host = "192.168.2.50" });
        ObsConnection afterKeep = await db.ObsConnections.SingleAsync();
        afterKeep.PasswordCipher.Should().Be("sealed(keep-me)");
        afterKeep.Host.Should().Be("192.168.2.50");

        // Empty string = deliberate clear.
        await sut.UpsertAsync(Channel, new() { Mode = "direct", Password = "" });
        (await db.ObsConnections.SingleAsync()).PasswordCipher.Should().BeNull();
        (await sut.GetPasswordForTransportAsync(Channel)).Should().BeNull();
    }

    [Fact]
    public async Task Bridge_setup_shows_the_address_once_in_the_fragment_and_rotate_shows_a_new_one()
    {
        (ObsConnectionService sut, ObsTestDbContext db) = Build();

        Result<ObsBridgeSetupDto> first = await sut.GetBridgeSetupAsync(Channel, Backend);
        Result<ObsBridgeSetupDto> second = await sut.GetBridgeSetupAsync(Channel, Backend);

        first.IsSuccess.Should().BeTrue(first.ErrorMessage);
        first.Value.IsRevealed.Should().BeTrue();
        string tokenBefore = TokenOf(first.Value);
        (await db.ObsConnections.SingleAsync())
            .BridgeTokenHash.Should()
            .Be(BridgeTokenSeal.Hash(tokenBefore));
        second.Value.IsRevealed.Should().BeFalse("a later read never shows the address again");
        second.Value.BridgeUrl.Should().NotContain(tokenBefore);
        second.Value.BridgeUrl.Should().StartWith($"{Backend}/obs-bridge#token=");

        Result<ObsBridgeSetupDto> rotated = await sut.RotateBridgeTokenAsync(Channel, Backend);

        rotated.IsSuccess.Should().BeTrue(rotated.ErrorMessage);
        rotated.Value.IsRevealed.Should().BeTrue();
        string tokenAfter = TokenOf(rotated.Value);
        tokenAfter.Should().NotBe(tokenBefore);
        (await db.ObsConnections.SingleAsync())
            .BridgeTokenHash.Should()
            .Be(BridgeTokenSeal.Hash(tokenAfter));
    }

    [Fact]
    public async Task Setup_and_rotate_never_store_the_plain_token()
    {
        (ObsConnectionService sut, ObsTestDbContext db) = Build();
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Channel,
                Mode = "bridge",
                BridgeToken = "set-up-before-the-deploy",
                BridgeTokenHash = BridgeTokenSeal.Hash("set-up-before-the-deploy"),
            }
        );
        await db.SaveChangesAsync();

        await sut.RotateBridgeTokenAsync(Channel, Backend);

        ObsConnection row = await db.ObsConnections.SingleAsync();
        row.BridgeToken.Should().BeNull("only the hash is kept");
        row.PreviousBridgeTokenHash.Should().Be(BridgeTokenSeal.Hash("set-up-before-the-deploy"));
        (await sut.GetAsync(Channel)).Value.HasBridgeToken.Should().BeTrue("the hash is the token");
    }

    private static string TokenOf(ObsBridgeSetupDto setup) =>
        setup.BridgeUrl[(setup.BridgeUrl.IndexOf("#token=", StringComparison.Ordinal) + 7)..];

    [Fact]
    public async Task The_connection_says_a_source_still_uses_the_old_address_until_a_rotate()
    {
        FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));
        (ObsConnectionService sut, ObsTestDbContext db) = Build(clock);
        DateTime allowedUntil = clock.GetUtcNow().UtcDateTime.AddDays(60);
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Channel,
                Mode = "bridge",
                BridgeToken = "old-token",
                BridgeTokenHash = BridgeTokenSeal.Hash("old-token"),
                LegacyBridgeAddressAllowedUntil = allowedUntil,
                LegacyBridgeAddressLastUsedAt = clock.GetUtcNow().UtcDateTime,
            }
        );
        await db.SaveChangesAsync();

        ObsConnectionDto before = (await sut.GetAsync(Channel)).Value;
        await sut.RotateBridgeTokenAsync(Channel, Backend);
        ObsConnectionDto after = (await sut.GetAsync(Channel)).Value;

        before.LegacyBridgeAddressInUse.Should().BeTrue();
        before.LegacyBridgeAddressAllowedUntil.Should().Be(allowedUntil);
        after.LegacyBridgeAddressInUse.Should().BeFalse("the new address is the fragment form");
        (await db.ObsConnections.SingleAsync()).LegacyBridgeAddressLastUsedAt.Should().BeNull();
    }

    [Fact]
    public async Task Setup_stores_the_hash_and_rotate_keeps_the_old_hash_for_15_minutes()
    {
        FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));
        (ObsConnectionService sut, ObsTestDbContext db) = Build(clock);

        string oldToken = TokenOf((await sut.GetBridgeSetupAsync(Channel, Backend)).Value);
        ObsConnection minted = await db.ObsConnections.SingleAsync();
        minted.BridgeTokenHash.Should().Be(BridgeTokenSeal.Hash(oldToken));
        minted.PreviousBridgeTokenHash.Should().BeNull("a first mint has nothing to keep");

        string newToken = TokenOf((await sut.RotateBridgeTokenAsync(Channel, Backend)).Value);

        ObsConnection rotated = await db.ObsConnections.SingleAsync();
        rotated.BridgeTokenHash.Should().Be(BridgeTokenSeal.Hash(newToken));
        rotated.PreviousBridgeTokenHash.Should().Be(BridgeTokenSeal.Hash(oldToken));
        rotated
            .PreviousBridgeTokenExpiresAt.Should()
            .Be(new DateTime(2026, 12, 21, 12, 15, 0, DateTimeKind.Utc));
    }
}
