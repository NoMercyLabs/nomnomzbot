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

using FluentAssertions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Music;

namespace NomNomzBot.Infrastructure.Tests.Music;

public class YouTubePlaylistLinkTests
{
    [Theory]
    [InlineData("https://www.youtube.com/playlist?list=PLabc_123-XY")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ&list=PLabc_123-XY")]
    [InlineData("https://music.youtube.com/playlist?list=PLabc_123-XY")]
    [InlineData("youtube.com/playlist?list=PLabc_123-XY")]
    [InlineData("<https://youtube.com/playlist?list=PLabc_123-XY>.")]
    public void Accepted_links_give_the_playlist_id(string link)
    {
        Result<string> result = YouTubePlaylistLink.TryGetPlaylistId(link);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("PLabc_123-XY");
    }

    [Theory]
    [InlineData("https://open.spotify.com/playlist/abc", "That link is not a YouTube link.")]
    [InlineData("not a link", "That link is not a YouTube link.")]
    [InlineData(
        "https://www.youtube.com/watch?v=dQw4w9WgXcQ",
        "That YouTube link has no playlist in it."
    )]
    [InlineData(
        "https://www.youtube.com/playlist?list=",
        "That YouTube playlist link has an invalid playlist id."
    )]
    [InlineData(
        "https://www.youtube.com/playlist?list=PL!abc",
        "That YouTube playlist link has an invalid playlist id."
    )]
    [InlineData(
        "https://www.youtube.com/watch?v=x&list=RDdQw4w9WgXcQ",
        "That is a YouTube auto-mix (Radio) playlist, which cannot be used as a source."
    )]
    [InlineData(
        "https://www.youtube.com/playlist?list=WL",
        "That is the private Watch Later list, which cannot be used as a source."
    )]
    public void Refused_links_give_the_plain_reason(string link, string reason)
    {
        Result<string> result = YouTubePlaylistLink.TryGetPlaylistId(link);

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be(reason);
    }
}
