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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Games;
using NomNomzBot.Application.Games.Services;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Games.EventHandlers;

/// <summary>
/// The engine's SINGLE chat subscription (live-games.md D6) — one dispatcher over the canonical chat fact,
/// never a listener per game. The hot path is a first-token keyword match; only a line that opens with the
/// word of a game looks up the round, which is the one of the streamer's main channel for every linked chat,
/// and only a matching line resolves the viewer and enters the engine.
/// </summary>
public sealed class LiveGameInputListener(
    LiveGameSessionRegistry registry,
    ILiveGameCatalog catalog,
    IServiceScopeFactory scopeFactory,
    IUserService userService,
    IChannelRegistry? channels = null
) : IEventHandler<ChatMessageReceivedEvent>
{
    public async Task HandleAsync(
        ChatMessageReceivedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        if (@event.BroadcasterId == Guid.Empty || string.IsNullOrWhiteSpace(@event.Message))
            return;

        string first = @event.Message.TrimStart().Split(' ', 2)[0];
        if (!catalog.All.Values.Any(manifest => IsKeyword(manifest, first)))
            return;

        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        Guid mainChannelId = await ConfigOwner.ResolveAsync(
            channels,
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            @event.BroadcasterId,
            cancellationToken
        );
        ILiveGame? autoStart = null;
        if (registry.TryGet(mainChannelId, out LiveGameSessionRuntime? runtime))
        {
            if (
                runtime.Terminal
                || runtime.Phase is not (LiveGamePhase.Lobby or LiveGamePhase.Running)
                || !IsKeyword(runtime.Game.Manifest, first)
            )
                return;
        }
        else
        {
            autoStart = AutoStartGameFor(first);
            if (autoStart is null)
                return;
        }

        Result<UserDto> user = await userService.GetOrCreateAsync(
            @event.UserId,
            @event.UserLogin,
            @event.UserDisplayName,
            @event.Provider,
            cancellationToken
        );
        if (user.IsFailure || !Guid.TryParse(user.Value.Id, out Guid viewerUserId))
            return;

        LiveGameEngine engine = scope.ServiceProvider.GetRequiredService<LiveGameEngine>();
        int roleLevel = await RoleLevelAsync(
            scope.ServiceProvider.GetRequiredService<IRoleResolver>(),
            viewerUserId,
            @event,
            cancellationToken
        );
        string chatName = ChatMentionName.For(@event.UserDisplayName, @event.UserLogin);
        if (
            autoStart is not null
            && !await engine.TryAutoStartAsync(
                mainChannelId,
                autoStart,
                new(viewerUserId, roleLevel, chatName, @event.BroadcasterId),
                cancellationToken
            )
        )
            return;
        await engine.HandleChatInputAsync(
            mainChannelId,
            viewerUserId,
            @event.UserDisplayName,
            @event.Message,
            cancellationToken,
            chatName,
            new(user.Value.ProfileImageUrl, [.. Emotes(@event)]),
            roleLevel,
            @event.BroadcasterId
        );
    }

    // The same rule the chat command gate uses: the higher of what the badges prove and what the channel's
    // own role records give.
    private static async Task<int> RoleLevelAsync(
        IRoleResolver resolver,
        Guid viewerUserId,
        ChatMessageReceivedEvent @event,
        CancellationToken ct
    )
    {
        int badgeLevel = ChatRole
            .Resolve(
                @event.IsBroadcaster,
                @event.IsModerator,
                @event.IsVip,
                @event.IsSubscriber,
                @event.Badges
            )
            .ToLevelValue();
        Result<int> resolved = await resolver.ResolveEffectiveLevelAsync(
            viewerUserId,
            @event.BroadcasterId,
            ct
        );
        return resolved.IsSuccess ? Math.Max(badgeLevel, resolved.Value) : badgeLevel;
    }

    private static bool IsKeyword(LiveGameManifest manifest, string word) =>
        manifest.InputKeywords.Any(k => string.Equals(k, word, StringComparison.OrdinalIgnoreCase));

    /// <summary>The self-starting game whose join keyword the message opens with, if any.</summary>
    private ILiveGame? AutoStartGameFor(string word)
    {
        foreach (KeyValuePair<string, LiveGameManifest> entry in catalog.All)
            if (
                entry.Value.AutoStartOnInput
                && IsKeyword(entry.Value, word)
                && catalog.TryGet(entry.Key, out ILiveGame? game)
            )
                return game;
        return null;
    }

    /// <summary>
    /// Each emote of the message with its image link: the decorated emote's largest image when the decoration
    /// step resolved it, otherwise the Twitch CDN link built from the emote id EventSub gave. An emote id of
    /// another platform names a different picture there, so it gets no link.
    /// </summary>
    private static IEnumerable<LiveGameInputEmote> Emotes(ChatMessageReceivedEvent @event)
    {
        bool fromTwitch = @event.Provider == AuthEnums.Platform.Twitch;
        foreach (ChatMessageFragment fragment in @event.Fragments)
        {
            if (fragment.Type != "emote" || string.IsNullOrEmpty(fragment.Text))
                continue;
            string? url = LargestUrl(fragment.Emote?.Urls);
            if (url is null && fromTwitch && fragment.EmoteId is not null)
                url = LargestUrl(
                    TwitchEmoteMapper.BuildUrls(
                        fragment.EmoteId,
                        fragment.EmoteFormats.Contains("animated")
                    )
                );
            if (url is not null)
                yield return new(fragment.Text, url);
        }
    }

    private static string? LargestUrl(IReadOnlyDictionary<string, string>? urls) =>
        (urls is null || urls.Count == 0) switch
        {
            true => null,
            false => urls.MaxBy(u => u.Key, StringComparer.Ordinal).Value,
        };
}
