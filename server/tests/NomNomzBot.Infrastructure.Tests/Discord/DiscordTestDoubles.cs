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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Services;

namespace NomNomzBot.Infrastructure.Tests.Discord;

/// <summary>
/// A recording <see cref="IIntegrationTokenVault"/>: it captures every connection upsert, token store, and
/// revoke so a test can assert the bot token went to the vault (never a plaintext column). It returns a fresh
/// connection id from <see cref="UpsertConnectionAsync"/> so the caller's StoreTokens lands against it.
/// </summary>
internal sealed class RecordingVault : IIntegrationTokenVault
{
    public List<string> UpsertedProviders { get; } = [];
    public List<StoreTokensDto> StoredTokens { get; } = [];
    public List<string> RevokedReasons { get; } = [];
    public Guid LastUpsertedConnectionId { get; private set; }

    /// <summary>When set, StoreTokens refuses with this code — the vault half of a guild link failing
    /// AFTER the connection row was already written inside the same transaction.</summary>
    public string? StoreTokensFailureCode { get; set; }

    public Task<Result<IntegrationConnectionDto>> UpsertConnectionAsync(
        UpsertConnectionDto request,
        CancellationToken cancellationToken = default
    )
    {
        UpsertedProviders.Add(request.Provider);
        LastUpsertedConnectionId = Guid.CreateVersion7();
        return Task.FromResult(
            Result.Success(
                new IntegrationConnectionDto(
                    LastUpsertedConnectionId,
                    request.BroadcasterId,
                    request.Provider,
                    request.ProviderAccountId,
                    request.ProviderAccountName,
                    "connected",
                    request.Scopes,
                    request.IsByok,
                    null,
                    null,
                    0
                )
            )
        );
    }

    public Task<Result> StoreTokensAsync(
        Guid connectionId,
        StoreTokensDto tokens,
        IReadOnlyList<string>? grantedScopes = null,
        CancellationToken cancellationToken = default
    )
    {
        StoredTokens.Add(tokens);
        return Task.FromResult(
            (StoreTokensFailureCode is null) switch
            {
                true => Result.Success(),
                false => Result.Failure("The vault refused the tokens.", StoreTokensFailureCode),
            }
        );
    }

    public Task<Result> RevokeConnectionAsync(
        Guid connectionId,
        string reason,
        CancellationToken cancellationToken = default
    )
    {
        RevokedReasons.Add(reason);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<DecryptedTokenDto>> GetAccessTokenAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success(new DecryptedTokenDto("token", "access", null, false)));

    public Task<Result<DecryptedTokenDto>> GetRefreshTokenAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success(new DecryptedTokenDto("token", "refresh", null, false)));

    public Task<Result> MarkRefreshFailureAsync(
        Guid connectionId,
        string error,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success());

    public Task<Result> MarkRefreshRefusedAsync(
        Guid connectionId,
        string error,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success());

    public Task<Result> MarkTransientRefreshFailureAsync(
        Guid connectionId,
        string error,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success());

    public Task<Result<IReadOnlyList<IntegrationConnectionDto>>> ListConnectionsAsync(
        Guid? broadcasterId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<IReadOnlyList<IntegrationConnectionDto>>([]));
}

/// <summary>
/// A recording <see cref="IProviderTokenRevocationService"/>: remembers who was asked to revoke which
/// connection, and how many vault revokes had already happened at that moment, so a test can prove the
/// provider is told BEFORE the local revoke.
/// </summary>
internal sealed class RecordingProviderRevocation(RecordingVault? vault = null)
    : IProviderTokenRevocationService
{
    public List<(
        Guid BroadcasterId,
        Guid ConnectionId,
        string Provider,
        int VaultRevokesBefore
    )> Calls { get; } = [];

    public bool CanRevokeAtProvider(string provider) => true;

    public Task<Result> RevokeAtProviderAsync(
        Guid broadcasterId,
        Guid connectionId,
        string provider,
        CancellationToken cancellationToken = default
    )
    {
        Calls.Add((broadcasterId, connectionId, provider, vault?.RevokedReasons.Count ?? 0));
        return Task.FromResult(Result.Success());
    }
}

/// <summary>An interaction verifier that only says whether the public key is set.</summary>
internal sealed class StubInteractionVerifier(bool isConfigured = true)
    : IDiscordInteractionVerifier
{
    public bool IsConfigured => isConfigured;

    public bool Verify(string? signatureHex, string? timestamp, ReadOnlySpan<byte> body) =>
        isConfigured;
}

