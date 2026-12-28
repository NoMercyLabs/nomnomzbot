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

using System.Security.Cryptography;
using System.Text;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Platform.Pipeline;

/// <summary>Runs a step once per trigger, also when the same message or redemption reaches the bot twice.</summary>
internal static class OncePerTrigger
{
    private static readonly TimeSpan ClaimKept = TimeSpan.FromDays(1);

    public static IdempotencyKey Claim(TimeProvider clock, string scope, Guid channel, string key)
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        return new()
        {
            Scope = scope,
            Key = key,
            BroadcasterId = channel,
            CreatedAt = now,
            ExpiresAt = now + ClaimKept,
        };
    }

    /// <summary>
    /// Runs <paramref name="work"/> once for this trigger, step and <paramref name="input"/>. A failed step gives
    /// its claim back, so the same trigger can try again.
    /// </summary>
    public static async Task<ActionResult> RunOncePerTriggerAsync(
        this IApplicationDbContext db,
        TimeProvider clock,
        PipelineExecutionContext run,
        string step,
        string input,
        Func<Task<ActionResult>> work
    )
    {
        // Hashed, because the input can be longer than the key column.
        byte[] source = Encoding.UTF8.GetBytes($"{run.TriggerId}:{run.CurrentStepId:N}:{input}");
        string key = Convert.ToHexString(SHA256.HashData(source));
        IdempotencyKey claim = Claim(clock, step, run.BroadcasterId, key);
        if (!await db.TryClaimAsync(claim, run.CancellationToken))
            return ActionResult.Failure(
                $"{step}: this step already did this for this trigger",
                "ALREADY_RECORDED"
            );

        ActionResult result = await work();
        if (!result.Succeeded)
            await db.ReleaseClaimAsync(claim, run.CancellationToken);
        return result;
    }
}
