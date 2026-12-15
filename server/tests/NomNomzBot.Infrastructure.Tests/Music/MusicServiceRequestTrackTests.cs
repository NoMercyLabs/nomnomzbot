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

using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Integrations;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Notifications;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>
/// Proves <see cref="MusicService.RequestTrackAsync"/> — the !sr / song-request entry point every free-text
/// caller (the <c>!sr</c> builtin, the reward-pipeline <c>song_request</c> action, scripts) goes through. A
/// pasted track link must resolve to its exact track via the provider's authoritative lookup (GET
/// /tracks/{id}) — NOT the provider's text search, which cannot parse a URL and previously left every link
/// request answering "no tracks found". A plain search phrase still falls through to search. Both land in
/// the fair queue; a blocked track is refused either way.
/// </summary>
public sealed class MusicServiceRequestTrackTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192a000-0000-7000-8000-000000007701");
    private const string TrackId = "4uLU6hMCjMI75M1A2tKUQC";

    private const string TrackJson = """
        {"id":"4uLU6hMCjMI75M1A2tKUQC","name":"Never Gonna Give You Up",
         "uri":"spotify:track:4uLU6hMCjMI75M1A2tKUQC","duration_ms":213573,
         "artists":[{"name":"Rick Astley"}],
         "album":{"name":"Whenever You Need Somebody","images":[]}}
        """;

    private const string SearchJson = """
        {"tracks":{"items":[{"name":"Song Q","uri":"spotify:track:q1","duration_ms":200000,"artists":[{"name":"Artist"}],"album":{"name":"Album","images":[]}}]}}
        """;

    private const string EmptySearchJson = """{"tracks":{"items":[]}}""";

    [Fact]
    public async Task A_pasted_track_link_resolves_via_the_tracks_endpoint_not_search()
    {
        (MusicService sut, RecordingHttpHandler handler, _) = Build();
        handler.RespondWhen(
            r =>
                r.RequestUri!.AbsolutePath.EndsWith($"/tracks/{TrackId}", StringComparison.Ordinal),
            HttpStatusCode.OK,
            TrackJson
        );
        // If the service ever falls through to search for a link, this 500 would fail the request —
        // proving the resolve path is what actually served it, not search.
        handler.RespondWhen(
            r => r.RequestUri!.AbsolutePath.EndsWith("/search", StringComparison.Ordinal),
            HttpStatusCode.InternalServerError,
            "{}"
        );
        // The queue was empty, so admission pushes the resolved track straight to the provider — the
        // push must succeed for the request as a whole to succeed (S002: a failed push is a failed
        // request, not a silently-ignored one).
        handler.RespondWhen(
            r =>
                r.Method == HttpMethod.Post
                && r.RequestUri!.AbsolutePath.EndsWith(
                    "/me/player/queue",
                    StringComparison.Ordinal
                ),
            HttpStatusCode.NoContent
        );

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            $"https://open.spotify.com/track/{TrackId}",
            "viewer1"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Name.Should().Be("Never Gonna Give You Up");
        result.Value.Uri.Should().Be($"spotify:track:{TrackId}");
        (await sut.GetQueueAsync(ChannelId.ToString())).Queue.Should().ContainSingle();
    }

    [Fact]
    public async Task A_search_phrase_falls_through_to_search_and_still_queues()
    {
        (MusicService sut, RecordingHttpHandler handler, _) = Build();
        // No /tracks/{id} responder registered — a resolve attempt on this non-link input must not even
        // reach the API (ExtractId fails closed on multi-word text), so only /search needs to answer.
        handler.RespondWhen(
            r => r.RequestUri!.AbsolutePath.EndsWith("/search", StringComparison.Ordinal),
            HttpStatusCode.OK,
            SearchJson
        );
        // The queue was empty, so admission pushes the resolved track straight to the provider (S002).
        handler.RespondWhen(
            r =>
                r.Method == HttpMethod.Post
                && r.RequestUri!.AbsolutePath.EndsWith(
                    "/me/player/queue",
                    StringComparison.Ordinal
                ),
            HttpStatusCode.NoContent
        );

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "song q please",
            "viewer1"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Name.Should().Be("Song Q");
        handler
            .RequestUrls.Should()
            .Contain(url => url.Contains("/search", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_unresolvable_link_and_an_empty_search_both_report_NOT_FOUND()
    {
        (MusicService sut, RecordingHttpHandler handler, _) = Build();
        handler.RespondWhen(
            r =>
                r.RequestUri!.AbsolutePath.EndsWith($"/tracks/{TrackId}", StringComparison.Ordinal),
            HttpStatusCode.NotFound,
            "{}"
        );
        handler.RespondWhen(
            r => r.RequestUri!.AbsolutePath.EndsWith("/search", StringComparison.Ordinal),
            HttpStatusCode.OK,
            EmptySearchJson
        );

        Result<MusicTrack> linkResult = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            $"https://open.spotify.com/track/{TrackId}",
            "viewer1"
        );
        Result<MusicTrack> queryResult = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "totally unknown song",
            "viewer1"
        );

        linkResult.ErrorCode.Should().Be("NOT_FOUND");
        queryResult.ErrorCode.Should().Be("NOT_FOUND");
        (await sut.GetQueueAsync(ChannelId.ToString())).Queue.Should().BeEmpty();
    }

    [Fact]
    public async Task A_blocked_track_requested_by_link_is_still_refused_before_queueing()
    {
        (MusicService sut, RecordingHttpHandler handler, BlockedTrackService blocks) = Build();
        handler.RespondWhen(
            r =>
                r.RequestUri!.AbsolutePath.EndsWith($"/tracks/{TrackId}", StringComparison.Ordinal),
            HttpStatusCode.OK,
            TrackJson
        );
        await blocks.BlockAsync(
            ChannelId,
            new("spotify", $"spotify:track:{TrackId}", "Never Gonna Give You Up")
        );

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            $"https://open.spotify.com/track/{TrackId}",
            "viewer1"
        );

        result.ErrorCode.Should().Be("TRACK_BLOCKED");
        (await sut.GetQueueAsync(ChannelId.ToString())).Queue.Should().BeEmpty();
    }

    [Fact]
    public async Task A_title_with_a_blocked_word_is_refused_with_the_rule_and_nothing_is_queued()
    {
        (MusicService sut, RecordingHttpHandler handler, _) = Build(
            titleBlocklistJson: """["never gonna", "[live]"]"""
        );
        handler.RespondWhen(
            r =>
                r.RequestUri!.AbsolutePath.EndsWith($"/tracks/{TrackId}", StringComparison.Ordinal),
            HttpStatusCode.OK,
            TrackJson
        );

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            $"https://open.spotify.com/track/{TrackId}",
            "viewer1"
        );

        result.ErrorCode.Should().Be("TITLE_BLOCKED");
        result
            .ErrorData.Should()
            .BeOfType<MusicRequestRefusal>()
            .Which.TitleRule.Should()
            .Be("never gonna");
        (await sut.GetQueueAsync(ChannelId.ToString())).Queue.Should().BeEmpty();
        handler
            .RequestUrls.Should()
            .NotContain(url => url.Contains("/me/player/queue", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_empty_title_blocklist_filters_nothing()
    {
        (MusicService sut, RecordingHttpHandler handler, _) = Build(titleBlocklistJson: "[]");
        handler.RespondWhen(
            r =>
                r.RequestUri!.AbsolutePath.EndsWith($"/tracks/{TrackId}", StringComparison.Ordinal),
            HttpStatusCode.OK,
            TrackJson
        );
        handler.RespondWhen(
            r =>
                r.Method == HttpMethod.Post
                && r.RequestUri!.AbsolutePath.EndsWith(
                    "/me/player/queue",
                    StringComparison.Ordinal
                ),
            HttpStatusCode.NoContent
        );

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            $"https://open.spotify.com/track/{TrackId}",
            "viewer1"
        );

        result.IsSuccess.Should().BeTrue();
        (await sut.GetQueueAsync(ChannelId.ToString())).Queue.Should().ContainSingle();
    }

    [Fact]
    public async Task A_link_to_a_track_that_cannot_play_in_the_streamers_country_is_refused_before_queueing()
    {
        (MusicService sut, RecordingHttpHandler handler, _) = Build();
        handler.RespondWhen(
            r =>
                r.RequestUri!.AbsolutePath.EndsWith($"/tracks/{TrackId}", StringComparison.Ordinal),
            HttpStatusCode.OK,
            TrackJson.Replace(
                "\"duration_ms\":213573",
                "\"duration_ms\":213573,\"is_playable\":false"
            )
        );

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            $"https://open.spotify.com/track/{TrackId}",
            "viewer1"
        );

        result.ErrorCode.Should().Be("TRACK_UNAVAILABLE");
        result.ErrorMessage.Should().Contain("can't play in the streamer's country");
        (await sut.GetQueueAsync(ChannelId.ToString())).Queue.Should().BeEmpty();
        handler
            .RequestUrls.Should()
            .NotContain(
                url => url.Contains("/me/player/queue", StringComparison.Ordinal),
                "Spotify would take it and then skip it"
            );
    }

    [Fact]
    public async Task A_search_only_looks_in_the_streamers_country()
    {
        (MusicService sut, RecordingHttpHandler handler, _) = Build();
        handler.RespondWhen(
            r => r.RequestUri!.AbsolutePath.EndsWith("/search", StringComparison.Ordinal),
            HttpStatusCode.OK,
            EmptySearchJson
        );

        await sut.RequestTrackAsync(ChannelId.ToString(), "song q please", "viewer1");

        handler
            .RequestUrls.Should()
            .ContainSingle(url =>
                url.Contains("/search", StringComparison.Ordinal)
                && url.Contains("market=from_token", StringComparison.Ordinal)
            );
    }

    [Fact]
    public async Task A_missing_scope_failure_is_never_worded_as_nothing_matched_and_names_the_real_cause()
    {
        // The channel's Spotify connection is never seeded (FakeIntegrationTokenVault has no entry for
        // it) — GetTokenAsync resolves to null on every call, exactly like a broken/disconnected
        // integration in production. Neither /search nor /tracks/{id} gets a responder: if the service
        // still tried to reach the API despite having no token, the RecordingHttpHandler's unrouted 404
        // would surface as a different (still-wrong) failure, proving the assertion below is exercising
        // the real "not connected" path.
        RecordingCapturingLogger<MusicService> logger = new();
        (MusicService sut, _, _) = Build(seedSpotifyConnection: false, logger: logger);

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "tweekaz - summer of 69",
            "viewer1"
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("MISSING_SCOPE");
        result
            .ErrorMessage.Should()
            .NotContain(
                "matched",
                "a missing/dead connection must never be phrased as a search that ran and found nothing"
            );
        result.ErrorMessage.Should().NotContain("No tracks found");
        result.ErrorMessage.Should().Contain("reconnected");
        logger
            .Entries.Should()
            .Contain(e =>
                e.Level == LogLevel.Warning && e.Message.Contains("tweekaz - summer of 69")
            );
    }

    [Fact]
    public async Task A_provider_outage_is_never_worded_as_nothing_matched_and_names_the_real_cause()
    {
        (MusicService sut, RecordingHttpHandler handler, _) = Build(seedSpotifyConnection: true);
        // The connection IS live (a token is on file) but Spotify itself is erroring — a live-service
        // failure, not a missing/expired credential. /search answers 503 for both the resolve attempt
        // (garbage, so no /tracks call is even made) and the fallback search.
        handler.RespondWhen(
            r => r.RequestUri!.AbsolutePath.EndsWith("/search", StringComparison.Ordinal),
            HttpStatusCode.ServiceUnavailable,
            "{}"
        );

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "tweekaz - summer of 69",
            "viewer1"
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("PROVIDER_UNAVAILABLE");
        result.ErrorMessage.Should().NotContain("matched");
        result.ErrorMessage.Should().NotContain("No tracks found");
    }

    [Fact]
    public async Task A_genuinely_empty_successful_search_still_reports_NOT_FOUND()
    {
        // The honest case must keep working: a live, connected provider that legitimately has no hits
        // still answers NOT_FOUND — the fix must not turn every miss into a false "provider is down".
        (MusicService sut, RecordingHttpHandler handler, _) = Build(seedSpotifyConnection: true);
        handler.RespondWhen(
            r => r.RequestUri!.AbsolutePath.EndsWith("/search", StringComparison.Ordinal),
            HttpStatusCode.OK,
            EmptySearchJson
        );

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "totally unknown song",
            "viewer1"
        );

        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task A_search_asks_Spotify_for_ten_candidates_not_one()
    {
        (MusicService sut, RecordingHttpHandler handler, _) = Build();
        handler.RespondWhen(
            r => r.RequestUri!.AbsolutePath.EndsWith("/search", StringComparison.Ordinal),
            HttpStatusCode.OK,
            EmptySearchJson
        );

        await sut.RequestTrackAsync(ChannelId.ToString(), "summer of 69", "viewer1");

        handler
            .RequestUrls.Should()
            .ContainSingle(url =>
                url.Contains("/search", StringComparison.Ordinal)
                && url.Contains("limit=10", StringComparison.Ordinal)
            );
    }

    [Fact]
    public async Task A_karaoke_or_cover_on_top_is_passed_over_for_the_real_song_below_it()
    {
        (MusicService sut, RecordingHttpHandler handler, _) = Build();
        RespondWithHits(
            handler,
            ("k1", "Summer of 69 (Karaoke Version)", "Karaoke Stars", "Sing Along Hits"),
            ("c1", "Summer of '69 - Cover", "Tribute Kids", "Covers"),
            ("r1", "Summer of '69", "Bryan Adams", "Reckless")
        );

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "summer of 69",
            "viewer1"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Uri.Should().Be("spotify:track:r1");
        (await sut.GetQueueAsync(ChannelId.ToString()))
            .Queue.Should()
            .ContainSingle()
            .Which.TrackName.Should()
            .Be("Summer of '69");
    }

    [Fact]
    public async Task An_artist_dash_title_request_picks_the_hit_by_that_artist()
    {
        (MusicService sut, RecordingHttpHandler handler, _) = Build();
        RespondWithHits(
            handler,
            ("w1", "Wonderwall", "Ryan Adams", "Gold"),
            ("w2", "Wonderwall", "Oasis", "(What's the Story) Morning Glory?")
        );

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "oasis - wonderwall",
            "viewer1"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Uri.Should().Be("spotify:track:w2");
    }

    [Fact]
    public async Task A_glued_artist_word_picks_the_song_not_an_unrelated_world_cup_hit()
    {
        (MusicService sut, RecordingHttpHandler handler, _) = Build();
        RespondWithHits(
            handler,
            (
                "1PCvKFPWnTXAe2oaReVUcr",
                "We Are One (Ole Ola) [The Official 2014 FIFA World Cup Song]",
                "Pitbull",
                "One Love, One Rhythm"
            ),
            ("x2", "In The Sky", "Some Band", "Clouds"),
            ("3WKYPmiPpJas9j5Aari5iK", "Love In The Sky", "The Weeknd", "Beauty Behind the Madness")
        );

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "love in the sky theweeknd",
            "viewer1"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Uri.Should().Be("spotify:track:3WKYPmiPpJas9j5Aari5iK");
    }

    [Fact]
    public async Task A_title_plus_glued_artist_beats_a_same_word_title_by_someone_else()
    {
        (MusicService sut, RecordingHttpHandler handler, _) = Build();
        RespondWithHits(
            handler,
            ("g1", "Professional Griefers", "Deadmau5", "Album Title Goes Here"),
            ("5ZicFGBDAi9J2YCVesboUp", "Professional", "The Weeknd", "Hurry Up Tomorrow")
        );

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "professional theweeknd",
            "viewer1"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Uri.Should().Be("spotify:track:5ZicFGBDAi9J2YCVesboUp");
    }

    [Fact]
    public async Task A_title_dash_artist_request_queues_the_song_asked_for_not_the_artists_first_hit()
    {
        // The live miss of 2026-10-27: "barbie girl cover - Alex Terrible" queued "Doom Slayer" because it is
        // by the named artist and Spotify listed it first.
        (MusicService sut, RecordingHttpHandler handler, _) = Build();
        RespondWithHits(
            handler,
            ("doom", "Doom Slayer", "Alex Terrible", "Doom Covers"),
            ("barbie", "Barbie Girl (cover)", "Cover Band", "Covers")
        );

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "barbie girl cover - Alex Terrible",
            "resident_meeper"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Uri.Should().Be("spotify:track:barbie");
        (await sut.GetQueueAsync(ChannelId.ToString()))
            .Queue.Should()
            .ContainSingle()
            .Which.TrackName.Should()
            .Be("Barbie Girl (cover)");
    }

    [Fact]
    public async Task A_request_no_hit_matches_queues_nothing_and_names_the_closest_song()
    {
        (MusicService sut, RecordingHttpHandler handler, _) = Build();
        RespondWithHits(
            handler,
            ("doom", "Doom Slayer", "Alex Terrible", "Doom Covers"),
            ("doll", "Barbie Doll", "Toy Band", "Toys")
        );

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "barbie girl cover - Alex Terrible",
            "resident_meeper"
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
        MusicRequestRefusal closest = result
            .ErrorData.Should()
            .BeOfType<MusicRequestRefusal>()
            .Subject;
        closest.TrackName.Should().Be("Barbie Doll");
        closest.Artist.Should().Be("Toy Band");
        (await sut.GetQueueAsync(ChannelId.ToString())).Queue.Should().BeEmpty();
        handler
            .RequestUrls.Should()
            .NotContain(url => url.Contains("/me/player/queue", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_request_whose_first_page_misses_is_searched_by_each_half_and_then_matches()
    {
        (MusicService sut, RecordingHttpHandler handler, _) = Build();
        const string doomOnly =
            """{"tracks":{"items":[{"id":"doom","name":"Doom Slayer","uri":"spotify:track:doom","duration_ms":200000,"artists":[{"name":"Alex Terrible"}],"album":{"name":"Doom","images":[]}}]}}""";
        // The whole phrase and the artist half only ever find the artist's own song; the title half finds the cover.
        handler.RespondWhen(
            r => SearchFor(r, "barbie%20girl%20cover"),
            HttpStatusCode.OK,
            """{"tracks":{"items":[{"id":"barbie","name":"Barbie Girl (cover)","uri":"spotify:track:barbie","duration_ms":200000,"artists":[{"name":"Cover Band"}],"album":{"name":"Covers","images":[]}}]}}"""
        );
        handler.RespondWhen(r => SearchFor(r, "Alex%20Terrible"), HttpStatusCode.OK, doomOnly);
        handler.RespondWhen(
            r => SearchFor(r, "barbie%20girl%20cover%20-%20Alex%20Terrible"),
            HttpStatusCode.OK,
            doomOnly
        );
        handler.RespondWhen(
            r =>
                r.Method == HttpMethod.Post
                && r.RequestUri!.AbsolutePath.EndsWith(
                    "/me/player/queue",
                    StringComparison.Ordinal
                ),
            HttpStatusCode.NoContent
        );

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "barbie girl cover - Alex Terrible",
            "resident_meeper"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Uri.Should().Be("spotify:track:barbie");
    }

    [Fact]
    public async Task A_song_only_the_exact_title_and_artist_search_finds_is_queued_from_artist_first_text()
    {
        // The live miss of 2026-11-08: Spotify's plain search never lists this song, in any wording.
        (MusicService sut, RecordingHttpHandler handler, _) = Build();
        const string wrongSong =
            """{"tracks":{"items":[{"id":"electric","name":"Electric City","uri":"spotify:track:electric","duration_ms":200000,"artists":[{"name":"Hidde van Wee"}],"album":{"name":"Single","images":[]}}]}}""";
        handler.RespondWhen(
            r =>
                SearchFor(
                    r,
                    "track%3A%22Syncopated%20City%22%20artist%3A%22London%20Elektricity%22"
                ),
            HttpStatusCode.OK,
            """{"tracks":{"items":[{"id":"sync","name":"Syncopated City","uri":"spotify:track:sync","duration_ms":200000,"artists":[{"name":"London Elektricity"}],"album":{"name":"Billion Dollar Gravy","images":[]}}]}}"""
        );
        handler.RespondWhen(
            r => r.RequestUri!.AbsolutePath.EndsWith("/search", StringComparison.Ordinal),
            HttpStatusCode.OK,
            wrongSong
        );
        handler.RespondWhen(
            r =>
                r.Method == HttpMethod.Post
                && r.RequestUri!.AbsolutePath.EndsWith(
                    "/me/player/queue",
                    StringComparison.Ordinal
                ),
            HttpStatusCode.NoContent
        );

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "London Elektricity - Syncopated City",
            "Bamo16"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Uri.Should().Be("spotify:track:sync");
        (await sut.GetQueueAsync(ChannelId.ToString()))
            .Queue.Should()
            .ContainSingle()
            .Which.TrackName.Should()
            .Be("Syncopated City");
    }

    private static bool SearchFor(HttpRequestMessage request, string escapedQuery) =>
        request.RequestUri!.AbsolutePath.EndsWith("/search", StringComparison.Ordinal)
        && request.RequestUri.Query.Contains($"q={escapedQuery}&", StringComparison.Ordinal);

    private static void RespondWithHits(
        RecordingHttpHandler handler,
        params (string Id, string Name, string Artist, string Album)[] hits
    )
    {
        string items = string.Join(
            ",",
            hits.Select(h =>
                $$$"""{"id":"{{{h.Id}}}","name":"{{{h.Name}}}","uri":"spotify:track:{{{h.Id}}}","duration_ms":200000,"artists":[{"name":"{{{h.Artist}}}"}],"album":{"name":"{{{h.Album}}}","images":[]}}"""
            )
        );
        handler.RespondWhen(
            r => r.RequestUri!.AbsolutePath.EndsWith("/search", StringComparison.Ordinal),
            HttpStatusCode.OK,
            $$$"""{"tracks":{"items":[{{{items}}}]}}"""
        );
        handler.RespondWhen(
            r =>
                r.Method == HttpMethod.Post
                && r.RequestUri!.AbsolutePath.EndsWith(
                    "/me/player/queue",
                    StringComparison.Ordinal
                ),
            HttpStatusCode.NoContent
        );
    }

    // ─── Harness ──────────────────────────────────────────────────────────────

    /// <summary>Records every warning/error the SUT logs — proves a provider failure is surfaced to the
    /// operator, not just swallowed into a chat message.</summary>
    private sealed class RecordingCapturingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        IDisposable? ILogger.BeginScope<TState>(TState state) => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Entries.Add((logLevel, formatter(state, exception)));
    }

    private static (
        MusicService Sut,
        RecordingHttpHandler Handler,
        BlockedTrackService Blocks
    ) Build(
        bool seedSpotifyConnection = true,
        ILogger<MusicService>? logger = null,
        string? titleBlocklistJson = null
    )
    {
        MusicTestDbContext db = MusicTestDbContext.New();
        db.Services.Add(
            new()
            {
                Id = Guid.NewGuid().ToString(),
                Name = "spotify",
                BroadcasterId = ChannelId,
                Enabled = true,
                AccessToken = "test-access-token",
            }
        );
        if (titleBlocklistJson is not null)
            db.Configurations.Add(
                new()
                {
                    BroadcasterId = ChannelId,
                    Key = SongTitleBlocklistSetting.Key,
                    Value = titleBlocklistJson,
                }
            );
        db.SaveChanges();

        FakeIntegrationTokenVault vault = new(db);
        if (seedSpotifyConnection)
            vault.SeedConnectedSpotify(ChannelId);

        RecordingHttpHandler handler = new();
        SpotifyMusicProvider spotify = new(
            db,
            vault,
            new InMemoryIntegrationCapabilityStore(),
            new LastActiveSpotifyDeviceTracker(),
            new SpotifyRateLimitCooldowns(new NullActionRequiredChangeNotifier()),
            new SingleHandlerClientFactory(handler),
            TimeProvider.System,
            NullLogger<SpotifyMusicProvider>.Instance,
            NullSystemCredentialsProvider.Instance,
            new ConnectionRefreshGate(),
            new NullChannelCredentialsResolver(NullSystemCredentialsProvider.Instance),
            new OutboundSanctionAccessor()
        );

        RecordingEventBus bus = new();
        BlockedTrackService blocks = new(db);
        MusicService sut = new(
            [spotify],
            db,
            bus,
            blocks,
            DirectorRig.NewStore(out SongRequestQueueStore directorStore),
            new NoOpSongRequestQueuePersistence(),
            logger ?? NullLogger<MusicService>.Instance,
            new InMemoryIntegrationCapabilityStore(),
            PermissiveMusicConfigService.Instance,
            Substitute.For<ICurrencyAccountService>(),
            new NowPlayingCache(),
            new OutboundSanctionAccessor(),
            Substitute.For<IUserIdentityService>(),
            Substitute.For<IForeignLinkTitleLookup>(),
            DirectorRig.Of(directorStore).Registry,
            DirectorRig.Of(directorStore).Registry
        );
        return (sut, handler, blocks);
    }
}