/// <summary>
/// A recording <see cref="IDiscordBotGateway"/>: records every post / role change and replays a scripted
/// outcome, so dispatcher/role tests can assert WHAT was posted and to WHICH channel without a live Discord.
/// </summary>
internal sealed class RecordingGateway : IDiscordBotGateway
{
    public List<(string ChannelId, DiscordOutboundMessage Message)> Posts { get; } = [];
    public List<(string GuildId, string MemberId, string RoleId)> RoleAdds { get; } = [];
    public List<(string GuildId, string MemberId, string RoleId)> RoleRemoves { get; } = [];
    public List<(string ChannelId, DiscordOptInButton Button)> Buttons { get; } = [];

    public Result<string> NextPostResult { get; set; } = Result.Success("posted-msg-id");

    /// <summary>Per-channel post overrides (e.g. one closed DM channel failing while others succeed).</summary>
    public Dictionary<string, Result<string>> PostResultsByChannel { get; } = [];

    public Task<Result<string>> PostMessageAsync(
        Guid broadcasterId,
        string targetChannelId,
        DiscordOutboundMessage message,
        CancellationToken ct = default
    )
    {
        Posts.Add((targetChannelId, message));
        return Task.FromResult(
            PostResultsByChannel.TryGetValue(targetChannelId, out Result<string>? scripted) switch
            {
                true => scripted,
                false => NextPostResult,
            }
        );
    }

    public List<(string ChannelId, string MessageId, string Content)> Edits { get; } = [];

    public Task<Result> EditMessageAsync(
        Guid broadcasterId,
        string channelId,
        string messageId,
        string content,
        string? pingRoleId,
        CancellationToken ct = default
    )
    {
        Edits.Add((channelId, messageId, content));
        return Task.FromResult(Result.Success());
    }

    public List<string> DmOpens { get; } = [];

    /// <summary>When set, every DM-channel open replays this instead of the default <c>dm-{memberId}</c>.</summary>
    public Result<string>? NextDmOpenResult { get; set; }

    public Task<Result<string>> OpenDmChannelAsync(
        Guid broadcasterId,
        string discordMemberId,
        CancellationToken ct = default
    )
    {
        DmOpens.Add(discordMemberId);
        return Task.FromResult(NextDmOpenResult ?? Result.Success($"dm-{discordMemberId}"));
    }

    public Task<Result<string>> PostButtonMessageAsync(
        Guid broadcasterId,
        string targetChannelId,
        DiscordOptInButton button,
        CancellationToken ct = default
    )
    {
        Buttons.Add((targetChannelId, button));
        return Task.FromResult(Result.Success("button-msg-id"));
    }

    public Task<Result> AddMemberRoleAsync(
        Guid broadcasterId,
        string guildId,
        string discordMemberId,
        string discordRoleId,
        CancellationToken ct = default
    )
    {
        RoleAdds.Add((guildId, discordMemberId, discordRoleId));
        return Task.FromResult(Result.Success());
    }

    public Task<Result> RemoveMemberRoleAsync(
        Guid broadcasterId,
        string guildId,
        string discordMemberId,
        string discordRoleId,
        CancellationToken ct = default
    )
    {
        RoleRemoves.Add((guildId, discordMemberId, discordRoleId));
        return Task.FromResult(Result.Success());
    }

    // ── Guild directory reads (scripted replay + recorded guild ids) ────────

    public List<string> GuildReads { get; } = [];
    public Result<DiscordGuildInfoDto> NextGuildResult { get; set; } =
        Result.Success(new DiscordGuildInfoDto("guild1", "Guild One", null, null));
    public Result<IReadOnlyList<DiscordGuildRoleDto>> NextGuildRolesResult { get; set; } =
        Result.Success<IReadOnlyList<DiscordGuildRoleDto>>([]);

    /// <summary>The channels of the connected server. Any other channel id is on someone else's server.</summary>
    private static readonly IReadOnlyList<string> OwnServerChannels =
    [
        "1",
        "111",
        "222",
        "1234",
        "chan-1",
        "chan-2",
        "chan-123",
        "discord-chan-1",
        "live-channel-1",
    ];

    public Result<IReadOnlyList<DiscordGuildChannelDto>> NextGuildChannelsResult { get; set; } =
        Result.Success<IReadOnlyList<DiscordGuildChannelDto>>([
            .. OwnServerChannels.Select(channelId => new DiscordGuildChannelDto(
                channelId,
                "general",
                0,
                null,
                0
            )),
        ]);

