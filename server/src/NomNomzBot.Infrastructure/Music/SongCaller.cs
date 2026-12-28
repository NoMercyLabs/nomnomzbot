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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>The person who typed a command or started a run, as the song queue knows them.</summary>
internal static class SongCaller
{
    public static async Task<SongRequester> CallerAsync(
        this IMusicService music,
        BuiltinCommandContext context,
        CancellationToken cancellationToken
    ) =>
        new(
            await music.FindRequesterAsync(
                context.TriggeringPlatform ?? AuthEnums.Platform.Twitch,
                context.TriggeringUserId,
                cancellationToken
            ),
            [context.TriggeringUserDisplayName, context.TriggeringUserLogin]
        );

    public static async Task<SongRequester> CallerAsync(
        this IMusicService music,
        PipelineExecutionContext run
    ) =>
        new(
            await music.FindRequesterAsync(
                run.PlatformOfTriggeringUser(),
                run.TriggeredByUserId,
                run.CancellationToken
            ),
            [run.TriggeredByDisplayName]
        );
}
