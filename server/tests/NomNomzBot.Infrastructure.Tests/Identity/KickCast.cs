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
using NomNomzBot.Infrastructure.Chat.EventHandlers;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// The Kick people the privacy tests talk about, next to the chatter and the Twitch person of
/// <see cref="SharedPlatformIdFixture"/>: a friend who connected Twitch, a stranger who did not, and two
/// people who show the same name.
/// </summary>
internal static class KickCast
{
    public const string ChatterTwitchId = "2002";
    public const string FriendLogin = "kick_friend";
    public const string FriendTwitchId = "1001";
    public const string StrangerLogin = "kick_stranger";
    public const string TwinName = "Twin";
    public const string UnknownName = "nobody_here";

    public static async Task SeedOthersAsync(this SharedPlatformIdFixture people)
    {
        Guid friend = await people.SeedKickViewerAsync("8001", FriendLogin, "Kick Friend");
        await people.LinkTwitchAccountAsync(friend, FriendTwitchId, "friend_on_twitch");
        await people.SeedKickViewerAsync("8002", StrangerLogin, "Kick Stranger");
        Guid firstTwin = await people.SeedKickViewerAsync("8003", "twin_one", TwinName);
        await people.LinkTwitchAccountAsync(firstTwin, "3003", "twin_on_twitch");
        await people.SeedKickViewerAsync("8004", "twin_two", TwinName);
    }

    /// <summary>The chatter is a person the bot knows, with or without a connected Twitch account.</summary>
    public static async Task<Guid> SeedChatterAsync(
        this SharedPlatformIdFixture people,
        bool linked
    )
    {
        Guid chatter = await people.SeedKickPersonAsync();
        if (linked)
            await people.LinkTwitchAccountAsync(chatter, ChatterTwitchId, "chatter_on_twitch");
        return chatter;
    }

    /// <summary>A Kick run whose chat command had these words after it, filled the way chat fills them.</summary>
    public static PipelineExecutionContext RunWithArgs(string args)
    {
        PipelineExecutionContext run = SharedPlatformIdFixture.KickRun();
        foreach ((string key, string value) in ChatMessageHandler.BuildArgumentVariables(args))
            run.Variables[key] = value;
        return run;
    }
}
