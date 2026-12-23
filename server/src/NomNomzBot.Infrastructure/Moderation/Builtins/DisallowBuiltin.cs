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

using System.Globalization;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Infrastructure.Moderation.Builtins;

/// <summary>
/// <c>!disallow massban</c> — the channel stops a moderator's mass ban; accounts not banned yet stay unbanned
/// (chat-client.md §3.5). Same floor as <see cref="AllowBuiltin"/>.
/// </summary>
public sealed class DisallowBuiltin : IBuiltinCommand
{
    private readonly IMassBanConsentService _consent;
    private readonly IBuiltinResponseComposer _composer;

    public DisallowBuiltin(IMassBanConsentService consent, IBuiltinResponseComposer composer)
    {
        _consent = consent;
        _composer = composer;
    }

    public string BuiltinKey => BuiltinResponseSlots.Disallow.Key;
    public int DefaultCooldownSeconds => 3;

    // LeadModerator on the unified ladder (Moderator 10, LeadModerator 20, Editor 30, Broadcaster 40).
    public int DefaultMinPermissionLevel => 20;
    public IReadOnlyList<CommandArgument> Arguments => [MassBanArgs.Argument];

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        if (!MassBanArgs.IsMassBan(context.Args))
            return Result.Success(
                await ReplyAsync(context, BuiltinResponseSlots.Disallow.Usage, 0, ct)
            );

        MassBanDecision decision = await _consent.DeclineAsync(
            context.BroadcasterId,
            context.TriggeringUserDisplayName,
            ct
        );
        string slot = (decision.Status == MassBanDecisionStatus.NothingPending) switch
        {
            true => BuiltinResponseSlots.Disallow.NothingPending,
            false => BuiltinResponseSlots.Disallow.Declined,
        };
        return Result.Success(await ReplyAsync(context, slot, decision.Accounts, ct));
    }

    private Task<string> ReplyAsync(
        BuiltinCommandContext context,
        string slot,
        int accounts,
        CancellationToken ct
    ) =>
        _composer.ComposeAsync(
            new()
            {
                BroadcasterId = context.BroadcasterId,
                Personality = context.Personality,
                BuiltinKey = BuiltinResponseSlots.Disallow.Key,
                Slot = slot,
                NeutralFallback =
                    ToneTemplateCatalog.ShippedTemplate(BuiltinResponseSlots.Disallow.Key, slot)
                    ?? string.Empty,
                Variables = new Dictionary<string, string>
                {
                    ["prefix"] = context.CommandPrefix,
                    ["massban.count"] = accounts.ToString(CultureInfo.InvariantCulture),
                },
            },
            ct
        );
}
