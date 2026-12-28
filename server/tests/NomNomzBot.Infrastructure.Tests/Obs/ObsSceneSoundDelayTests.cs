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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Obs.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Obs.EventHandlers;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>A scene that goes live gets back exactly the sound delays saved for it, and nothing else moves.</summary>
public sealed class ObsSceneSoundDelayTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0199c000-0000-7000-8000-0000000000d1");
    private static readonly Guid OtherChannel = Guid.Parse("0199c000-0000-7000-8000-0000000000d2");

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly ObsSceneSoundDelayStore _store;
    private readonly ObsSceneSoundDelayRestorer _restorer;
    private readonly List<(string Input, int DelayMs)> _written = [];

    public ObsSceneSoundDelayTests()
    {
        _connection.Open();
        _db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
        _store = new(_db, Substitute.For<IEventBus>());

        IObsControlService obs = Substitute.For<IObsControlService>();
        obs.SetInputSyncOffsetAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                _written.Add((call.ArgAt<string>(1), call.ArgAt<int>(2)));
                return Result.Success();
            });
        _restorer = new(_store, obs, NullLogger<ObsSceneSoundDelayRestorer>.Instance);
    }

    private Task ChangeSceneAsync(string sceneName, string kind = ObsStateKinds.ProgramScene) =>
        _restorer.HandleAsync(
            new()
            {
                BroadcasterId = Channel,
                Kind = kind,
                SceneName = sceneName,
            }
        );

    [Fact]
    public async Task A_scene_change_puts_back_only_the_delays_saved_for_that_scene()
    {
        await _store.SaveAsync(Channel, new("Camera", "Mic", 100));
        await _store.SaveAsync(Channel, new("Camera", "Mic", 240));
        await _store.SaveAsync(Channel, new("Game", "Mic", 80));
        await _store.SaveAsync(OtherChannel, new("Camera", "Desktop", 500));

        await ChangeSceneAsync("Camera");

        _written.Should().Equal(("Mic", 240));
    }

    [Fact]
    public async Task A_scene_without_saved_delays_and_a_preview_change_leave_obs_alone()
    {
        await _store.SaveAsync(Channel, new("Camera", "Mic", 240));

        await ChangeSceneAsync("Break");
        await ChangeSceneAsync("Camera", ObsStateKinds.PreviewScene);

        _written.Should().BeEmpty();
    }

    [Fact]
    public async Task A_forgotten_delay_is_not_put_back_and_the_others_stay()
    {
        await _store.SaveAsync(Channel, new("Camera", "Mic", 240));
        await _store.SaveAsync(Channel, new("Camera", "Desktop", 60));

        await _store.ForgetAsync(Channel, "Camera", "Mic");
        await ChangeSceneAsync("Camera");

        _written.Should().Equal(("Desktop", 60));
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
