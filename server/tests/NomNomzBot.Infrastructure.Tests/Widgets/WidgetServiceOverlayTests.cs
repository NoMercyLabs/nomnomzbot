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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Content.Widgets;
using NomNomzBot.Infrastructure.Widgets;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// Behavior tests for the PUBLIC overlay reads (manifest + bundle). They prove that only enabled, successfully-built
/// widgets are exposed to a browser source; that the trust tier is derived (fail-closed) from the widget's source;
/// and that the served bundle is the widget's active compiled content — all resolved by overlay token with the
/// tenant query filter bypassed (the caller is anonymous), on real SQLite.
/// </summary>
public sealed class WidgetServiceOverlayTests
{
    private static readonly FakeTimeProvider Clock = new(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));
    private static readonly IConfiguration EmptyConfig = new ConfigurationBuilder().Build();

    private static WidgetService NewService(
        WidgetTestDbContext db,
        IWidgetBuildService build,
        IMusicService? musicService = null,
        IScriptStorageService? scriptStorage = null,
        IPlaybackStateReader? playbackState = null
    ) =>
        new(
            db,
            EmptyConfig,
            Substitute.For<IEventBus>(),
            build,
            new WidgetSettingsSchemaProvider(),
            Clock,
            musicService ?? Substitute.For<IMusicService>(),
            scriptStorage ?? Substitute.For<IScriptStorageService>(),
            new PipelineStepReferenceScanner(db),
            Substitute.For<IOverlayPresenceRegistry>(),
            playbackState ?? Substitute.For<IPlaybackStateReader>()
        );

    private static IWidgetBuildService BuildReturning(string bundle, string hash)
    {
        IWidgetBuildService build = Substitute.For<IWidgetBuildService>();
        build
            .BuildAsync(Arg.Any<WidgetBuildInput>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new WidgetBuildOutput(bundle, hash, "")));
        return build;
    }

    private static async Task SeedChannelAsync(WidgetSqliteTestDatabase database, Guid channelId)
    {
        await using WidgetTestDbContext db = database.NewContext();
        db.Channels.Add(
            new()
            {
                Id = channelId,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = "12345",
                Name = "teststreamer",
                NameNormalized = "teststreamer",
                OverlayToken = "tok",
            }
        );
        await db.SaveChangesAsync();
    }

    private static async Task SeedWidgetAsync(
        WidgetSqliteTestDatabase database,
        Guid channelId,
        Guid widgetId,
        string framework = "vanilla",
        string source = "custom",
        bool enabled = true
    )
    {
        await using WidgetTestDbContext db = database.NewContext();
        db.Widgets.Add(
            new()
            {
                Id = widgetId,
                BroadcasterId = channelId,
                Name = "Alerts",
                Framework = framework,
                Source = source,
                IsEnabled = enabled,
                Settings = new() { ["accent"] = "#fff" },
                EventSubscriptions = ["follow"],
            }
        );
        await db.SaveChangesAsync();
    }

    /// <summary>Compiles the widget once so it has an active, successfully-built version.</summary>
    private static async Task ActivateAsync(
        WidgetSqliteTestDatabase database,
        Guid channelId,
        Guid widgetId,
        string bundle = "BUNDLE",
        string hash = "hash123"
    )
    {
        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, BuildReturning(bundle, hash));
        Result<WidgetVersionDetail> result = await service.CompileAsync(
            channelId.ToString(),
            widgetId.ToString(),
            new() { SourceCode = "src" }
        );
        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.BuildStatus.Should().Be("success");
    }

    [Fact]
    public async Task Manifest_lists_an_enabled_widget_with_a_successful_active_version()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid widget = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedWidgetAsync(database, channel, widget);
        await ActivateAsync(database, channel, widget);

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, BuildReturning("x", "y"));
        Result<OverlayManifest> result = await service.GetOverlayManifestAsync("tok");

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.ChannelId.Should().Be(channel);
        result.Value.CspNonce.Should().NotBeNullOrWhiteSpace();
        result.Value.Widgets.Should().HaveCount(1);

        OverlayWidgetEntry entry = result.Value.Widgets[0];
        entry.WidgetId.Should().Be(widget);
        entry.Name.Should().Be("Alerts");
        entry.Framework.Should().Be("vanilla");
        entry.ContentHash.Should().Be("hash123");
        entry.TrustTier.Should().Be("unverified"); // Source=custom, fail-closed
        entry
            .BundleUrl.Should()
            .Contain(widget.ToString())
            .And.Contain("token=tok")
            .And.Contain("v=hash123");
        entry.EventSubscriptions.Should().Contain("follow");
        entry.Settings.Should().ContainKey("accent");
    }

    [Fact]
    public async Task Manifest_carries_the_gallery_key_of_a_widget_made_from_a_gallery_item()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid fromGallery = Guid.CreateVersion7();
        Guid plain = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedWidgetAsync(database, channel, fromGallery);
        await SeedWidgetAsync(database, channel, plain);
        await using (WidgetTestDbContext seed = database.NewContext())
        {
            WidgetGalleryItem item = new() { Name = "Audio", NaturalKey = "audio" };
            seed.WidgetGalleryItems.Add(item);
            Widget widget = await seed
                .Widgets.IgnoreQueryFilters()
                .SingleAsync(w => w.Id == fromGallery);
            widget.GalleryItemId = item.Id;
            await seed.SaveChangesAsync();
        }
        await ActivateAsync(database, channel, fromGallery);
        await ActivateAsync(database, channel, plain);

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, BuildReturning("x", "y"));
        Result<OverlayManifest> result = await service.GetOverlayManifestAsync("tok");

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Widgets.Single(w => w.WidgetId == fromGallery).GalleryKey.Should().Be("audio");
        result.Value.Widgets.Single(w => w.WidgetId == plain).GalleryKey.Should().BeNull();
    }

    [Fact]
    public async Task Script_storage_value_resolves_the_channel_by_overlay_token_and_reads_the_key()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);

        IScriptStorageService storage = Substitute.For<IScriptStorageService>();
        storage
            .GetAsync(channel, "feather:holder", Arg.Any<CancellationToken>())
            .Returns("CoffeeThenCode");

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, BuildReturning("x", "y"), scriptStorage: storage);
        Result<string?> result = await service.GetScriptStorageValueAsync("tok", "feather:holder");

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Should().Be("CoffeeThenCode");
    }

    [Fact]
    public async Task Script_storage_value_fails_for_an_unknown_overlay_token()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, BuildReturning("x", "y"));
        Result<string?> result = await service.GetScriptStorageValueAsync(
            "not-a-real-token",
            "feather:holder"
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task Manifest_excludes_a_widget_that_has_never_compiled()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid widget = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedWidgetAsync(database, channel, widget); // no ActivateAsync -> ActiveVersionId null

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, BuildReturning("x", "y"));
        Result<OverlayManifest> result = await service.GetOverlayManifestAsync("tok");

        result.IsSuccess.Should().BeTrue();
        result.Value.Widgets.Should().BeEmpty();
    }

    [Fact]
    public async Task Manifest_excludes_a_disabled_widget()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid widget = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedWidgetAsync(database, channel, widget);
        await ActivateAsync(database, channel, widget);

        // Disable it after it has a live version.
        await using (WidgetTestDbContext db = database.NewContext())
        {
            Widget w = await db.Widgets.SingleAsync(x => x.Id == widget);
            w.IsEnabled = false;
            await db.SaveChangesAsync();
        }

        await using WidgetTestDbContext read = database.NewContext();
        WidgetService service = NewService(read, BuildReturning("x", "y"));
        Result<OverlayManifest> result = await service.GetOverlayManifestAsync("tok");

        result.IsSuccess.Should().BeTrue();
        result.Value.Widgets.Should().BeEmpty();
    }

    /// <summary>Audit S-OVERLAY-1: a widget's OWN overlay token must expose only that widget's manifest
    /// entry — the actual leak this slice closes was one widget's token unlocking the whole channel.</summary>
    [Fact]
    public async Task Manifest_via_a_widgets_own_token_contains_only_that_widget()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid widgetA = Guid.CreateVersion7();
        Guid widgetB = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedWidgetAsync(database, channel, widgetA);
        await SeedWidgetAsync(database, channel, widgetB);
        await ActivateAsync(database, channel, widgetA, bundle: "A", hash: "hashA");
        await ActivateAsync(database, channel, widgetB, bundle: "B", hash: "hashB");

        string widgetAToken;
        await using (WidgetTestDbContext db = database.NewContext())
            widgetAToken = (await db.Widgets.SingleAsync(w => w.Id == widgetA)).OverlayToken;

        await using WidgetTestDbContext read = database.NewContext();
        WidgetService service = NewService(read, BuildReturning("x", "y"));
        Result<OverlayManifest> result = await service.GetOverlayManifestAsync(widgetAToken);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Widgets.Should().ContainSingle().Which.WidgetId.Should().Be(widgetA);
    }

    /// <summary>The channel-wide token remains the "see everything" case — proves the fix did not
    /// accidentally narrow it too.</summary>
    [Fact]
    public async Task Manifest_via_the_channel_wide_token_contains_every_eligible_widget()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid widgetA = Guid.CreateVersion7();
        Guid widgetB = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedWidgetAsync(database, channel, widgetA);
        await SeedWidgetAsync(database, channel, widgetB);
        await ActivateAsync(database, channel, widgetA, bundle: "A", hash: "hashA");
        await ActivateAsync(database, channel, widgetB, bundle: "B", hash: "hashB");

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, BuildReturning("x", "y"));
        Result<OverlayManifest> result = await service.GetOverlayManifestAsync("tok");

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Widgets.Select(w => w.WidgetId).Should().BeEquivalentTo([widgetA, widgetB]);
    }

    /// <summary>A widget-scoped token may only ever fetch its OWN bundle, not a sibling widget's — the same
    /// confinement the manifest gets, enforced independently on the bundle route.</summary>
    [Fact]
    public async Task Bundle_via_a_widgets_own_token_fails_for_a_sibling_widget()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid widgetA = Guid.CreateVersion7();
        Guid widgetB = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedWidgetAsync(database, channel, widgetA);
        await SeedWidgetAsync(database, channel, widgetB);
        await ActivateAsync(database, channel, widgetA, bundle: "A", hash: "hashA");
        await ActivateAsync(database, channel, widgetB, bundle: "B", hash: "hashB");

        string widgetAToken;
        await using (WidgetTestDbContext db = database.NewContext())
            widgetAToken = (await db.Widgets.SingleAsync(w => w.Id == widgetA)).OverlayToken;

        await using WidgetTestDbContext read = database.NewContext();
        WidgetService service = NewService(read, BuildReturning("x", "y"));

        Result<OverlayBundle> ownBundle = await service.GetOverlayBundleAsync(
            widgetAToken,
            widgetA.ToString()
        );
        ownBundle.IsSuccess.Should().BeTrue(ownBundle.ErrorMessage);

        Result<OverlayBundle> siblingBundle = await service.GetOverlayBundleAsync(
            widgetAToken,
            widgetB.ToString()
        );
        siblingBundle.IsFailure.Should().BeTrue();
        siblingBundle.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task Manifest_fails_for_an_unknown_token()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        await SeedChannelAsync(database, Guid.CreateVersion7());

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, BuildReturning("x", "y"));
        Result<OverlayManifest> result = await service.GetOverlayManifestAsync("not-a-token");

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Theory]
    [InlineData("first_party", "first_party")]
    [InlineData("verified_gallery", "verified_community")]
    [InlineData("custom", "unverified")]
    public async Task Manifest_derives_trust_tier_from_source(string source, string expectedTier)
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid widget = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedWidgetAsync(database, channel, widget, source: source);
        await ActivateAsync(database, channel, widget);

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, BuildReturning("x", "y"));
        Result<OverlayManifest> result = await service.GetOverlayManifestAsync("tok");

        result.Value.Widgets.Should().ContainSingle().Which.TrustTier.Should().Be(expectedTier);
    }

    [Fact]
    public async Task Bundle_serves_the_active_compiled_content_and_framework()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid widget = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedWidgetAsync(database, channel, widget);
        await ActivateAsync(database, channel, widget, bundle: "<div>hi</div>", hash: "abc");

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, BuildReturning("x", "y"));
        Result<OverlayBundle> result = await service.GetOverlayBundleAsync(
            "tok",
            widget.ToString()
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Content.Should().Be("<div>hi</div>");
        result.Value.Framework.Should().Be("vanilla");
        result.Value.ContentHash.Should().Be("abc");
    }

    [Fact]
    public async Task Bundle_resolves_a_ulid_encoded_widget_id()
    {
        // The JSON API serializes owned ids as their 26-char ULID form, so a client building the bundle URL from an
        // API response passes a ULID — not the raw Guid. The route must decode it to the same widget, not 404.
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid widget = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedWidgetAsync(database, channel, widget);
        await ActivateAsync(database, channel, widget, bundle: "<div>hi</div>", hash: "abc");

        string ulidId = new Ulid(widget).ToString();
        ulidId.Should().HaveLength(26).And.NotBe(widget.ToString()); // genuinely the ULID form, not the Guid

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, BuildReturning("x", "y"));
        Result<OverlayBundle> result = await service.GetOverlayBundleAsync("tok", ulidId);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Content.Should().Be("<div>hi</div>");
        result.Value.Framework.Should().Be("vanilla");
        result.Value.ContentHash.Should().Be("abc");
    }

    [Fact]
    public async Task Bundle_fails_for_a_wrong_token_or_unknown_widget()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid widget = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedWidgetAsync(database, channel, widget);
        await ActivateAsync(database, channel, widget);

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, BuildReturning("x", "y"));

        Result<OverlayBundle> wrongToken = await service.GetOverlayBundleAsync(
            "nope",
            widget.ToString()
        );
        wrongToken.IsFailure.Should().BeTrue();
        wrongToken.ErrorCode.Should().Be("NOT_FOUND");

        Result<OverlayBundle> unknownWidget = await service.GetOverlayBundleAsync(
            "tok",
            Guid.NewGuid().ToString()
        );
        unknownWidget.IsFailure.Should().BeTrue();
        unknownWidget.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task Bundle_fails_when_the_widget_has_no_successful_active_version()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid widget = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedWidgetAsync(database, channel, widget); // never compiled -> no active version

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, BuildReturning("x", "y"));
        Result<OverlayBundle> result = await service.GetOverlayBundleAsync(
            "tok",
            widget.ToString()
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task Spotify_playback_token_resolves_the_overlay_tokens_channel_and_delegates_to_music_service()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);

        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetEmbeddedPlaybackTokenAsync(channel.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Success("live-access-token"));

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, Substitute.For<IWidgetBuildService>(), music);

        Result<string> result = await service.GetSpotifyPlaybackTokenAsync("tok");

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("live-access-token");
    }

    [Fact]
    public async Task Spotify_playback_token_fails_NOT_FOUND_for_an_unknown_overlay_token()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, Substitute.For<IWidgetBuildService>());

        Result<string> result = await service.GetSpotifyPlaybackTokenAsync("nope");

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task Spotify_playback_token_surfaces_MISSING_SCOPE_from_the_music_service()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);

        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetEmbeddedPlaybackTokenAsync(channel.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<string>("missing scope", "MISSING_SCOPE"));

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, Substitute.For<IWidgetBuildService>(), music);

        Result<string> result = await service.GetSpotifyPlaybackTokenAsync("tok");

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("MISSING_SCOPE");
    }

    [Fact]
    public async Task Now_playing_snapshot_resolves_the_overlay_tokens_channel_and_delegates_to_music_service()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);

        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetNowPlayingAsync(channel.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                new NowPlaying(
                    "Song A",
                    "Artist A",
                    "Album A",
                    "https://example.com/art.png",
                    210_000,
                    45_000,
                    true,
                    80,
                    "viewer1",
                    "spotify",
                    "spotify:track:abc123"
                )
            );

        await using WidgetTestDbContext db = database.NewContext();
        IPlaybackStateReader state = Substitute.For<IPlaybackStateReader>();
        state.StateOf(channel).Returns(PlaybackState.Idle);
        state.LevelOf(channel).Returns(new PlaybackLevel(40, true));
        WidgetService service = NewService(
            db,
            Substitute.For<IWidgetBuildService>(),
            music,
            playbackState: state
        );

        Result<NowPlayingShapeDto?> result = await service.GetNowPlayingSnapshotAsync("tok");

        // S-PD-10: the seed read is the one shape (music.nowPlaying), same fields the live event carries;
        // the requester rides it (S-MUSIC-5b).
        result.IsSuccess.Should().BeTrue();
        result
            .Value.Should()
            .BeEquivalentTo(
                new NowPlayingShapeDto(
                    "spotify",
                    null,
                    "Song A",
                    ["Artist A"],
                    "https://example.com/art.png",
                    210_000,
                    45_000,
                    true,
                    "viewer1",
                    40,
                    true,
                    "idle"
                )
            );
    }

    /// <summary>The negative half of S-MUSIC-5b: a track the streamer started themselves — nothing in the
    /// fair queue claims it — must carry NO requester, not an empty string standing in for "unknown".</summary>
    [Fact]
    public async Task Now_playing_snapshot_carries_no_requester_for_a_track_nobody_requested()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);

        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetNowPlayingAsync(channel.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                new NowPlaying(
                    "Song A",
                    "Artist A",
                    "Album A",
                    "https://example.com/art.png",
                    210_000,
                    45_000,
                    true,
                    80,
                    null,
                    "spotify",
                    "spotify:track:abc123"
                )
            );

        await using WidgetTestDbContext db = database.NewContext();
        IPlaybackStateReader state = Substitute.For<IPlaybackStateReader>();
        state.StateOf(channel).Returns(PlaybackState.Idle);
        state.LevelOf(channel).Returns(new PlaybackLevel(40, true));
        WidgetService service = NewService(
            db,
            Substitute.For<IWidgetBuildService>(),
            music,
            playbackState: state
        );

        Result<NowPlayingShapeDto?> result = await service.GetNowPlayingSnapshotAsync("tok");

        result.IsSuccess.Should().BeTrue();
        result.Value!.RequestedBy.Should().BeNull();
    }

    [Fact]
    public async Task Now_playing_snapshot_is_null_but_still_a_success_when_nothing_is_playing()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);

        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetNowPlayingAsync(channel.ToString(), Arg.Any<CancellationToken>())
            .Returns((NowPlaying?)null);

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, Substitute.For<IWidgetBuildService>(), music);

        Result<NowPlayingShapeDto?> result = await service.GetNowPlayingSnapshotAsync("tok");

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeNull();
    }

    [Fact]
    public async Task Now_playing_snapshot_fails_NOT_FOUND_for_an_unknown_overlay_token()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, Substitute.For<IWidgetBuildService>());

        Result<NowPlayingShapeDto?> result = await service.GetNowPlayingSnapshotAsync("nope");

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task Queue_snapshot_resolves_the_overlay_tokens_channel_and_delegates_to_music_service()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);

        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(channel.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                new MusicQueue(
                    null,
                    [new("Song B", "Artist B", "https://example.com/b.png", 180_000, "viewer1")]
                )
            );

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, Substitute.For<IWidgetBuildService>(), music);

        Result<IReadOnlyList<MusicQueueItem>> result = await service.GetQueueSnapshotAsync("tok");

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainSingle();
        result.Value[0].TrackName.Should().Be("Song B");
    }

    /// <summary>The signed-in build read and the anonymous overlay read share one load, so they answer the same
    /// content, framework and hash for a widget, whatever its framework.</summary>
    [Theory]
    [InlineData("vanilla")]
    [InlineData("vue")]
    public async Task Build_read_answers_the_same_bundle_as_the_overlay_read(string framework)
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid widget = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedWidgetAsync(database, channel, widget, framework);
        await ActivateAsync(database, channel, widget, bundle: "<p>built</p>", hash: "h-42");

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, BuildReturning("x", "y"));

        Result<OverlayBundle> overlay = await service.GetOverlayBundleAsync(
            "tok",
            widget.ToString()
        );
        Result<OverlayBundle> build = await service.GetBuildAsync(
            channel.ToString(),
            widget.ToString()
        );

        build.IsSuccess.Should().BeTrue(build.ErrorMessage);
        build.Value.Should().Be(overlay.Value);
        build.Value.Should().Be(new OverlayBundle("<p>built</p>", framework, "h-42"));
    }

    [Fact]
    public async Task Build_read_of_a_widget_of_another_channel_is_not_found()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid otherChannel = Guid.CreateVersion7();
        Guid widget = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedWidgetAsync(database, channel, widget);
        await ActivateAsync(database, channel, widget);

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, BuildReturning("x", "y"));

        Result<OverlayBundle> result = await service.GetBuildAsync(
            otherChannel.ToString(),
            widget.ToString()
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task Build_read_never_carries_the_widgets_overlay_token()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid widget = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedWidgetAsync(database, channel, widget);
        await ActivateAsync(database, channel, widget);

        string widgetToken;
        await using (WidgetTestDbContext seeded = database.NewContext())
            widgetToken = (await seeded.Widgets.SingleAsync(w => w.Id == widget)).OverlayToken;

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, BuildReturning("x", "y"));

        Result<OverlayBundle> result = await service.GetBuildAsync(
            channel.ToString(),
            widget.ToString()
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        widgetToken.Should().NotBeNullOrEmpty();
        System.Text.Json.JsonSerializer.Serialize(result.Value).Should().NotContain(widgetToken);
        System.Text.Json.JsonSerializer.Serialize(result.Value).Should().NotContain("\"tok\"");
    }

    [Fact]
    public async Task Queue_snapshot_fails_NOT_FOUND_for_an_unknown_overlay_token()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db, Substitute.For<IWidgetBuildService>());

        Result<IReadOnlyList<MusicQueueItem>> result = await service.GetQueueSnapshotAsync("nope");

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
    }
}
