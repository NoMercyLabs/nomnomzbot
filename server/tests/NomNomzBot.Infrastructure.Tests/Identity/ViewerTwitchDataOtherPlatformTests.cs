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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.People;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// The Twitch rows of a template (profile, chat color, channel, stream) are only asked for the Twitch account a
/// Kick viewer connected. A viewer without one reads as nothing, and Twitch is not asked.
/// </summary>
public sealed class ViewerTwitchDataOtherPlatformTests : IAsyncLifetime
{
    private readonly ITwitchUsersApi _users = EveryNameTwitchDirectory.Create();
    private readonly ITwitchChatApi _chat = Substitute.For<ITwitchChatApi>();
    private readonly ITwitchChannelsApi _channels = Substitute.For<ITwitchChannelsApi>();
    private readonly ITwitchStreamsApi _streams = Substitute.For<ITwitchStreamsApi>();
    private SharedPlatformIdFixture _people = null!;
    private ServiceProvider _services = null!;

    public async Task InitializeAsync()
    {
        _people = await SharedPlatformIdFixture.CreateAsync();
        await _people.SeedOthersAsync();
        _chat
            .GetUserChatColorsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUserChatColor>>([]));
        _channels
            .GetChannelInformationByTwitchIdsAsync(
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success<IReadOnlyList<TwitchChannelInformation>>([]));
        _streams
            .GetStreamsAsync(
                Arg.Any<TwitchStreamsFilter>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchStream>([], null, 0)));
        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(_people.Db);
        services.AddSingleton<IMentionTargetResolver>(new MentionTargetResolver(_people.Db));
        services.AddSingleton(_users);
        services.AddSingleton(_chat);
        services.AddSingleton(_channels);
        services.AddSingleton(_streams);
        _services = services.BuildServiceProvider();
    }

    public Task DisposeAsync()
    {
        _services.Dispose();
        _people.Dispose();
        return Task.CompletedTask;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_chatter_without_a_connected_account_is_not_asked_about(bool isKnown)
    {
        if (isKnown)
            await _people.SeedChatterAsync(linked: false);

        await AssertNothingAskedAsync(ViewerSide.User, ChatterSeeds());
    }

    [Theory]
    [InlineData(KickCast.StrangerLogin)]
    [InlineData(KickCast.UnknownName)]
    public async Task A_named_viewer_without_a_connected_account_is_not_asked_about(string name)
    {
        await AssertNothingAskedAsync(ViewerSide.Target, TargetSeeds(name));
    }

    [Fact]
    public async Task The_chatter_with_a_connected_account_is_asked_about_on_that_account()
    {
        await _people.SeedChatterAsync(linked: true);

        await AssertAskedAboutAsync(ViewerSide.User, ChatterSeeds(), KickCast.ChatterTwitchId);
    }

    [Fact]
    public async Task A_named_viewer_with_a_connected_account_is_asked_about_on_that_account()
    {
        await AssertAskedAboutAsync(
            ViewerSide.Target,
            TargetSeeds($"@{KickCast.FriendLogin}"),
            KickCast.FriendTwitchId
        );
    }

    private static Dictionary<string, string> ChatterSeeds() =>
        new()
        {
            ["user.id"] = SharedPlatformIdFixture.SharedId,
            ["user.name"] = SharedPlatformIdFixture.KickLogin,
            ["user.provider"] = AuthEnums.Platform.Kick,
            ["user"] = "Kick Person",
        };

    private static Dictionary<string, string> TargetSeeds(string typed) =>
        new() { ["target"] = typed, ["user.provider"] = AuthEnums.Platform.Kick };

    private async Task<ViewerTwitchData> DataOfAsync(
        ViewerSide side,
        Dictionary<string, string> seeds
    )
    {
        ViewerRef? who = await new DbViewerDirectory().ResolveAsync(
            _services,
            side,
            seeds,
            CancellationToken.None
        );
        who.Should().NotBeNull();
        return new(_services.GetRequiredService<IServiceScopeFactory>(), who);
    }

    private async Task AssertNothingAskedAsync(ViewerSide side, Dictionary<string, string> seeds)
    {
        ViewerTwitchData data = await DataOfAsync(side, seeds);

        (await data.UserAsync()).Should().BeNull();
        (await data.ColorAsync()).Should().BeNull();
        (await data.ChannelAsync()).Should().BeNull();
        (await data.StreamAsync()).Should().BeNull();
        _users.ReceivedCalls().Should().BeEmpty();
        _chat.ReceivedCalls().Should().BeEmpty();
        _channels.ReceivedCalls().Should().BeEmpty();
        _streams.ReceivedCalls().Should().BeEmpty();
    }

    private async Task AssertAskedAboutAsync(
        ViewerSide side,
        Dictionary<string, string> seeds,
        string twitchId
    )
    {
        ViewerTwitchData data = await DataOfAsync(side, seeds);

        (await data.UserAsync())!.Id.Should().Be(twitchId);
        await data.ColorAsync();
        await data.ChannelAsync();
        await data.StreamAsync();

        await _chat
            .Received(1)
            .GetUserChatColorsAsync(
                Arg.Is<IReadOnlyList<string>>(ids => ids.Count == 1 && ids[0] == twitchId),
                Arg.Any<CancellationToken>()
            );
        await _channels
            .Received(1)
            .GetChannelInformationByTwitchIdsAsync(
                Arg.Is<IReadOnlyList<string>>(ids => ids.Count == 1 && ids[0] == twitchId),
                Arg.Any<CancellationToken>()
            );
        await _streams
            .Received(1)
            .GetStreamsAsync(
                Arg.Is<TwitchStreamsFilter>(filter =>
                    filter.UserIds!.Count == 1 && filter.UserIds[0] == twitchId
                ),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            );
    }
}
