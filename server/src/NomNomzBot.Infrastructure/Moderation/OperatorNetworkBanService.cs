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

using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// Fans a ban out across every channel Twitch says the operator moderates (chat-client.md §3.5). The channel set
/// comes from Twitch's Get Moderated Channels for the operator — not the local DB — and each ban rides the operator's
/// OWN token via <see cref="ITwitchModerationApi.BanAsOperatorAsync"/>. Best-effort and per-channel: a channel that
/// fails is recorded and the sweep continues, so one rate-limited or no-longer-moderated channel never aborts the rest.
/// </summary>
public sealed class OperatorNetworkBanService : IOperatorNetworkBanService
{
    private readonly IOperatorModeratedChannelResolver _channels;
    private readonly ITwitchModerationApi _moderation;
    private readonly ILogger<OperatorNetworkBanService> _logger;

    // Twitch's own bounds for a blocked term (Add Blocked Term: "a minimum of 2 characters … a maximum of 500").
    private const int MinTermLength = 2;
    private const int MaxTermLength = 500;

    public OperatorNetworkBanService(
        IOperatorModeratedChannelResolver channels,
        ITwitchModerationApi moderation,
        ILogger<OperatorNetworkBanService> logger
    )
    {
        _channels = channels;
        _moderation = moderation;
        _logger = logger;
    }

    public Task<Result<NetworkBanResult>> BanAcrossModeratedAsync(
        Guid operatorUserId,
        string targetTwitchUserId,
        string? reason,
        CancellationToken ct = default
    ) =>
        FanOutAsync(
            operatorUserId,
            "ban",
            async channel =>
            {
                Result<TwitchBanResult> ban = await _moderation.BanAsOperatorAsync(
                    operatorUserId,
                    channel.BroadcasterId,
                    targetTwitchUserId,
                    reason,
                    ct
                );
                return ban.IsSuccess switch
                {
                    true => Result.Success(),
                    false => Result.Failure(
                        ban.ErrorMessage ?? "Twitch rejected the ban.",
                        ban.ErrorCode ?? "TWITCH_ERROR"
                    ),
                };
            },
            ct
        );

    public Task<Result<NetworkBanResult>> UnbanAcrossModeratedAsync(
        Guid operatorUserId,
        string targetTwitchUserId,
        CancellationToken ct = default
    ) =>
        FanOutAsync(
            operatorUserId,
            "unban",
            channel =>
                _moderation.UnbanAsOperatorAsync(
                    operatorUserId,
                    channel.BroadcasterId,
                    targetTwitchUserId,
                    ct
                ),
            ct
        );

    public Task<Result<NetworkBanResult>> BlockTermAcrossModeratedAsync(
        Guid operatorUserId,
        string text,
        CancellationToken ct = default
    )
    {
        string term = text.Trim();
        if (term.Length is < MinTermLength or > MaxTermLength)
            return Task.FromResult(InvalidTerm());

        return FanOutAsync(
            operatorUserId,
            "block-term",
            async channel =>
            {
                Result<TwitchBlockedTerm> added = await _moderation.AddBlockedTermAsOperatorAsync(
                    operatorUserId,
                    channel.BroadcasterId,
                    term,
                    ct
                );
                return added.IsSuccess switch
                {
                    true => Result.Success(),
                    false => Result.Failure(
                        added.ErrorMessage ?? "Twitch rejected the blocked term.",
                        added.ErrorCode ?? "TWITCH_ERROR"
                    ),
                };
            },
            ct
        );
    }

    public Task<Result<NetworkBanResult>> UnblockTermAcrossModeratedAsync(
        Guid operatorUserId,
        string text,
        CancellationToken ct = default
    )
    {
        string term = text.Trim();
        if (term.Length is < MinTermLength or > MaxTermLength)
            return Task.FromResult(InvalidTerm());

        return FanOutAsync(
            operatorUserId,
            "unblock-term",
            async channel =>
            {
                Result<string?> termId = await FindBlockedTermIdAsync(
                    operatorUserId,
                    channel.BroadcasterId,
                    term,
                    ct
                );
                if (termId.IsFailure)
                    return termId;
                return (termId.Value is null) switch
                {
                    true => Result.Success(),
                    false => await _moderation.RemoveBlockedTermAsOperatorAsync(
                        operatorUserId,
                        channel.BroadcasterId,
                        termId.Value,
                        ct
                    ),
                };
            },
            ct
        );
    }

    private static Result<NetworkBanResult> InvalidTerm() =>
        Result.Failure<NetworkBanResult>(
            $"A blocked term must be {MinTermLength} to {MaxTermLength} characters.",
            "VALIDATION_FAILED"
        );

    // Remove Blocked Term takes the term's id, not its text, so each channel's list is paged until the text matches.
    private async Task<Result<string?>> FindBlockedTermIdAsync(
        Guid operatorUserId,
        string broadcasterTwitchId,
        string term,
        CancellationToken ct
    )
    {
        string? cursor = null;
        do
        {
            Result<TwitchPage<TwitchBlockedTerm>> page =
                await _moderation.GetBlockedTermsAsOperatorAsync(
                    operatorUserId,
                    broadcasterTwitchId,
                    new(After: cursor),
                    ct
                );
            if (page.IsFailure)
                return page.WithValue<string?>(null);

            TwitchBlockedTerm? match = page.Value.Items.FirstOrDefault(blocked =>
                string.Equals(blocked.Text, term, StringComparison.OrdinalIgnoreCase)
            );
            if (match is not null)
                return Result.Success<string?>(match.Id);

            cursor = page.Value.NextCursor;
        } while (!string.IsNullOrEmpty(cursor));

        return Result.Success<string?>(null);
    }

    // The shared fan-out both directions ride: resolve the operator's Twitch-authoritative moderated-channel set
    // (Get Moderated Channels, not the local DB), apply <paramref name="perChannel"/> to each AS THE OPERATOR, and
    // aggregate — best-effort, so a channel that fails is recorded and the sweep continues. An operator who owns no
    // channel moderates nothing; a failure to even LIST the channels surfaces (never a silent empty success).
    private async Task<Result<NetworkBanResult>> FanOutAsync(
        Guid operatorUserId,
        string action,
        Func<TwitchModeratedChannel, Task<Result>> perChannel,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<TwitchModeratedChannel>> channels = await _channels.ResolveAsync(
            operatorUserId,
            ct
        );
        if (channels.IsFailure)
            return channels.WithValue<NetworkBanResult>(default!);

        List<ChannelBanOutcome> outcomes = new(channels.Value.Count);
        foreach (TwitchModeratedChannel channel in channels.Value)
        {
            Result outcome = await perChannel(channel);

            outcomes.Add(
                new(
                    channel.BroadcasterLogin,
                    outcome.IsSuccess,
                    outcome.IsSuccess ? null : outcome.ErrorMessage
                )
            );

            if (outcome.IsFailure)
                _logger.LogWarning(
                    "Network {Action}: operator {Operator} could not act in {Channel}: {Error}",
                    action,
                    operatorUserId,
                    channel.BroadcasterLogin,
                    outcome.ErrorMessage
                );
        }

        int succeeded = outcomes.Count(outcome => outcome.Succeeded);
        return Result.Success(new NetworkBanResult(outcomes.Count, succeeded, outcomes));
    }
}
