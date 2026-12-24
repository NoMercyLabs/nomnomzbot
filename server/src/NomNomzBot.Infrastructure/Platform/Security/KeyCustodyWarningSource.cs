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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Infrastructure.Notifications;
using NomNomzBot.Infrastructure.Platform.Auth;

namespace NomNomzBot.Infrastructure.Platform.Security;

/// <summary>
/// Token custody threat model T1/T5: with no <c>Encryption:Key</c> on a host without an OS secure store, the root
/// key is a file on the data volume, so a copy of that volume opens every stored token. The instance owner (the
/// platform principal, the one person who can set the key) is warned; the install keeps running unchanged.
/// </summary>
public sealed class KeyCustodyWarningSource : IActionRequiredSource
{
    private const string KeyPrefix = "root-key-on-volume:";

    private readonly EncryptionOptions _options;
    private readonly IApplicationDbContext _db;
    private readonly Func<string> _keysDirectory;

    public KeyCustodyWarningSource(IOptions<EncryptionOptions> options, IApplicationDbContext db)
        : this(options.Value, db, () => SelfHostDataPaths.KeysDirectory) { }

    internal KeyCustodyWarningSource(
        EncryptionOptions options,
        IApplicationDbContext db,
        Func<string> keysDirectory
    )
    {
        _options = options;
        _db = db;
        _keysDirectory = keysDirectory;
    }

    public string SourceKey => "key_custody";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    // The condition changes only with a restart (a new Encryption:Key), never through a journaled event.
    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } = [];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        if (!string.IsNullOrWhiteSpace(_options.Key))
            return Result.Success<List<ActionRequiredItemDto>>([]);

        DateTime? keptSince = DataFolderKekStore.KeptSince(_keysDirectory());
        if (keptSince is not DateTime since)
            return Result.Success<List<ActionRequiredItemDto>>([]);

        string key = $"{KeyPrefix}{since.Ticks}";
        if (
            dismissedKeys.Contains(key) || !await IsInstanceOwnerAsync(channelId, cancellationToken)
        )
            return Result.Success<List<ActionRequiredItemDto>>([]);

        return Result.Success<List<ActionRequiredItemDto>>([Warning(key, since)]);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    private Task<bool> IsInstanceOwnerAsync(Guid channelId, CancellationToken cancellationToken) =>
        _db
            .Channels.IgnoreQueryFilters()
            .AnyAsync(
                channel => channel.Id == channelId && channel.User.IsPlatformPrincipal,
                cancellationToken
            );

    private static ActionRequiredItemDto Warning(string key, DateTime since) =>
        new(
            Id: key,
            Kind: "root_key_on_data_volume",
            Severity: "warning",
            TitleKey: "attention_root_key_on_data_volume_title",
            MessageKey: "attention_root_key_on_data_volume_message",
            Parameters: [],
            DetectedAt: since,
            DeepLinkRoute: DeepLinkRoutes.Settings,
            SourceUserId: null,
            SourceUserName: null,
            Count: 1,
            QueueItemIds: []
        );
}
