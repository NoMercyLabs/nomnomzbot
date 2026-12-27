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

using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Stream;

/// <summary>
/// Sends a shoutout for a YouTube channel as a YouTube chat line with the channel link. The text is the target's
/// own <c>ShoutoutTemplate</c> when it is a known streamer here, else a default line. A sent shoutout sets the
/// channel's cooldown records and writes a <c>bot.shoutout.sent</c> event, so a later auto shoutout skips it.
/// </summary>
public sealed partial class YouTubeShoutoutSender : IYouTubeShoutoutSender
{
    public const string SentEventType = "bot.shoutout.sent";
    public const string ChannelLinkPrefix = "https://www.youtube.com/channel/";
    public const string DefaultTemplate =
        "Go check out {target.displayname}! {target.link} Follow the channel to catch the next stream.";

    private readonly IApplicationDbContext _db;
    private readonly IInboundOriginChatSender _chat;
    private readonly IChannelRegistry _registry;
    private readonly TimeProvider _timeProvider;

    public YouTubeShoutoutSender(
        IApplicationDbContext db,
        IInboundOriginChatSender chat,
        IChannelRegistry registry,
        TimeProvider timeProvider
    )
    {
        _db = db;
        _chat = chat;
        _registry = registry;
        _timeProvider = timeProvider;
    }

    [GeneratedRegex("^UC[A-Za-z0-9_-]{22}$")]
    private static partial Regex ChannelIdPattern();

    public async Task<YouTubeShoutoutTarget?> ResolveAsync(
        string nameOrId,
        bool nameMeansYouTube,
        CancellationToken cancellationToken
    )
    {
        string value = nameOrId.Trim().TrimStart('@');
        if (ChannelIdPattern().IsMatch(value))
        {
            string? known = await _db
                .Channels.AsNoTracking()
                .Where(c =>
                    c.Provider == AuthEnums.Platform.YouTube && c.ExternalChannelId == value
                )
                .Select(c => c.Name)
                .FirstOrDefaultAsync(cancellationToken);
            return new(value, known ?? value);
        }

        if (!nameMeansYouTube || value.Length == 0)
            return null;

        string normalized = value.ToLowerInvariant();
        return await _db
            .Channels.AsNoTracking()
            .Where(c => c.Provider == AuthEnums.Platform.YouTube && c.NameNormalized == normalized)
            .Select(c => new YouTubeShoutoutTarget(c.ExternalChannelId, c.Name))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<Result> SendAsync(
        Guid broadcasterId,
        YouTubeShoutoutTarget target,
        CancellationToken cancellationToken
    )
    {
        string? template = await _db
            .Channels.AsNoTracking()
            .Where(c =>
                c.Provider == AuthEnums.Platform.YouTube && c.ExternalChannelId == target.ChannelId
            )
            .Select(c => c.ShoutoutTemplate)
            .FirstOrDefaultAsync(cancellationToken);

        Guid youTubeChannelId = await YouTubeChannelOfAsync(broadcasterId, cancellationToken);
        Result sent = await _chat.SendMessageAsync(
            youTubeChannelId,
            AuthEnums.Platform.YouTube,
            Compose(template, target),
            cancellationToken
        );
        if (sent.IsFailure)
            return sent;

        DateTimeOffset now = _timeProvider.GetUtcNow();
        ChannelContext? channel = _registry.Get(youTubeChannelId);
        if (channel is not null)
        {
            channel.LastGlobalShoutout = now;
            channel.LastShoutoutPerUser[target.ChannelId] = now;
        }

        _db.ChannelEvents.Add(
            new ChannelEvent
            {
                Id = Guid.NewGuid().ToString("N"),
                ChannelId = youTubeChannelId,
                Type = SentEventType,
                Data = JsonSerializer.Serialize(
                    new { toUserId = target.ChannelId, platform = AuthEnums.Platform.YouTube }
                ),
                CreatedAt = now.UtcDateTime,
            }
        );
        await _db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    // A shoutout asked for in another platform's chat goes to the same streamer's YouTube channel: the
    // channel itself when it is one, else the live one. With none, the send reports the failure.
    private async Task<Guid> YouTubeChannelOfAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        Guid ownerUserId = await _db
            .Channels.AsNoTracking()
            .Where(c => c.Id == broadcasterId)
            .Select(c => c.OwnerUserId)
            .FirstOrDefaultAsync(cancellationToken);
        Guid youTubeChannelId = await _db
            .Channels.AsNoTracking()
            .OwnedBy(ownerUserId)
            .Where(c => c.Provider == AuthEnums.Platform.YouTube)
            .OrderByDescending(c => c.Id == broadcasterId)
            .ThenByDescending(c => c.IsLive)
            .ThenBy(c => c.CreatedAt)
            .Select(c => c.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return youTubeChannelId == Guid.Empty ? broadcasterId : youTubeChannelId;
    }

    internal static string Compose(string? template, YouTubeShoutoutTarget target) =>
        (string.IsNullOrWhiteSpace(template) ? DefaultTemplate : template)
            .Replace("{target.displayname}", target.DisplayName, StringComparison.Ordinal)
            .Replace("{target.name}", target.DisplayName, StringComparison.Ordinal)
            .Replace(
                "{target.link}",
                ChannelLinkPrefix + target.ChannelId,
                StringComparison.Ordinal
            );
}
