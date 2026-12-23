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

using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// The shared body of <c>!points</c> and its alias <c>!balance</c>: the caller's wallet balance in the channel's
/// own currency name, read from <see cref="ICurrencyAccountService"/>. A channel whose currency is switched off
/// gets no reply at all (an empty success is silent), and both triggers speak with the <c>points</c> reply group.
/// </summary>
public abstract class PointsBuiltinBase(
    ICurrencyAccountService wallets,
    ICurrencyConfigService currencies,
    IUserService users,
    IBuiltinResponseComposer composer
) : IBuiltinCommand
{
    public abstract string BuiltinKey { get; }
    public string? FeatureArea => BuiltinFeatureAreas.Points;
    public int DefaultCooldownSeconds => 0;
    public int DefaultUserCooldownSeconds => 12;
    public int DefaultMinPermissionLevel => 0;
    public IReadOnlyList<CommandArgument> Arguments => [];

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        Result<CurrencyConfigDto> currency = await currencies.GetConfigAsync(
            context.BroadcasterId,
            ct
        );
        if (currency.IsFailure || !currency.Value.IsEnabled)
            return Result.Success(string.Empty);

        Result<UserDto> caller = await users.GetOrCreateAsync(
            context.TriggeringUserId,
            context.TriggeringUserLogin,
            context.TriggeringUserDisplayName,
            cancellationToken: ct
        );
        if (caller.IsFailure || !Guid.TryParse(caller.Value.Id, out Guid callerId))
            return await ReplyAsync(
                context,
                BuiltinResponseSlots.Points.AccountUnresolved,
                "points: your account could not be resolved.",
                null,
                ct
            );

        Result<long> balance = await wallets.GetBalanceAsync(context.BroadcasterId, callerId, ct);
        if (balance.IsFailure)
            return Result.Success(string.Empty);

        string currencyName = (balance.Value == 1) switch
        {
            true => currency.Value.CurrencyName,
            false => currency.Value.CurrencyNamePlural ?? currency.Value.CurrencyName,
        };
        return await ReplyAsync(
            context,
            BuiltinResponseSlots.Points.Balance,
            "{points.user} has {points.balance} {points.currency}.",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["points.user"] = context.TriggeringUserChatName,
                ["points.balance"] = balance.Value.ToString(),
                ["points.currency"] = currencyName,
            },
            ct
        );
    }

    private async Task<Result<string>> ReplyAsync(
        BuiltinCommandContext context,
        string slot,
        string neutralFallback,
        IReadOnlyDictionary<string, string>? variables,
        CancellationToken ct
    ) =>
        Result.Success(
            await composer.ComposeAsync(
                context,
                BuiltinResponseSlots.Points.Key,
                slot,
                neutralFallback,
                variables,
                ct
            )
        );
}

/// <summary>Chat builtin <c>!points</c> — the caller's balance.</summary>
public sealed class PointsBuiltin(
    ICurrencyAccountService wallets,
    ICurrencyConfigService currencies,
    IUserService users,
    IBuiltinResponseComposer composer
) : PointsBuiltinBase(wallets, currencies, users, composer)
{
    public override string BuiltinKey => BuiltinResponseSlots.Points.Key;
}

/// <summary>Chat builtin <c>!balance</c> — the alias of <c>!points</c>.</summary>
public sealed class BalanceBuiltin(
    ICurrencyAccountService wallets,
    ICurrencyConfigService currencies,
    IUserService users,
    IBuiltinResponseComposer composer
) : PointsBuiltinBase(wallets, currencies, users, composer)
{
    public override string BuiltinKey => "balance";
}
