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
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands.Builtins;

/// <summary>
/// <c>!commands</c> and <c>!help</c> list only what the channel can really use: a command whose feature area is
/// inactive is left out.
/// </summary>
public sealed class CommandsBuiltinFeatureGateTests
{
    private static readonly Guid Channel = Guid.Parse("0198a000-0000-7000-8000-00000000f002");

    [Fact]
    public async Task The_listing_omits_sr_when_song_requests_are_off_and_keeps_a_base_command()
    {
        MusicChannelFixture music = new(songRequestsOn: false, provider: "spotify");

        IReadOnlyList<string> triggers = await ListAsync(music);

        triggers.Should().Contain("!uptime");
        triggers.Should().NotContain("!sr");
    }

    [Fact]
    public async Task The_listing_omits_sr_when_no_music_provider_is_connected()
    {
        MusicChannelFixture music = new(songRequestsOn: true, provider: null);

        IReadOnlyList<string> triggers = await ListAsync(music);

        triggers.Should().NotContain("!sr");
    }

    [Fact]
    public async Task The_listing_keeps_sr_when_song_requests_are_on_and_a_provider_is_connected()
    {
        MusicChannelFixture music = new(songRequestsOn: true, provider: "spotify");

        IReadOnlyList<string> triggers = await ListAsync(music);

        triggers.Should().Contain("!sr").And.Contain("!uptime");
    }

    private static async Task<IReadOnlyList<string>> ListAsync(MusicChannelFixture music)
    {
        IBuiltinCommand uptime = Substitute.For<IBuiltinCommand>();
        uptime.BuiltinKey.Returns("uptime");
        IBuiltinCommandCatalog catalog = Substitute.For<IBuiltinCommandCatalog>();
        catalog.Get("sr").Returns(music.SongRequest);
        catalog.Get("uptime").Returns(uptime);
        uptime
            .IsAvailableToAsync(Arg.Any<BuiltinCommandContext>(), Arg.Any<CancellationToken>())
            .Returns(true);

        IBuiltinCommandService service = Substitute.For<IBuiltinCommandService>();
        service
            .ListAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<BuiltinCommandDto>>([Row("sr"), Row("uptime")]));
        ICommandService commands = Substitute.For<ICommandService>();
        commands
            .ListAsync(Arg.Any<string>(), Arg.Any<PaginationParams>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new PagedList<CommandListItem>([], 1, 100, 0)));

        IServiceProvider services = Substitute.For<IServiceProvider>();
        services.GetService(typeof(IBuiltinCommandService)).Returns(service);
        services.GetService(typeof(IBuiltinCommandCatalog)).Returns(catalog);
        services.GetService(typeof(IBuiltinFeatureGate)).Returns(music.Gate);

        CommandsBuiltin sut = new(commands, services, TestBuiltinComposer.Create());
        BuiltinCommandContext context = new()
        {
            BroadcasterId = Channel,
            TriggeringUserId = "u-1",
            TriggeringUserDisplayName = "Viewer",
        };
        return await sut.ResolveEnabledTriggersAsync(context, CancellationToken.None);
    }

    private static BuiltinCommandDto Row(string key) =>
        new(key, key, true, 5, 0, "Everyone", key, false, false, false, null, null, null, 0);
}
