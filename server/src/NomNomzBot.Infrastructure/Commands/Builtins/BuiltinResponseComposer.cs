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

using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// Resolves the winning response template (channel override → platform reply → personality tone → neutral
/// fallback) and renders it
/// through <see cref="ITemplateResolver"/> so every built-in response speaks in the channel's voice with the
/// full template-variable set available. The single home of the precedence rule.
/// </summary>
public sealed class BuiltinResponseComposer : IBuiltinResponseComposer
{
    private readonly ITemplateResolver _templates;
    private readonly IPlatformBuiltinReplyDefaults _platformReplies;
    private readonly IChannelBuiltinReplyOverrides _channelReplies;
    private readonly IChannelRegistry? _channels;

    public BuiltinResponseComposer(
        ITemplateResolver templates,
        IPlatformBuiltinReplyDefaults platformReplies,
        IChannelBuiltinReplyOverrides channelReplies,
        IChannelRegistry? channels = null
    )
    {
        _templates = templates;
        _platformReplies = platformReplies;
        _channelReplies = channelReplies;
        _channels = channels;
    }

    public async Task<string> ComposeAsync(
        BuiltinResponseRequest request,
        CancellationToken cancellationToken = default
    )
    {
        // Precedence: the channel's own override, then the platform admin's reply text, then a tone
        // variation, then the neutral fallback.
        string template =
            _channelReplies.Get(request.BroadcasterId, request.BuiltinKey, request.Slot) is { } over
            && !string.IsNullOrWhiteSpace(over)
                ? over
                : await _platformReplies.GetAsync(
                    request.BuiltinKey,
                    request.Slot,
                    cancellationToken
                )
                    ?? ToneTemplateCatalog.Pick(
                        request.Personality,
                        request.BuiltinKey,
                        request.Slot,
                        _channels?.Get(request.BroadcasterId)?.Language
                    )
                    ?? request.NeutralFallback;

        if (string.IsNullOrEmpty(template))
            return string.Empty;

        // ITemplateResolver takes a mutable IDictionary; copy the caller's read-only bag into one. The
        // resolver treats these as precedence seeds (never mutates them), and copies again internally.
        Dictionary<string, string> variables = (request.Variables is null) switch
        {
            true => new(),
            false => new Dictionary<string, string>(
                request.Variables,
                StringComparer.OrdinalIgnoreCase
            ),
        };

        return await _templates.ResolveAsync(
            template,
            ChatMentionName.ForChat(variables),
            request.BroadcasterId,
            cancellationToken
        );
    }
}