    /// <summary>The people who are not in the connected server; Discord answers "unknown member" for them.</summary>
    public HashSet<string> Strangers { get; } = [];

    public Task<Result<DiscordGuildInfoDto>> GetGuildAsync(
        Guid broadcasterId,
        string guildId,
        CancellationToken ct = default
    )
    {
        GuildReads.Add($"guild:{guildId}");
        return Task.FromResult(NextGuildResult);
    }

    public Task<Result<IReadOnlyList<DiscordGuildRoleDto>>> GetGuildRolesAsync(
        Guid broadcasterId,
        string guildId,
        CancellationToken ct = default
    )
    {
        GuildReads.Add($"roles:{guildId}");
        return Task.FromResult(NextGuildRolesResult);
    }

    public Task<Result<IReadOnlyList<DiscordGuildChannelDto>>> GetGuildChannelsAsync(
        Guid broadcasterId,
        string guildId,
        CancellationToken ct = default
    )
    {
        GuildReads.Add($"channels:{guildId}");
        return Task.FromResult(NextGuildChannelsResult);
    }

    public List<(string GuildId, string RoleId)> ValidationChecks { get; } = [];

    /// <summary>Scripted per-role validation outcome; defaults to success when a role has no entry.</summary>
    public Dictionary<string, Result> ValidationResultsByRole { get; } = [];

    public Task<Result> ValidateRoleAssignableAsync(
        Guid broadcasterId,
        string guildId,
        string roleId,
        CancellationToken ct = default
    )
    {
        ValidationChecks.Add((guildId, roleId));
        return Task.FromResult(
            ValidationResultsByRole.TryGetValue(roleId, out Result? scripted) switch
            {
                true => scripted,
                false => Result.Success(),
            }
        );
    }

    public Result<IReadOnlyList<DiscordAssignableRoleDto>> NextAssignableRolesResult { get; set; } =
        Result.Success<IReadOnlyList<DiscordAssignableRoleDto>>([]);

    public Task<Result<IReadOnlyList<DiscordAssignableRoleDto>>> GetAssignableGuildRolesAsync(
        Guid broadcasterId,
        string guildId,
        CancellationToken ct = default
    )
    {
        GuildReads.Add($"assignable-roles:{guildId}");
        return Task.FromResult(NextAssignableRolesResult);
    }

    public Result<
        IReadOnlyList<DiscordPostableChannelDto>
    > NextPostableChannelsResult { get; set; } =
        Result.Success<IReadOnlyList<DiscordPostableChannelDto>>([]);

    public Task<Result<IReadOnlyList<DiscordPostableChannelDto>>> GetPostableGuildChannelsAsync(
        Guid broadcasterId,
        string guildId,
        CancellationToken ct = default
    )
    {
        GuildReads.Add($"postable-channels:{guildId}");
        return Task.FromResult(NextPostableChannelsResult);
    }

    public Result<string> NextInviteResult { get; set; } = Result.Success("abc123");

    public Task<Result<string>> CreateChannelInviteAsync(
        Guid broadcasterId,
        string channelId,
        CancellationToken ct = default
    )
    {
        GuildReads.Add($"invite:{channelId}");
        return Task.FromResult(NextInviteResult);
    }

    public Result<IReadOnlyList<DiscordGuildMemberDto>> NextMembersResult { get; set; } =
        Result.Success<IReadOnlyList<DiscordGuildMemberDto>>([]);

    public Task<Result<IReadOnlyList<DiscordGuildMemberDto>>> SearchGuildMembersAsync(
        Guid broadcasterId,
        string guildId,
        string? query,
        int limit,
        CancellationToken ct = default
    )
    {
        GuildReads.Add($"members:{guildId}:{query}");
        return Task.FromResult(NextMembersResult);
    }

    public Task<Result<DiscordGuildMemberDto>> GetGuildMemberAsync(
        Guid broadcasterId,
        string guildId,
        string memberId,
        CancellationToken ct = default
    )
    {
        GuildReads.Add($"member:{guildId}:{memberId}");
        return Task.FromResult(
            Strangers.Contains(memberId) switch
            {
                true => Result.Failure<DiscordGuildMemberDto>(
                    "Unknown member",
                    "DISCORD_NOT_FOUND"
                ),
                false => Result.Success(
                    new DiscordGuildMemberDto(memberId, memberId, memberId, null)
                ),
            }
        );
    }
}
