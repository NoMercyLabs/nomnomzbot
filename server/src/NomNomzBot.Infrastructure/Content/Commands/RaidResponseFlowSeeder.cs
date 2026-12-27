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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Content;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Commands.Entities;

namespace NomNomzBot.Infrastructure.Content.Commands;

/// <summary>
/// Gives a channel's untouched <c>channel.raid</c> response the three things the old bot did for an
/// incoming raid: the chat welcome, the same line spoken, and a priority shoutout of the raider.
///
/// <para>The platform default row carries one chat line (or the tone catalogue's line) and no steps, so a
/// channel that follows it welcomes raiders in chat only. This seeder wires the channel's own row to a small
/// pipeline instead, and the row stops following the platform default — the executor ignores a pipeline on a
/// row that still follows it.</para>
/// </summary>
/// <remarks>
/// Idempotent on the same terms as <see cref="RaidStartFlowSeeder"/>: only a row that still follows the
/// platform default is wired up. A row the channel saved itself (its own message, its own pipeline, or an
/// off switch) has <c>FollowsPlatformDefault = false</c> and is never touched, and a row already pointing at
/// a BUILT pipeline is left alone. Order 86, after the other raid seeders.
/// </remarks>
public sealed class RaidResponseFlowSeeder(IApplicationDbContext db) : ISeeder
{
    private const string EventType = "channel.raid";

    private const string WelcomeLine =
        "{user} just raided with {viewers} viewers! Welcome raiders!";

    public int Order => 86;

    /// <summary>The startup <see cref="ISeeder"/> pass: seeds every channel.</summary>
    public Task SeedAsync(CancellationToken ct = default) => SeedAsync(broadcasterId: null, ct);

    /// <summary>Seeds a single channel or, when <paramref name="broadcasterId"/> is null, every channel.</summary>
    public async Task SeedAsync(Guid? broadcasterId, CancellationToken ct = default)
    {
        List<EventResponse> responses = await db
            .EventResponses.Where(r =>
                r.EventType == EventType
                && r.FollowsPlatformDefault
                && (broadcasterId == null || r.BroadcasterId == broadcasterId)
            )
            .ToListAsync(ct);

        if (responses.Count == 0)
            return;

        List<Guid> channelIds = responses.Select(r => r.BroadcasterId).Distinct().ToList();
        HashSet<Guid> pipelineIdsWithSteps =
        [
            .. await db
                .PipelineSteps.Where(s => channelIds.Contains(s.BroadcasterId))
                .Select(s => s.PipelineId)
                .Distinct()
                .ToListAsync(ct),
        ];

        foreach (EventResponse response in responses)
        {
            if (response.PipelineId is { } pid && pipelineIdsWithSteps.Contains(pid))
                continue;

            await Flow.BindAsync(db, response, ct);
            response.FollowsPlatformDefault = false;
        }

        await db.SaveChangesAsync(ct);
    }

    internal static readonly SuppliedEventFlow Flow = new(
        EventType,
        "Raid response",
        "Welcomes the raiders in chat, says it out loud and shouts out the raider. "
            + "Every step is an ordinary block.",
        (pipelineId, channelId, _) => SuppliedEventFlow.Rows(pipelineId, channelId, BuildSteps())
    );

    /// <summary>The action graph of THIS flow, built from the same step list a channel gets: the v1 payload
    /// <c>PipelinePlatformContentSeeder</c> publishes as the <c>raid_in</c> pipeline definition.</summary>
    internal static string BuildPlatformContentPayloadJson() => Flow.GraphJson();

    // The shoutout needs no flag for the raid case: ShoutoutAction reads event.name = channel.raid and
    // then queues it ahead of auto-shoutouts. It does not speak (the long custom speech held the speech queue
    // for minutes); the short spoken raid line is the play_tts step above it.
    private static IEnumerable<SuppliedStep> BuildSteps()
    {
        yield return new("send_message", $$"""{"message":"{{WelcomeLine}}"}""");
        yield return new("play_tts", $$"""{"text":"{{WelcomeLine}}"}""");
        yield return new("shoutout", """{"user_id":"{user.id}"}""");
    }
}
