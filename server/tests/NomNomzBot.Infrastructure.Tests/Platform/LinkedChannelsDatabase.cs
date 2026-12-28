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

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform;

/// <summary>
/// The real database model with one streamer's Twitch and YouTube channel (PRODUCT-ALIGNMENT D1: the YouTube
/// chat runs the Twitch channel's config), and a second streamer who has YouTube only.
/// </summary>
internal sealed class LinkedChannelsDatabase : IDisposable
{
    public static readonly Guid Streamer = Guid.Parse("0199c000-0000-7000-8000-0000000000c0");
    public static readonly Guid Twitch = Guid.Parse("0199c000-0000-7000-8000-0000000000c1");
    public static readonly Guid YouTube = Guid.Parse("0199c000-0000-7000-8000-0000000000c2");
    public static readonly Guid UnlinkedYouTube = Guid.Parse(
        "0199c000-0000-7000-8000-0000000000c3"
    );
    public static readonly Guid Kick = Guid.Parse("0199c000-0000-7000-8000-0000000000c5");

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public LinkedChannelsDatabase()
    {
        _connection.Open();
        using AppDbContext db = NewContext();
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
        AddChannel(db, Twitch, Streamer, AuthEnums.Platform.Twitch);
        AddChannel(db, YouTube, Streamer, AuthEnums.Platform.YouTube);
        AddChannel(
            db,
            UnlinkedYouTube,
            Guid.Parse("0199c000-0000-7000-8000-0000000000c4"),
            AuthEnums.Platform.YouTube
        );
        db.SaveChanges();
    }

    /// <summary>Gives the streamer a Kick channel too.</summary>
    public void AddKick()
    {
        using AppDbContext db = NewContext();
        AddChannel(db, Kick, Streamer, AuthEnums.Platform.Kick);
        db.SaveChanges();
    }

    /// <summary>A context as an event handler gets it: no channel is ambient.</summary>
    public AppDbContext NewContext(params IInterceptor[] interceptors) =>
        new(Options(interceptors));

    /// <summary>A context as a request for that channel gets it: the tenant filter is on.</summary>
    public AppDbContext NewRequestContext(Guid channelId)
    {
        CurrentTenantService tenant = new();
        tenant.SetTenant(channelId);
        return NewRequestContext(tenant);
    }

    /// <summary>The same, for a service that must share the request's tenant with the context.</summary>
    public AppDbContext NewRequestContext(CurrentTenantService tenant) => new(Options([]), tenant);

    /// <summary>The YouTube channel as the running bot holds it in memory, with the Twitch channel's settings.</summary>
    public static ChannelContext YouTubeInMemory() =>
        new()
        {
            BroadcasterId = YouTube,
            TwitchChannelId = string.Empty,
            ChannelName = "streamer",
            ConfigBroadcasterId = Twitch,
        };

    /// <summary>The registry of the running bot, with both channels of the streamer loaded.</summary>
    public static IChannelRegistry RegistryInMemory()
    {
        IChannelRegistry channels = Substitute.For<IChannelRegistry>();
        channels.Get(YouTube).Returns(YouTubeInMemory());
        channels
            .Get(Twitch)
            .Returns(
                new ChannelContext
                {
                    BroadcasterId = Twitch,
                    TwitchChannelId = "123",
                    ChannelName = "streamer",
                }
            );
        return channels;
    }

    public void Dispose() => _connection.Dispose();

    private DbContextOptions<AppDbContext> Options(IInterceptor[] interceptors) =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(interceptors)
            .Options;

    private static void AddChannel(AppDbContext db, Guid id, Guid ownerUserId, string provider)
    {
        string name = $"{provider}-{id:N}";
        db.Channels.Add(
            new()
            {
                Id = id,
                OwnerUserId = ownerUserId,
                Provider = provider,
                ExternalChannelId = name,
                TwitchChannelId = provider switch
                {
                    AuthEnums.Platform.Twitch => name,
                    _ => null,
                },
                Name = name,
                NameNormalized = name,
                IsOnboarded = true,
                OverlayToken = id.ToString("N"),
            }
        );
    }
}
