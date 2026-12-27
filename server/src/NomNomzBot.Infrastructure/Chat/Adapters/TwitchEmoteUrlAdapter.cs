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

using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Domain.Chat.Enums;
using NomNomzBot.Domain.Chat.ValueObjects;

namespace NomNomzBot.Infrastructure.Chat.Adapters;

/// <summary>
/// Pipeline step 30 (chat-decoration spec §0/§4/§9·13): gives Twitch's own emotes the same unified
/// <see cref="ChatEmote"/> shape the third-party step produces, so the client renders every emote identically. Twitch
/// emote urls are a deterministic CDN template keyed on the EventSub-supplied id — there is no lookup and so no possible
/// miss. It only fills emote fragments the EventSub payload already flagged (<c>EmoteId</c> set) that the third-party
/// step did not already claim (<c>Emote is null</c>); animated emotes use the animated format when the payload offers it.
/// The emote's type and tier come from the cached Twitch channel and global sets, never from Helix. An emote of another
/// channel is in neither, and Twitch sends only that channel's id with it, so <see cref="ChatEmoteOwnerDirectory"/>
/// names it: one Helix call for a channel it has not seen, then from its cache.
/// </summary>
public sealed class TwitchEmoteUrlAdapter : IChatDecorationAdapter
{
    private static readonly TimeSpan LongestLookup = TimeSpan.FromSeconds(1);

    private readonly ChatSharedSetCache _sets;
    private readonly ChatEmoteOwnerDirectory _owners;

    public TwitchEmoteUrlAdapter(ChatSharedSetCache sets, ChatEmoteOwnerDirectory owners)
    {
        _sets = sets;
        _owners = owners;
    }

    public int Order => 30;

    public bool AppliesTo(ChatDecorationContext context) =>
        context.Fragments.Any(IsUnresolvedTwitchEmote);

    public async Task DecorateAsync(ChatDecorationContext context, CancellationToken ct = default)
    {
        Dictionary<string, ChatEmote> known = await KnownEmotesAsync(
            context.TwitchBroadcasterId,
            ct
        );

        List<ChatMessageFragment> emotes = [.. context.Fragments.Where(IsUnresolvedTwitchEmote)];
        IReadOnlyDictionary<string, ChatEmoteOwner> owners = await OwnersAsync(emotes, known, ct);

        foreach (ChatMessageFragment emote in emotes)
            emote.Emote = BuildTwitchEmote(emote, known, owners);
    }

    private static bool IsUnresolvedTwitchEmote(ChatMessageFragment fragment) =>
        fragment is { Type: "emote", Emote: null } && !string.IsNullOrEmpty(fragment.EmoteId);

    // The cached channel set wins over the global set for the same id.
    private async Task<Dictionary<string, ChatEmote>> KnownEmotesAsync(
        string twitchBroadcasterId,
        CancellationToken ct
    )
    {
        Dictionary<string, ChatEmote> known = new(StringComparer.Ordinal);
        IReadOnlyList<ChatEmote>? channel = string.IsNullOrEmpty(twitchBroadcasterId) switch
        {
            true => null,
            false => await _sets.GetAsync<IReadOnlyList<ChatEmote>>(
                ChatEmoteCacheKeys.Channel(EmoteProvider.Twitch, twitchBroadcasterId),
                ct
            ),
        };
        IReadOnlyList<ChatEmote>? global = await _sets.GetAsync<IReadOnlyList<ChatEmote>>(
            ChatEmoteCacheKeys.Global(EmoteProvider.Twitch),
            ct
        );

        foreach (ChatEmote emote in (channel ?? []).Concat(global ?? []))
            known.TryAdd(emote.Id, emote);

        return known;
    }

    private static ChatEmote BuildTwitchEmote(
        ChatMessageFragment fragment,
        Dictionary<string, ChatEmote> known,
        IReadOnlyDictionary<string, ChatEmoteOwner> owners
    )
    {
        bool animated = fragment.EmoteFormats.Contains("animated");
        string? ownerId = string.IsNullOrEmpty(fragment.EmoteOwnerId) switch
        {
            true => null,
            false => fragment.EmoteOwnerId,
        };
        known.TryGetValue(fragment.EmoteId!, out ChatEmote? cached);
        ChatEmoteOwner? named = ownerId is null ? null : owners.GetValueOrDefault(ownerId);

        return new(
            EmoteProvider.Twitch,
            fragment.EmoteId!,
            fragment.Text,
            TwitchEmoteMapper.BuildUrls(fragment.EmoteId!, animated),
            animated,
            ZeroWidth: false,
            SetId: fragment.EmoteSetId,
            OwnerId: ownerId,
            Formats: fragment.EmoteFormats,
            Type: cached?.Type,
            Tier: cached?.Tier,
            Owner: cached?.Owner
                ?? named
                ?? (ownerId is null ? null : new ChatEmoteOwner(ownerId, null, null)),
            StaticUrls: TwitchEmoteMapper.BuildStaticUrls(fragment.EmoteId!)
        );
    }

    // The channels that own the emotes of this line, in one lookup. A line never waits longer than LongestLookup for a
    // name: without an answer the emote keeps the bare id, and a later line asks again.
    private async Task<IReadOnlyDictionary<string, ChatEmoteOwner>> OwnersAsync(
        IEnumerable<ChatMessageFragment> emotes,
        Dictionary<string, ChatEmote> known,
        CancellationToken ct
    )
    {
        List<string> ids =
        [
            .. emotes
                .Where(e => known.GetValueOrDefault(e.EmoteId!)?.Owner is null)
                .Select(e => e.EmoteOwnerId)
                .OfType<string>(),
        ];
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(LongestLookup);
        try
        {
            return await _owners.ResolveAsync(ids, limit.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new Dictionary<string, ChatEmoteOwner>();
        }
    }
}
