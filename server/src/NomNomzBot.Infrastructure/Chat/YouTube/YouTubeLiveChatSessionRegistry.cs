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

using System.Collections.Concurrent;

namespace NomNomzBot.Infrastructure.Chat.YouTube;

/// <summary>
/// The live YouTube chat session per YouTube tenant channel — written by
/// <see cref="YouTubeLiveChatPollWorker"/> on go-live/offline transitions and read by the send path
/// (<see cref="YouTubeChatPlatform"/>). Carries the ACTIVE <c>liveChatId</c> (there is nothing to send
/// into while offline) and the PRIMARY channel id whose vaulted YouTube token authorizes the call
/// (the OAuth connection lives on the streamer's primary channel, not the provisioned YouTube tenant).
/// </summary>
public interface IYouTubeLiveChatSessionRegistry
{
    void SetLive(Guid tenantId, Guid primaryBroadcasterId, string liveChatId);
    void SetOffline(Guid tenantId);

    /// <summary>The tenant's active session, or null while the channel is not live on YouTube.</summary>
    YouTubeLiveChatSession? Get(Guid tenantId);

    /// <summary>True only for the first offline send since the tenant was last live, so the streamer is
    /// told once per offline period.</summary>
    bool TryClaimOfflineSendNotice(Guid tenantId);

    /// <summary>Ends the offline period; true when a notice was claimed in it (so it can be cleared).</summary>
    bool ReleaseOfflineSendNotice(Guid tenantId);
}

/// <summary>An active live-chat session: which token to use and which chat to write into.</summary>
public sealed record YouTubeLiveChatSession(Guid PrimaryBroadcasterId, string LiveChatId);

/// <inheritdoc cref="IYouTubeLiveChatSessionRegistry"/>
public sealed class YouTubeLiveChatSessionRegistry : IYouTubeLiveChatSessionRegistry
{
    private readonly ConcurrentDictionary<Guid, YouTubeLiveChatSession> _sessions = new();

    public void SetLive(Guid tenantId, Guid primaryBroadcasterId, string liveChatId) =>
        _sessions[tenantId] = new(primaryBroadcasterId, liveChatId);

    public void SetOffline(Guid tenantId) => _sessions.TryRemove(tenantId, out _);

    public YouTubeLiveChatSession? Get(Guid tenantId) =>
        _sessions.TryGetValue(tenantId, out YouTubeLiveChatSession? session) ? session : null;

    // Tenants whose streamer was already told that an offline send was dropped.
    private readonly ConcurrentDictionary<Guid, byte> _offlineNotices = new();

    public bool TryClaimOfflineSendNotice(Guid tenantId) =>
        !_sessions.ContainsKey(tenantId) && _offlineNotices.TryAdd(tenantId, 0);

    public bool ReleaseOfflineSendNotice(Guid tenantId) =>
        _offlineNotices.TryRemove(tenantId, out _);
}
