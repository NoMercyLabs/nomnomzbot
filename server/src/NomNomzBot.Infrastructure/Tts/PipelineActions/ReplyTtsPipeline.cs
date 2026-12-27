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

using System.Text.Json;
using NomNomzBot.Application.Abstractions.Pipeline;

namespace NomNomzBot.Infrastructure.Tts.PipelineActions;

/// <summary>Runs one resolved chat reply through the existing play_tts pipeline action.</summary>
internal static class ReplyTtsPipeline
{
    /// <summary>
    /// Marks a <c>play_tts</c> step as a reply the streamer set to be read aloud. The rules about who may be
    /// heard, and "Skip bot messages", are for other lines and do not silence it.
    /// </summary>
    public const string SpokenReply = "spoken_reply";

    private const string Graph = $$$"""
        {"steps":[{"action":{"type":"play_tts","text":"{tts.reply}","{{{SpokenReply}}}":true}}]}
        """;

    /// <summary>The same step for a run that is already going; it reads the reply from <c>tts.reply</c>.</summary>
    public static ActionDefinition Step() =>
        new()
        {
            Type = "play_tts",
            Parameters = new()
            {
                ["text"] = JsonSerializer.SerializeToElement("{tts.reply}"),
                [SpokenReply] = JsonSerializer.SerializeToElement(value: true),
            },
        };

    /// <summary>True for a step whose output is the line it posted in chat.</summary>
    public static bool PostsChatReply(string actionType) =>
        actionType is "send_message" or "send_reply" or "send_random_message";

    public static bool IsSpokenReply(ActionDefinition action) =>
        string.Equals(action.GetString(SpokenReply), "true", StringComparison.OrdinalIgnoreCase);

    public static Task<PipelineExecutionResult> QueueAsync(
        IPipelineEngine engine,
        Guid broadcasterId,
        string userId,
        string displayName,
        string? platform,
        string text,
        CancellationToken cancellationToken
    ) =>
        engine.ExecuteAsync(
            new PipelineRequest
            {
                BroadcasterId = broadcasterId,
                PipelineJson = Graph,
                TriggeredByUserId = userId,
                TriggeredByDisplayName = displayName,
                TriggeredByPlatform = platform,
                InitialVariables = new() { ["tts.reply"] = text },
            },
            cancellationToken
        );
}
