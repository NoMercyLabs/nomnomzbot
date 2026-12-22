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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Platform.Security;

/// <summary>
/// Token custody threat model, section 6 (T1, T5, T9): the root key that unlocks stored tokens is kept apart
/// from the data. A copy of the database plus a copy of the app's data volume, taken without the deployment
/// key, cannot open a stored token. When an install has no deployment key and keeps its root key in the data
/// folder, the copy CAN open the tokens, so the instance owner is warned in the action inbox.
/// </summary>
public sealed class KeyCustodyTests : IDisposable
{
    private const string DeploymentKey = "Zm9yLXRlc3Qtb25seS1rZWstMzItYnl0ZXMtbG9uZyEh";
    private const string AccessToken = "oauth-access-token-for-the-streamer";

    private static readonly TokenProtectionContext Context = new(
        "streamer-1",
        "twitch",
        "access"
    );

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "nnz-key-custody-" + Guid.NewGuid().ToString("N")
    );

    private string Volume => Path.Combine(_root, "volume", "keys");
    private string StolenVolume => Path.Combine(_root, "stolen", "keys");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task A_copy_of_the_database_and_volume_without_the_deployment_key_cannot_open_a_token()
    {
        string database = Guid.NewGuid().ToString();
        ITokenProtector install = Protector(database, DeploymentKey, Volume);
        string stored = await install.ProtectAsync(AccessToken, Context);

        CopyVolume(Volume, StolenVolume);
        ITokenProtector thief = Protector(database, deploymentKey: null, StolenVolume);
        string? opened = await thief.TryUnprotectAsync(stored, Context);

        stored.Should().NotContain(AccessToken);
        File.Exists(Path.Combine(Volume, DataFolderKekStore.FileName))
            .Should()
            .BeFalse("the deployment key lives in the host environment, never on the volume");
        opened.Should().BeNull();
        (await Protector(database, DeploymentKey, Volume).TryUnprotectAsync(stored, Context))
            .Should()
            .Be(AccessToken, "the install itself, holding the key, still opens its own token");
    }

    [Fact]
    public async Task A_copy_of_the_database_alone_cannot_open_a_token_kept_under_the_data_folder_key()
    {
        string database = Guid.NewGuid().ToString();
        string stored = await Protector(database, deploymentKey: null, Volume)
            .ProtectAsync(AccessToken, Context);

        string? opened = await Protector(database, deploymentKey: null, StolenVolume)
            .TryUnprotectAsync(stored, Context);

        opened.Should().BeNull();
    }

    [Fact]
    public async Task The_owner_is_warned_when_the_root_key_sits_on_the_data_volume()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        Guid ownerChannel = SeedChannel(db, "stoney_eagle", isPlatformOwner: true);
        Guid friendChannel = SeedChannel(db, "a_friend", isPlatformOwner: false);
        await db.SaveChangesAsync();
        await Protector(Guid.NewGuid().ToString(), deploymentKey: null, Volume)
            .ProtectAsync(AccessToken, Context);

        KeyCustodyWarningSource source = new(new EncryptionOptions(), db, () => Volume);
        List<ActionRequiredItemDto> owner = await ItemsAsync(source, ownerChannel, []);
        List<ActionRequiredItemDto> friend = await ItemsAsync(source, friendChannel, []);

        ActionRequiredItemDto warning = owner.Should().ContainSingle().Subject;
        warning.Kind.Should().Be("root_key_on_data_volume");
        warning.Severity.Should().Be("warning");
        warning.TitleKey.Should().Be("attention_root_key_on_data_volume_title");
        warning.MessageKey.Should().Be("attention_root_key_on_data_volume_message");
        warning.DetectedAt.Should().Be(
            File.GetLastWriteTimeUtc(Path.Combine(Volume, DataFolderKekStore.FileName))
        );
        friend.Should().BeEmpty("only the instance owner can set the deployment key");
        source.KeyPrefixes.Should().Contain(prefix => warning.Id.StartsWith(prefix));
        (await ItemsAsync(source, ownerChannel, [warning.Id])).Should().BeEmpty();
    }

    [Fact]
    public async Task No_warning_when_the_deployment_key_keeps_the_root_key_off_the_volume()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        Guid ownerChannel = SeedChannel(db, "stoney_eagle", isPlatformOwner: true);
        await db.SaveChangesAsync();
        await Protector(Guid.NewGuid().ToString(), DeploymentKey, Volume)
            .ProtectAsync(AccessToken, Context);

        List<ActionRequiredItemDto> configured = await ItemsAsync(
            new KeyCustodyWarningSource(
                new EncryptionOptions { Key = DeploymentKey },
                db,
                () => Volume
            ),
            ownerChannel,
            []
        );
        List<ActionRequiredItemDto> freshInstall = await ItemsAsync(
            new KeyCustodyWarningSource(new EncryptionOptions(), db, () => StolenVolume),
            ownerChannel,
            []
        );

        configured.Should().BeEmpty();
        freshInstall.Should().BeEmpty("no root key file exists on the volume yet");
    }

    private static async Task<List<ActionRequiredItemDto>> ItemsAsync(
        KeyCustodyWarningSource source,
        Guid channelId,
        HashSet<string> dismissed
    )
    {
        Result<List<ActionRequiredItemDto>> items = await source.GetItemsAsync(
            channelId,
            dismissed
        );
        items.IsSuccess.Should().BeTrue(items.ErrorMessage);
        return items.Value;
    }

    // An install on a host with no OS secure store (Docker / Linux): with no deployment key the root key is a
    // file in the volume's keys folder.
    private static ITokenProtector Protector(
        string databaseName,
        string? deploymentKey,
        string keysDirectory
    )
    {
        OsSecureStoreKeyVault vault = new(
            new EncryptionOptions { Key = deploymentKey ?? string.Empty },
            () => OsSecureStoreKeyVault.LoadLocalKek(keysDirectory, false, NullLogger.Instance),
            NullLogger.Instance
        );
        SubjectKeyService keys = new(
            vault,
            new AesGcmFieldCipher(),
            new CryptoKeySubjectKeyStore(AuthTestBuilder.NewContext(databaseName)),
            TimeProvider.System,
            NullLogger<SubjectKeyService>.Instance
        );
        return new TokenProtector(keys, NullLogger<TokenProtector>.Instance);
    }

    private static void CopyVolume(string from, string to)
    {
        Directory.CreateDirectory(to);
        if (!Directory.Exists(from))
            return;
        foreach (string file in Directory.GetFiles(from))
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
    }

    private static Guid SeedChannel(AuthDbContext db, string login, bool isPlatformOwner)
    {
        DateTime now = DateTime.UtcNow;
        Guid ownerId = Guid.NewGuid();
        db.Users.Add(
            new User
            {
                Id = ownerId,
                Username = login,
                UsernameNormalized = login,
                DisplayName = login,
                IsPlatformPrincipal = isPlatformOwner,
                CreatedAt = now,
                UpdatedAt = now,
            }
        );
        Channel channel = new()
        {
            Id = Guid.NewGuid(),
            OwnerUserId = ownerId,
            Name = login,
            NameNormalized = login,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Channels.Add(channel);
        return channel.Id;
    }
}
