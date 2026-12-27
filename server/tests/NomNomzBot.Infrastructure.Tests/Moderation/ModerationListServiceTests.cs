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
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Tests.Chat;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>A long ban list shows its real total, and a search or an unban is right beyond the first page.</summary>
public sealed class ModerationListServiceTests
{
    private const string Channel = "019f2802-5c77-7dc8-b6f6-b4b98e624b8a";

    private readonly IModerationService _moderation = Substitute.For<IModerationService>();
    private readonly ModerationListService _lists;

    public ModerationListServiceTests()
    {
        _lists = new(_moderation, new EmoteTestCache());
        TwitchHolds(560);
    }

    private void TwitchHolds(int count) =>
        _moderation
            .GetBannedUsersAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(Enumerable.Range(1, count).Select(Ban).ToList()));

    private static BannedUserDto Ban(int number) =>
        new(
            UserId: $"{9000 + number}",
            Username: $"viewer_{number:000}",
            Reason: null,
            BannedBy: "a_moderator",
            BannedAt: new(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc),
            Platform: "twitch"
        );

    private async Task<PagedList<BannedUserDto>> ReadAsync(string? search, PaginationParams? page)
    {
        Result<PagedList<BannedUserDto>> result = await _lists.GetBansAsync(
            Channel,
            new(search, page)
        );
        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        return result.Value;
    }

    [Fact]
    public async Task The_first_page_holds_50_of_560_and_a_search_finds_number_559()
    {
        PagedList<BannedUserDto> first = await ReadAsync(null, new(1, 50));
        PagedList<BannedUserDto> found = await ReadAsync("VIEWER_559", new(1, 50));

        first.Items.Should().HaveCount(50);
        first.TotalCount.Should().Be(560);
        found.Items.Select(ban => ban.Username).Should().Equal("viewer_559");
        found.TotalCount.Should().Be(1);
    }

    [Fact]
    public async Task A_caller_that_asks_for_no_page_gets_every_ban()
    {
        PagedList<BannedUserDto> everyone = await ReadAsync(null, page: null);

        everyone.Items.Should().HaveCount(560);
        everyone.HasNextPage.Should().BeFalse();
    }

    [Fact]
    public async Task An_unbanned_person_is_gone_from_the_next_search()
    {
        await ReadAsync(null, new(1, 50));
        TwitchHolds(558);
        await _lists.ForgetBansAsync(Channel);

        PagedList<BannedUserDto> found = await ReadAsync("viewer_559", new(1, 50));

        found.Items.Should().BeEmpty();
    }
}
