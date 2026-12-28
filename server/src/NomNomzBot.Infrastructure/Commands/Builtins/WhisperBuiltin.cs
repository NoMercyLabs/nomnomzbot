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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Platform;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat.PipelineActions;
using NomNomzBot.Infrastructure.Chat.Whispers;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// <c>!whisper &lt;user&gt; &lt;message&gt;</c> (legacy parity, S068c) — mod/broadcaster-only. Resolves the
/// target login via <see cref="ITwitchUsersApi.GetUsersByLoginsAsync"/> (the same lookup
/// <see cref="AccountAgeBuiltin"/> and <see cref="UpdateUserInfoBuiltin"/> already use), then sends the
/// message through <see cref="IPlatformDirectMessageSender"/> (S065's multi-bind DM abstraction — the same
/// one <c>GiveawayFulfillment</c> uses for code-pool delivery), always over Twitch. A name typed in Kick or
/// YouTube chat means the person known there, and only their linked Twitch account gets the whisper.
/// </summary>
public sealed class WhisperBuiltin : IBuiltinCommand
{
    private readonly ITwitchUsersApi _twitchUsers;
    private readonly IReadOnlyDictionary<string, IPlatformDirectMessageSender> _dmSendersByProvider;
    private readonly IBuiltinResponseComposer _composer;
    private readonly IMentionTargetResolver _mentionTargets;
    private readonly WhisperRecipientCap _cap;
    private readonly IApplicationDbContext _db;

    public WhisperBuiltin(
        ITwitchUsersApi twitchUsers,
        IEnumerable<IPlatformDirectMessageSender> dmSenders,
        IBuiltinResponseComposer composer,
        IMentionTargetResolver mentionTargets,
        WhisperRecipientCap cap,
        IApplicationDbContext db
    )
    {
        _db = db;
        _twitchUsers = twitchUsers;
        _dmSendersByProvider = dmSenders.ToDictionary(s => s.Provider);
        _composer = composer;
        _mentionTargets = mentionTargets;
        _cap = cap;
    }

    public string BuiltinKey => "whisper";
    public int DefaultCooldownSeconds => 0;
    public int DefaultUserCooldownSeconds => 12;

    // Moderator on the unified ladder (0/2/4/6/10/…) — a viewer must not be able to make the bot DM
    // an arbitrary third party.
    public int DefaultMinPermissionLevel => 10; // mod+
    public IReadOnlyList<CommandArgument> Arguments =>
        [CommandArgument.User(required: true), CommandArgument.Text("message", required: true)];

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        string[] parts = context.Args.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            string usage = await _composer.ComposeAsync(
                new()
                {
                    BroadcasterId = context.BroadcasterId,
                    Personality = context.Personality,
                    BuiltinKey = BuiltinResponseSlots.Whisper.Key,
                    Slot = BuiltinResponseSlots.Whisper.Usage,
                    NeutralFallback = "Usage: !whisper <user> <message>",
                },
                ct
            );
            return Result.Success(usage);
        }

        string message = parts[1];
        string platform = context.TriggeringPlatform ?? AuthEnums.Platform.Twitch;
        string targetLogin;
        Result<IReadOnlyList<TwitchUser>> lookup;
        if (platform == AuthEnums.Platform.Twitch)
        {
            targetLogin = (
                await _mentionTargets.ResolveLoginAsync(parts[0], ct)
            ).ToLowerInvariant();
            lookup = await _twitchUsers.GetUsersByLoginsAsync([targetLogin], ct);
        }
        else
        {
            // The text may be private, so a name from another platform is never looked up on Twitch.
            targetLogin = MentionParser.ParseUserMention(parts[0]);
            string? linkedTwitchId = await _db.LinkedTwitchIdOfNameAsync(platform, targetLogin, ct);
            if (linkedTwitchId is null)
                return Result.Success(SendWhisperAction.NoTwitchAccountText);

            lookup = await _twitchUsers.GetUsersByIdsAsync([linkedTwitchId], ct);
        }

        if (lookup.IsFailure)
        {
            string twitchUnavailable = await _composer.ComposeAsync(
                new()
                {
                    BroadcasterId = context.BroadcasterId,
                    Personality = context.Personality,
                    BuiltinKey = BuiltinResponseSlots.Whisper.Key,
                    Slot = BuiltinResponseSlots.Whisper.TwitchUnavailable,
                    NeutralFallback = "Twitch did not answer just now — try again in a moment.",
                },
                ct
            );
            return Result.Success(twitchUnavailable);
        }

        TwitchUser? target = lookup.Value.FirstOrDefault();
        if (target is null)
        {
            string notFound = await _composer.ComposeAsync(
                new()
                {
                    BroadcasterId = context.BroadcasterId,
                    Personality = context.Personality,
                    BuiltinKey = BuiltinResponseSlots.Whisper.Key,
                    Slot = BuiltinResponseSlots.Whisper.NotFound,
                    NeutralFallback = $"Could not find a Twitch user named \"{targetLogin}\".",
                    Variables = new Dictionary<string, string> { ["user"] = targetLogin },
                },
                ct
            );
            return Result.Success(notFound);
        }

        if (
            !_dmSendersByProvider.TryGetValue(
                AuthEnums.Platform.Twitch,
                out IPlatformDirectMessageSender? sender
            )
        )
        {
            string notAvailable = await _composer.ComposeAsync(
                new()
                {
                    BroadcasterId = context.BroadcasterId,
                    Personality = context.Personality,
                    BuiltinKey = BuiltinResponseSlots.Whisper.Key,
                    Slot = BuiltinResponseSlots.Whisper.NotAvailable,
                    NeutralFallback = "Whispering isn't available right now.",
                },
                ct
            );
            return Result.Success(notAvailable);
        }

        if (!_cap.TryAdmit(target.Id))
        {
            string capReached = await _composer.ComposeAsync(
                new()
                {
                    BroadcasterId = context.BroadcasterId,
                    Personality = context.Personality,
                    BuiltinKey = BuiltinResponseSlots.Whisper.Key,
                    Slot = BuiltinResponseSlots.Whisper.CapReached,
                    NeutralFallback =
                        "The bot reached Twitch's daily limit of 40 new whisper recipients. Try again tomorrow.",
                },
                ct
            );
            return Result.Success(capReached);
        }

        Result sent = await sender.SendAsync(context.BroadcasterId, target.Id, message, ct);
        string outcome = await _composer.ComposeAsync(
            new()
            {
                BroadcasterId = context.BroadcasterId,
                Personality = context.Personality,
                BuiltinKey = BuiltinResponseSlots.Whisper.Key,
                Slot = sent.IsSuccess switch
                {
                    true => BuiltinResponseSlots.Whisper.Sent,
                    false => BuiltinResponseSlots.Whisper.SendFailed,
                },
                NeutralFallback = sent.IsSuccess switch
                {
                    true => $"Whispered {target.DisplayName}.",
                    false => $"Could not whisper {target.DisplayName}.",
                },
                Variables = new Dictionary<string, string> { ["user"] = target.DisplayName },
            },
            ct
        );
        return Result.Success(outcome);
    }
}
