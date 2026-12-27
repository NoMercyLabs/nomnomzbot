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
/// Wires the <c>channel.raid.out</c> event response to a small pipeline — stop the stream, pause the
/// music, confirm the raid in chat — so those three actions fire REACTIVELY off Twitch's own signal
/// that the raid has HAPPENED, instead of a guessed elapsed-time offset (see <see cref="RaidFlowSeeder"/>
/// for why the fixed-countdown approach was abandoned 2026-09-02).
///
/// <para>That signal is the <c>channel.raid</c> subscription keyed on <c>from_broadcaster_user_id</c>,
/// which Twitch sends once the raid executes and the viewers have moved;
/// <c>OutgoingRaidAlertHandler</c> turns it into this response and seeds
/// <c>user</c>/<c>user.id</c>/<c>user.name</c>/<c>viewers</c> as template variables. It used to be
/// <c>channel.moderate</c>'s <c>raid</c> action instead — which fires when the countdown STARTS, so this
/// pipeline ended the broadcast at the beginning of the raid, taking the countdown and the outro with it.
/// The countdown moment is now <c>channel.raid.start</c>, and anything that belongs during the raid rather
/// than after it goes there.</para>
/// </summary>
/// <remarks>
/// Idempotent: <see cref="EventResponseDefaultsSeeder"/> (Order 81) already guarantees a
/// <c>channel.raid.out</c> row exists for every channel (disabled, <c>chat_message</c>, empty
/// <c>Message</c>) before this seeder runs. A row already pointed at a BUILT pipeline, or carrying the
/// streamer's own non-empty chat message, is the streamer's own configuration and is never touched —
/// only the untouched default stub gets wired up. Order 83 — after <see cref="RaidFlowSeeder"/> (82),
/// no FK dependency between them, just keeping the raid-flow seeders adjacent.
/// </remarks>
public sealed class RaidCommitFlowSeeder : ISeeder
{
    private readonly IApplicationDbContext _db;

    public RaidCommitFlowSeeder(IApplicationDbContext db) => _db = db;

    public int Order => 83;

    private const string EventType = "channel.raid.out";

    /// <summary>The startup <see cref="ISeeder"/> pass: seeds every channel.</summary>
    public Task SeedAsync(CancellationToken ct = default) => SeedAsync(broadcasterId: null, ct);

    /// <summary>
    /// Seeds the raid-commit flow for a single channel or, when <paramref name="broadcasterId"/> is
    /// null, every channel whose <c>channel.raid.out</c> response is still the untouched default.
    /// </summary>
    public Task SeedAsync(Guid? broadcasterId, CancellationToken ct = default) =>
        WireAsync(broadcasterId, activate: false, ct);

    /// <summary>
    /// The onboarding pass of a channel that is new: the wired row also stops following the platform
    /// default, so the flow runs. A channel that existed before is only ever wired, never switched on.
    /// </summary>
    public Task SeedNewChannelAsync(Guid broadcasterId, CancellationToken ct = default) =>
        WireAsync(broadcasterId, activate: true, ct);

    private async Task WireAsync(Guid? broadcasterId, bool activate, CancellationToken ct)
    {
        List<Guid> channelIds = broadcasterId switch
        {
            { } id => [id],
            _ => await _db.Channels.Select(c => c.Id).ToListAsync(ct),
        };

        if (channelIds.Count == 0)
            return;

        List<EventResponse> responses = await _db
            .EventResponses.Where(r =>
                channelIds.Contains(r.BroadcasterId) && r.EventType == EventType
            )
            .ToListAsync(ct);

        HashSet<Guid> pipelineIdsWithSteps =
        [
            .. await _db
                .PipelineSteps.Where(s => channelIds.Contains(s.BroadcasterId))
                .Select(s => s.PipelineId)
                .Distinct()
                .ToListAsync(ct),
        ];

        foreach (EventResponse response in responses)
        {
            // Already wired to a BUILT pipeline — the streamer's own (or a prior run of this seeder).
            if (
                response is { ResponseType: "pipeline", PipelineId: { } pid }
                && pipelineIdsWithSteps.Contains(pid)
            )
                continue;

            // A non-empty chat_message is the streamer's own customization (this is exactly what
            // Stoney's channel carried before tonight — the legacy bot's own hard-coded "We have
            // raided out to..." line) — never overwritten, only the untouched empty default is.
            if (
                response.ResponseType == "chat_message"
                && !string.IsNullOrWhiteSpace(response.Message)
            )
                continue;

            // A row with a choice of its own (a deleted or cleared flow) stays as the streamer left it.
            if (!response.FollowsPlatformDefault)
                continue;

            await Flow.BindAsync(_db, response, ct);
            response.FollowsPlatformDefault = !activate;
        }

        await _db.SaveChangesAsync(ct);
    }

    internal static readonly SuppliedEventFlow Flow = new(
        EventType,
        "Raid committed",
        "Stops the stream, pauses the music, and confirms the raid in chat once Twitch "
            + "reports the raid as under way. Every step is an ordinary block.",
        (pipelineId, channelId, _) => SuppliedEventFlow.Rows(pipelineId, channelId, BuildSteps())
    );

    /// <summary>The action graph of THIS flow, built from the same step list a channel gets: the payload
    /// <c>PipelinePlatformContentSeeder</c> publishes as the <c>raid_commit</c> pipeline definition.</summary>
    internal static string BuildPlatformContentPayloadJson() => Flow.GraphJson();

    private const string StopConfig = """{"action":"stop"}""";
    private const string AnnounceConfig =
        """{"message":"We have raided out to https://twitch.tv/{user.name}, See you there!"}""";

    private static IEnumerable<SuppliedStep> BuildSteps()
    {
        // ContinueOnError on both — one failing (a flaky OBS bridge, say) must never stop the other,
        // matching the legacy bot's two separate try/catches around StopStreaming and PauseSpotify.
        yield return new("obs_streaming", StopConfig, ContinueOnError: true);
        yield return new("music_pause", "{}", ContinueOnError: true);
        // {user.name} is the raided channel's login, seeded by OutgoingRaidAlertHandler for channel.raid.out
        // (with {user}/{user.id}/{viewers}, per EventResponsePresetCatalog). An announcement with the
        // channel link, like the old bot's raid-out line.
        yield return new("announce", AnnounceConfig);
    }
}
