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
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands.Builtins;

/// <summary>
/// Proves <see cref="SongRequestBuiltin"/> answers each refusal reason with its own honest wording instead
/// of one blanket "could not add" — a genuinely-not-found query, a blocked track, and "no music provider
/// connected" are different problems and must read differently in chat. The no-provider case additionally
/// depends on WHO asked: only the broadcaster can authorize a Spotify/YouTube connection (dashboard OAuth),
/// so a viewer or mod is never told to do something only the broadcaster can do.
/// </summary>
public sealed class SongRequestBuiltinTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0192a000-0000-7000-8000-000000009901");

    [Fact]
    public async Task No_provider_connected_tells_the_broadcaster_to_connect_it_themselves()
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "No active music provider.",
                "SERVICE_UNAVAILABLE"
            )
        );

        Result<string> result = await sut.ExecuteAsync(Context("lofi beats", roleLevel: 40));

        result.Value.Should().Contain("connect Spotify or YouTube in the dashboard");
    }

    [Fact]
    public async Task No_provider_connected_tells_a_mod_to_flag_it_to_the_broadcaster_not_to_connect_it()
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "No active music provider.",
                "SERVICE_UNAVAILABLE"
            )
        );

        Result<string> result = await sut.ExecuteAsync(Context("lofi beats", roleLevel: 10));

        result
            .Value.Should()
            .Be(
                "Song requests aren't connected — let the broadcaster know to connect Spotify or YouTube in the dashboard."
            );
    }

    [Fact]
    public async Task No_provider_connected_gives_a_viewer_no_detail_the_command_just_reads_as_disabled()
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "No active music provider.",
                "SERVICE_UNAVAILABLE"
            )
        );

        Result<string> result = await sut.ExecuteAsync(Context("lofi beats", roleLevel: 0));

        result.Value.Should().Be("This command is currently disabled.");
        result.Value.Should().NotContain("Spotify");
        result.Value.Should().NotContain("YouTube");
        result.Value.Should().NotContain("broadcaster");
    }

    [Fact]
    public async Task A_blocked_track_carries_its_typed_reason_regardless_of_role()
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "\"Song Q\" is blocked in this channel.",
                "TRACK_BLOCKED",
                errorData: new MusicRequestRefusal("Song Q")
            )
        );

        Result<string> result = await sut.ExecuteAsync(Context("song q", roleLevel: 0));

        result.Value.Should().Be("\"Song Q\" is blocked in this channel.");
    }

    [Fact]
    public async Task A_refused_song_keeps_its_title_cover_and_link_for_the_chat()
    {
        MusicTrack found = new(
            "https://www.youtube.com/watch?v=u0aAMvvw_co",
            "Song Q",
            "Artist Q",
            Album: null,
            "https://i.ytimg.com/vi/u0aAMvvw_co/hqdefault.jpg",
            DurationMs: 200_000,
            "youtube"
        );
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "\"Song Q\" is not listed as music.",
                "TRACK_NOT_MUSIC",
                errorData: new MusicRequestRefusal("Song Q", Found: found)
            )
        );
        BuiltinCommandContext context = Context("song q", roleLevel: 0);

        await sut.ExecuteAsync(context);

        context
            .SongRequest.Should()
            .Be(
                new SongRequestOutcome(
                    Queued: false,
                    "TRACK_NOT_MUSIC",
                    "Song Q",
                    "Artist Q",
                    "youtube",
                    Position: null,
                    "https://www.youtube.com/watch?v=u0aAMvvw_co",
                    "https://i.ytimg.com/vi/u0aAMvvw_co/hqdefault.jpg"
                )
            );
    }

    [Fact]
    public async Task A_refusal_without_a_found_song_keeps_only_its_reason()
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "\"Song Q\" is blocked in this channel.",
                "TRACK_BLOCKED",
                errorData: new MusicRequestRefusal("Song Q")
            )
        );
        BuiltinCommandContext context = Context("song q", roleLevel: 0);

        await sut.ExecuteAsync(context);

        context
            .SongRequest.Should()
            .Be(new SongRequestOutcome(false, "TRACK_BLOCKED", null, null, null, null, null, null));
    }

    /// <summary>
    /// The regression this guards: a playlist/album/episode/show/artist link is never a search miss (the
    /// link genuinely exists), so it must never render as "No tracks found for '<url>'" — the honest
    /// UNSUPPORTED_CONTENT_TYPE message is carried through verbatim instead.
    /// </summary>
    [Fact]
    public async Task A_non_track_link_carries_its_own_reason_never_a_generic_not_found()
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "Song requests only take individual tracks — that link is a playlist, album, episode, "
                    + "show, or artist page. Paste a single track link, or just search by name instead.",
                "UNSUPPORTED_CONTENT_TYPE"
            )
        );

        Result<string> result = await sut.ExecuteAsync(
            Context("https://open.spotify.com/playlist/2uMzapo5sEhRnytZcbyxgV", roleLevel: 0)
        );

        result.Value.Should().Contain("only take individual tracks");
        result.Value.Should().NotContain("No tracks found");
    }

    [Fact]
    public async Task A_track_that_cannot_play_here_says_so_instead_of_blaming_the_music_service()
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "That track can't play in the streamer's country.",
                "TRACK_UNAVAILABLE"
            )
        );

        Result<string> result = await sut.ExecuteAsync(
            Context("https://open.spotify.com/track/4uUk0ii4JENtSSo75BtTHh", roleLevel: 0)
        );

        result.Value.Should().Contain("can't play in the streamer's country");
        result.Value.Should().NotContain("Couldn't reach");
    }

    [Theory]
    [InlineData("SOURCE_ROLE_REQUIRED", true)]
    [InlineData("TRACK_UNAVAILABLE", false)]
    public async Task Only_a_refusal_for_the_viewers_role_counts_as_refused(
        string code,
        bool refused
    )
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>("service text", code)
        );
        BuiltinCommandContext context = Context("song q", roleLevel: 0);

        await sut.ExecuteAsync(context);

        context.WasRefused.Should().Be(refused);
    }

    [Fact]
    public async Task A_duplicate_request_carries_the_reason_naming_who_already_has_it()
    {
        // The refusal is only useful if the viewer learns the track is already coming and who asked for
        // it — the generic "couldn't reach the music service" wording would be a lie here.
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "\"Song Q\" is already in the queue (requested by viewer1).",
                "DUPLICATE_TRACK",
                "viewer1",
                new MusicRequestRefusal("Song Q", "Artist", "viewer1")
            )
        );

        Result<string> result = await sut.ExecuteAsync(Context("song q", roleLevel: 0));

        // The reply names the track and the FIRST requester, both taken from the typed refusal data.
        result.Value.Should().Contain("Song Q").And.Contain("viewer1");
        ToneTemplateCatalog
            .Get(
                PersonalityTone.Informative,
                BuiltinResponseSlots.SongRequest.Key,
                BuiltinResponseSlots.SongRequest.Duplicate
            )
            .Select(t => t.Replace("{track.name}", "Song Q").Replace("{requested.by}", "viewer1"))
            .Should()
            .Contain(result.Value);
    }

    [Fact]
    public async Task A_track_that_is_playing_right_now_uses_the_already_playing_slot_not_the_queued_one()
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "\"Song Q\" is playing right now.",
                "DUPLICATE_TRACK",
                errorData: new MusicRequestRefusal("Song Q", "Artist", IsPlayingNow: true)
            )
        );

        Result<string> result = await sut.ExecuteAsync(Context("song q", roleLevel: 0));

        ToneTemplateCatalog
            .Get(
                PersonalityTone.Informative,
                BuiltinResponseSlots.SongRequest.Key,
                BuiltinResponseSlots.SongRequest.AlreadyPlaying
            )
            .Should()
            .Contain(result.Value);
    }

    [Fact]
    public async Task A_refusal_without_a_requester_never_says_requested_by_someone()
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "\"Song Q\" is already queued up.",
                "DUPLICATE_TRACK",
                errorData: new MusicRequestRefusal("Song Q", "Artist")
            )
        );

        Result<string> result = await sut.ExecuteAsync(Context("song q", roleLevel: 0));

        result.Value.Should().NotContain("someone").And.Contain("Song Q");
        ToneTemplateCatalog
            .Get(
                PersonalityTone.Informative,
                BuiltinResponseSlots.SongRequest.Key,
                BuiltinResponseSlots.SongRequest.InPlayer
            )
            .Select(t => t.Replace("{track.name}", "Song Q"))
            .Should()
            .Contain(result.Value);
    }

    [Theory]
    [InlineData(PersonalityTone.Informative)]
    [InlineData(PersonalityTone.Friendly)]
    [InlineData(PersonalityTone.Sassy)]
    [InlineData(PersonalityTone.Hype)]
    [InlineData(PersonalityTone.Chill)]
    public void Every_tone_has_an_in_player_reply_that_needs_no_requester(string tone)
    {
        IReadOnlyList<string> lines = ToneTemplateCatalog.Get(
            tone,
            BuiltinResponseSlots.SongRequest.Key,
            BuiltinResponseSlots.SongRequest.InPlayer
        );

        lines.Should().NotBeEmpty();
        lines.Should().OnlyContain(l => !l.Contains("{requested.by}") && !l.Contains("someone"));
        lines.Should().OnlyContain(l => l.Contains("{track.name}"));
    }

    [Fact]
    public async Task A_provider_outage_answers_from_its_slot_never_the_services_own_sentence()
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "upstream 503 detail 5531",
                "PROVIDER_UNAVAILABLE"
            )
        );

        Result<string> result = await sut.ExecuteAsync(Context("song q", roleLevel: 0));

        result
            .Value.Should()
            .Be(
                ToneTemplateCatalog.Get(
                    PersonalityTone.Informative,
                    BuiltinResponseSlots.SongRequest.Key,
                    BuiltinResponseSlots.SongRequest.ProviderUnavailable
                )[0]
            );
        result.Value.Should().NotContain("5531");
    }

    /// <summary>
    /// Live 2026-10-05: Spotify answered Retry-After 8284 s and chat said only "temporarily unavailable".
    /// A rate limit is its own refusal and tells the viewer how long to wait.
    /// </summary>
    [Fact]
    public async Task A_rate_limited_provider_tells_the_viewer_the_minutes_left_not_an_outage()
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "service sentence 8284",
                "PROVIDER_RATE_LIMITED",
                errorData: new MusicRequestRefusal(RetryMinutes: 139)
            )
        );

        Result<string> result = await sut.ExecuteAsync(Context("song q", roleLevel: 0));

        result.Value.Should().Contain("139");
        result.Value.Should().NotContain("temporarily unavailable");
        result.Value.Should().NotContain("8284");
    }

    [Fact]
    public async Task A_missing_operator_key_answers_from_its_own_slot_and_names_who_can_fix_it()
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "service sentence 7731",
                "PROVIDER_NOT_CONFIGURED"
            )
        );

        Result<string> result = await sut.ExecuteAsync(Context("song q", roleLevel: 0));

        result
            .Value.Should()
            .Be(
                "YouTube song requests are not set up on this bot yet. The bot owner must add a YouTube API key."
            );
        result
            .Value.Should()
            .Be(
                ToneTemplateCatalog.Get(
                    PersonalityTone.Informative,
                    BuiltinResponseSlots.SongRequest.Key,
                    BuiltinResponseSlots.SongRequest.NotConfigured
                )[0]
            );
        result.Value.Should().NotContain("reconnect");
    }

    [Fact]
    public async Task A_missing_music_permission_is_answered_without_asking_for_it()
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>("service sentence 7732", "MISSING_SCOPE")
        );

        Result<string> result = await sut.ExecuteAsync(Context("song q", roleLevel: 0));

        result.Value.Should().Be("Song requests are not available right now.");
    }

    [Fact]
    public async Task A_channel_override_for_the_duplicate_slot_replaces_only_that_reply()
    {
        FakeChannelBuiltinReplies channel = new FakeChannelBuiltinReplies().Set(
            Broadcaster,
            BuiltinResponseSlots.SongRequest.Key,
            BuiltinResponseSlots.SongRequest.Duplicate,
            "{requested.by} already grabbed {track.name}, go again."
        );
        SongRequestBuiltin duplicate = BuildWithRealComposer(
            Result.Failure<MusicTrack>(
                "\"Song Q\" is already in the queue (requested by viewer1).",
                "DUPLICATE_TRACK",
                "viewer1",
                new MusicRequestRefusal("Song Q", "Artist", "viewer1")
            ),
            channel
        );
        SongRequestBuiltin added = BuildWithRealComposer(
            Result.Success(
                new MusicTrack("spotify:track:q1", "Song Q", "Artist", null, null, 1000, "spotify")
            ),
            channel
        );

        Result<string> refused = await duplicate.ExecuteAsync(Context("song q", roleLevel: 0));
        Result<string> accepted = await added.ExecuteAsync(Context("song q", roleLevel: 0));

        refused.Value.Should().Be("viewer1 already grabbed Song Q, go again.");
        accepted.Value.Should().NotContain("go again");
        ToneTemplateCatalog
            .Get(
                PersonalityTone.Informative,
                BuiltinResponseSlots.SongRequest.Key,
                BuiltinResponseSlots.SongRequest.Added
            )
            .Select(t => t.Replace("{track.name}", "Song Q").Replace("{track.artist}", "Artist"))
            .Should()
            .Contain(accepted.Value);
    }

    [Fact]
    public async Task A_dead_connection_tells_the_viewer_it_needs_to_be_reconnected()
    {
        // S003 — a live 401 (SpotifyMusicProvider's classification, not just a missing token) reaches
        // here as MUSIC_AUTH_FAILED; !sr must say WHY instead of the generic PROVIDER_ERROR wording.
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "Couldn't queue \"Song Q\" — the music connection needs to be reconnected.",
                "MUSIC_AUTH_FAILED"
            )
        );

        Result<string> result = await sut.ExecuteAsync(Context("song q", roleLevel: 0));

        result.Value.Should().Contain("reconnected");
    }

    [Fact]
    public async Task A_forbidden_connection_tells_the_viewer_it_lacks_permission_distinctly_from_a_dead_one()
    {
        // S003 — a live 403 (not premium-required) reaches here as MUSIC_FORBIDDEN, worded distinctly
        // from MUSIC_AUTH_FAILED so a streamer isn't told to "reconnect" when re-auth wouldn't fix it.
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "Couldn't queue \"Song Q\" — the music connection doesn't have permission for that.",
                "MUSIC_FORBIDDEN"
            )
        );

        Result<string> result = await sut.ExecuteAsync(Context("song q", roleLevel: 0));

        result.Value.Should().Contain("permission");
        result.Value.Should().NotContain("reconnected");
    }

    /// <summary>
    /// S-OWN12 — the owner's exact report: requesting over the per-user queue limit answered with a
    /// generic "service not available"/"couldn't reach the music service" message instead of the real
    /// PER_USER_LIMIT reason MusicService.EnqueueResolvedAsync already returns. The switch in
    /// SongRequestBuiltin was missing this case, so it fell through to the catch-all default.
    /// </summary>
    [Fact]
    public async Task Over_the_per_user_limit_carries_its_real_reason_not_the_generic_fallback()
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "You already have 2 request(s) queued — wait for one to play before adding more.",
                "PER_USER_LIMIT",
                errorData: new MusicRequestRefusal(Limit: 2)
            )
        );

        Result<string> result = await sut.ExecuteAsync(Context("song q", roleLevel: 0));

        result
            .Value.Should()
            .Be("You already have 2 request(s) queued — wait for one to play before adding more.");
        result.Value.Should().NotContain("Couldn't reach the music service");
        result.Value.Should().NotContain("currently disabled");
    }

    /// <summary>Sibling of the PER_USER_LIMIT regression above — the channel-wide queue cap must also
    /// carry its own reason, not the generic fallback.</summary>
    [Fact]
    public async Task Over_the_queue_capacity_carries_its_real_reason_not_the_generic_fallback()
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>(
                "The queue is full (50 max) — try again once it's shorter.",
                "QUEUE_FULL",
                errorData: new MusicRequestRefusal(Limit: 50)
            )
        );

        Result<string> result = await sut.ExecuteAsync(Context("song q", roleLevel: 0));

        result.Value.Should().Be("The queue is full (50 max) — try again once it's shorter.");
        result.Value.Should().NotContain("Couldn't reach the music service");
    }

    [Fact]
    public async Task A_provider_error_reads_differently_from_no_provider_and_from_not_found()
    {
        SongRequestBuiltin sut = Build(
            requestResult: Result.Failure<MusicTrack>("token refresh failed", "PROVIDER_ERROR")
        );

        Result<string> result = await sut.ExecuteAsync(Context("lofi beats", roleLevel: 0));

        result.Value.Should().Contain("try again in a moment");
        result.Value.Should().NotContain("aren't available");
        result.Value.Should().NotContain("No tracks found");
    }

    /// <summary>
    /// Proves the viewer-facing "disabled" line (S069i) is actually tone-styled — a sassy channel must
    /// produce a different sentence than the default tone for the exact same SERVICE_UNAVAILABLE failure.
    /// </summary>
    [Fact]
    public async Task Sassy_tone_produces_a_different_disabled_message_than_the_default_tone_for_a_viewer()
    {
        SongRequestBuiltin sut = BuildWithRealComposer(
            requestResult: Result.Failure<MusicTrack>(
                "No active music provider.",
                "SERVICE_UNAVAILABLE"
            )
        );

        Result<string> sassy = await sut.ExecuteAsync(
            Context("lofi beats", roleLevel: 0, personality: PersonalityTone.Sassy)
        );
        Result<string> informative = await sut.ExecuteAsync(
            Context("lofi beats", roleLevel: 0, personality: PersonalityTone.Informative)
        );

        informative.Value.Should().Be("This command is currently disabled.");
        sassy.Value.Should().NotBe(informative.Value);
        ToneTemplateCatalog
            .Get(
                PersonalityTone.Sassy,
                BuiltinResponseSlots.SongRequest.Key,
                BuiltinResponseSlots.SongRequestErrors.Disabled
            )
            .Should()
            .Contain(sassy.Value);
    }

    /// <summary>
    /// Owner, 2026-10-19: "it needs to say that the music can only come from channels marked as artists or
    /// something that makes it super clear in every mood reply". A refused non-music YouTube upload is
    /// answered, in every mood and through the real composer, with the rule itself.
    /// </summary>
    [Theory]
    [InlineData(PersonalityTone.Informative)]
    [InlineData(PersonalityTone.Friendly)]
    [InlineData(PersonalityTone.Sassy)]
    [InlineData(PersonalityTone.Hype)]
    [InlineData(PersonalityTone.Chill)]
    public async Task A_non_music_youtube_upload_is_refused_with_the_music_category_and_artist_channel_rule_in_every_mood(
        string tone
    )
    {
        SongRequestBuiltin sut = BuildWithRealComposer(
            requestResult: Result.Failure<MusicTrack>(
                "That video is not a music video, and song requests play music only.",
                "TRACK_NOT_MUSIC"
            )
        );

        Result<string> result = await sut.ExecuteAsync(
            Context("https://youtu.be/VFURd_EOluU", roleLevel: 0, personality: tone)
        );

        result
            .Value.ToLowerInvariant()
            .Should()
            .MatchRegex(
                @"youtube requests (must|have to) be in youtube's music category or come from an official artist \(- topic\) channel"
            );
        ToneTemplateCatalog
            .Get(
                tone,
                BuiltinResponseSlots.SongRequest.Key,
                BuiltinResponseSlots.SongRequest.NotMusic
            )
            .Should()
            .Contain(result.Value);
    }

    // A channel that wants the link in its own reply text; no default text carries it.
    private static FakeChannelBuiltinReplies ReplyWithLink() =>
        new FakeChannelBuiltinReplies().Set(
            Broadcaster,
            BuiltinResponseSlots.SongRequest.Key,
            BuiltinResponseSlots.SongRequest.Added,
            "{track.name} by {track.artist}: {track.link}"
        );

    /// <summary>
    /// Stoney, 2026-12-24: "why is the url back in the confirmation reply from the bot on !sr? we removed it".
    /// No default text of a song reply carries the link, in any tone and language.
    /// </summary>
    [Fact]
    public void No_default_song_request_reply_carries_the_link()
    {
        IEnumerable<string> texts =
            from tone in PersonalityTone.All
            from slot in ToneTemplateCatalog.AllSlots()
            where slot.BuiltinKey == BuiltinResponseSlots.SongRequest.Key
            from language in new[] { "en", "nl" }
            from text in ToneTemplateCatalog.Get(tone, slot.BuiltinKey, slot.Slot, language)
            select text;

        texts.Should().NotBeEmpty().And.NotContain(text => text.Contains("track.link"));
    }

    /// <summary>The link a channel puts in its own text is a real web link, not Spotify's internal URI.</summary>
    [Fact]
    public async Task Spotify_track_link_is_a_real_open_spotify_com_url_not_the_internal_uri_scheme()
    {
        SongRequestBuiltin sut = BuildWithRealComposer(
            requestResult: Result.Success(
                new MusicTrack(
                    "spotify:track:4uLU6hMCjMI75M1A2tKUQC",
                    "Summer Of 69",
                    "Bryan Adams",
                    "Reckless",
                    "https://i.scdn.co/image/abc123",
                    231000,
                    "spotify"
                )
            ),
            channelReplies: ReplyWithLink()
        );

        Result<string> result = await sut.ExecuteAsync(Context("summer of 69", roleLevel: 0));

        result
            .Value.Should()
            .Be(
                "Summer Of 69 by Bryan Adams: https://open.spotify.com/track/4uLU6hMCjMI75M1A2tKUQC"
            );
    }

    /// <summary>YouTube's track URI is already a real watch URL — passed through unchanged, never rewritten.</summary>
    [Fact]
    public async Task YouTube_track_link_passes_through_the_real_watch_url_unchanged()
    {
        SongRequestBuiltin sut = BuildWithRealComposer(
            requestResult: Result.Success(
                new MusicTrack(
                    "https://www.youtube.com/watch?v=dQw4w9WgXcQ",
                    "Never Gonna Give You Up",
                    "Rick Astley",
                    null,
                    "https://i.ytimg.com/vi/dQw4w9WgXcQ/default.jpg",
                    213000,
                    "youtube"
                )
            ),
            channelReplies: ReplyWithLink()
        );

        Result<string> result = await sut.ExecuteAsync(
            Context("never gonna give you up", roleLevel: 0)
        );

        result.Value.Should().Contain("https://www.youtube.com/watch?v=dQw4w9WgXcQ");
    }

    /// <summary>
    /// The accepted request reports where it sits in the real queue and how long until it plays: the rest of
    /// the current track (200 s − 50 s) plus the one entry ahead (60 s) is 210 s, which is 3:30, and the
    /// caller's entry is the second one.
    /// </summary>
    [Fact]
    public async Task An_accepted_request_states_its_queue_position_and_the_wait_from_the_real_queue()
    {
        MusicQueue queue = new(
            new NowPlaying(
                "Playing now",
                "Someone",
                null,
                null,
                200_000,
                50_000,
                true,
                50,
                "other",
                "spotify"
            ),
            [
                new MusicQueueItem(
                    "Ahead",
                    "Artist A",
                    null,
                    60_000,
                    "other",
                    TrackUri: "spotify:track:ahead"
                ),
                new MusicQueueItem(
                    "Song Q",
                    "Artist",
                    null,
                    180_000,
                    "Viewer",
                    TrackUri: "spotify:track:q1"
                ),
            ]
        );
        SongRequestBuiltin sut = BuildWithQueue(queue);

        Result<string> result = await sut.ExecuteAsync(
            Context("song q", roleLevel: 0, personality: PersonalityTone.Informative)
        );

        result.Value.Should().Be("Added Song Q by Artist. Queue position 2, plays in about 3:30.");
    }

    /// <summary>An empty player and nothing ahead means position 1 and a wait of 0:00.</summary>
    [Fact]
    public async Task A_request_at_the_front_of_an_idle_queue_is_position_one_with_no_wait()
    {
        MusicQueue queue = new(
            null,
            [
                new MusicQueueItem(
                    "Song Q",
                    "Artist",
                    null,
                    180_000,
                    "Viewer",
                    TrackUri: "spotify:track:q1"
                ),
            ]
        );
        SongRequestBuiltin sut = BuildWithQueue(queue);

        Result<string> result = await sut.ExecuteAsync(
            Context("song q", roleLevel: 0, personality: PersonalityTone.Informative)
        );

        result.Value.Should().Contain("Queue position 1, plays in about 0:00.");
    }

    // ─── Harness ──────────────────────────────────────────────────────────────

    /// <summary>Builds the builtin over the real composer and a music service whose queue is <paramref name="queue"/>.</summary>
    // The music service never returns a null queue; a bare substitute would, so every helper starts empty.
    private static IMusicService MusicWithEmptyQueue()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new MusicQueue(null, []));
        return music;
    }

    private static SongRequestBuiltin BuildWithQueue(MusicQueue queue)
    {
        IMusicService music = MusicWithEmptyQueue();
        music
            .RequestTrackAsync(
                Broadcaster.ToString(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>()
            )
            .Returns(
                Result.Success(
                    new MusicTrack(
                        "spotify:track:q1",
                        "Song Q",
                        "Artist",
                        null,
                        null,
                        180_000,
                        "spotify"
                    )
                )
            );
        music.GetQueueAsync(Broadcaster.ToString(), Arg.Any<CancellationToken>()).Returns(queue);

        return new(
            music,
            new BuiltinResponseComposer(
                TestTemplateResolver.Create(),
                NoPlatformBuiltinReplies.Instance,
                FakeChannelBuiltinReplies.None
            ),
            Substitute.For<IEventBus>()
        );
    }

    /// <summary>Builds the builtin over a caller-supplied music service, for asserting what it was ASKED.</summary>
    private static SongRequestBuiltin BuildWithMusic(IMusicService music)
    {
        IBuiltinResponseComposer composer = Substitute.For<IBuiltinResponseComposer>();
        composer
            .ComposeAsync(Arg.Any<BuiltinResponseRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult(ci.Arg<BuiltinResponseRequest>().NeutralFallback));

        return new(music, composer, Substitute.For<IEventBus>());
    }

    /// <summary>The refusal wording comes from the real composer and the shipped catalogue, never a stub.</summary>
    private static SongRequestBuiltin Build(Result<MusicTrack> requestResult) =>
        BuildWithRealComposer(requestResult);

    private static SongRequestBuiltin BuildWithRealComposer(
        Result<MusicTrack> requestResult,
        IChannelBuiltinReplyOverrides? channelReplies = null
    )
    {
        IMusicService music = MusicWithEmptyQueue();
        music
            .RequestTrackAsync(
                Broadcaster.ToString(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>()
            )
            .Returns(requestResult);

        return new(
            music,
            new BuiltinResponseComposer(
                TestTemplateResolver.Create(),
                NoPlatformBuiltinReplies.Instance,
                channelReplies ?? FakeChannelBuiltinReplies.None
            ),
            Substitute.For<IEventBus>()
        );
    }

    [Fact]
    public async Task The_request_is_attributed_to_the_callers_platform_id_so_it_lands_in_their_history()
    {
        // MusicService records a request against the requester's platform id, but only if the caller hands
        // one over. A service that CAN record and a command that never says who asked look identical right
        // up until someone's anniversary arrives and their history turns out to be empty.
        IMusicService music = MusicWithEmptyQueue();
        music
            .RequestTrackAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>()
            )
            .Returns(
                Result.Success(
                    new MusicTrack(
                        "spotify:track:q1",
                        "Song Q",
                        "Artist",
                        "Album",
                        null,
                        200000,
                        "spotify"
                    )
                )
            );

        SongRequestBuiltin sut = BuildWithMusic(music);

        await sut.ExecuteAsync(Context("song q", roleLevel: 0), CancellationToken.None);

        // "viewer-1" is the Context helper's TriggeringUserId — the platform id, not the display name.
        await music
            .Received(1)
            .RequestTrackAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>(),
                "viewer-1"
            );
    }

    [Theory]
    [InlineData("https://youtu.be/x 1:20-3:05", "https://youtu.be/x")]
    [InlineData("https://youtu.be/x 80-", "https://youtu.be/x")]
    [InlineData("https://youtu.be/x?t=80", "https://youtu.be/x?t=80")]
    [InlineData("lofi beats", "lofi beats")]
    public async Task A_trailing_play_range_is_stripped_before_the_request_resolves(
        string typed,
        string expectedQuery
    )
    {
        IMusicService music = MusicWithEmptyQueue();
        music
            .RequestTrackAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>()
            )
            .Returns(
                Result.Success(
                    new MusicTrack("spotify:track:q1", "Song Q", "Artist", null, null, 1, "spotify")
                )
            );

        await BuildWithMusic(music).ExecuteAsync(Context(typed, roleLevel: 0));

        await music
            .Received(1)
            .RequestTrackAsync(
                Arg.Any<string>(),
                expectedQuery,
                Arg.Any<string?>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>()
            );
    }

    [Fact]
    public async Task A_resolved_request_enriches_the_callers_own_chat_line_with_the_track()
    {
        // The owner's ask: the bubble should show the track, not "!sr <query>". A search query carries no url
        // at all, so the link-preview step can never help it — the provider's own answer is what reaches the
        // overlay, which is also better data than scraping OpenGraph would have produced.
        IEventBus bus = Substitute.For<IEventBus>();
        SongRequestBuiltin sut = BuildWithBus(
            bus,
            Result.Success(
                new MusicTrack(
                    "spotify:track:abc",
                    "Never Gonna Give You Up",
                    "Rick Astley",
                    "Whenever You Need Somebody",
                    "https://i.scdn.co/image/art.jpg",
                    213_000,
                    "spotify"
                )
            )
        );

        await sut.ExecuteAsync(
            Context("never gonna give you up", roleLevel: 0),
            CancellationToken.None
        );

        ChatMessageEnrichedEvent published = bus.ReceivedCalls()
            .Select(call => call.GetArguments()[0])
            .OfType<ChatMessageEnrichedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.MessageId.Should().Be("msg-1");
        published.BroadcasterId.Should().Be(Broadcaster);
        published.Title.Should().Be("Never Gonna Give You Up");
        published.Description.Should().Be("Rick Astley");
        published.ImageUrl.Should().Be("https://i.scdn.co/image/art.jpg");
        published.Provider.Should().Be("spotify");
        // Spotify's internal uri is not fetchable or clickable — the card must carry a real web link.
        published.LinkUrl.Should().Be("https://open.spotify.com/track/abc");
        // The card is shown in the REQUESTER's own bubble, so it has to say whose it is. An overlay that
        // hides command lines never rendered the "!sr ..." line, so it has no earlier line to read a name
        // off — without these the card can only appear unattributed.
        published.UserDisplayName.Should().Be("Viewer");
        published.UserLogin.Should().Be("viewer");
    }

    [Fact]
    public async Task A_failed_request_leaves_the_chat_line_exactly_as_the_viewer_typed_it()
    {
        // Enriching on a failure would replace the viewer's own words with a card for a track that was never
        // queued — the overlay would be asserting something untrue.
        IEventBus bus = Substitute.For<IEventBus>();
        SongRequestBuiltin sut = BuildWithBus(
            bus,
            Result.Failure<MusicTrack>("NOT_FOUND", "No tracks found")
        );

        await sut.ExecuteAsync(
            Context("something that does not exist", roleLevel: 0),
            CancellationToken.None
        );

        bus.ReceivedCalls()
            .Select(call => call.GetArguments()[0])
            .OfType<ChatMessageEnrichedEvent>()
            .Should()
            .BeEmpty();
    }

    [Fact]
    public async Task A_request_that_did_not_come_from_chat_enriches_nothing()
    {
        // The dashboard and the API can queue a track too. There is no chat line to enrich then, and keying an
        // enrichment on an empty id would have every overlay match it against nothing — or worse, match a line
        // whose own id failed to arrive.
        IEventBus bus = Substitute.For<IEventBus>();
        SongRequestBuiltin sut = BuildWithBus(
            bus,
            Result.Success(
                new MusicTrack("spotify:track:abc", "T", "A", null, null, 1000, "spotify")
            )
        );

        await sut.ExecuteAsync(
            Context("a song", roleLevel: 0, messageId: ""),
            CancellationToken.None
        );

        bus.ReceivedCalls()
            .Select(call => call.GetArguments()[0])
            .OfType<ChatMessageEnrichedEvent>()
            .Should()
            .BeEmpty();
    }

    private static SongRequestBuiltin BuildWithBus(IEventBus bus, Result<MusicTrack> requestResult)
    {
        IMusicService music = MusicWithEmptyQueue();
        music
            .RequestTrackAsync(
                Broadcaster.ToString(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>()
            )
            .Returns(requestResult);

        IBuiltinResponseComposer composer = Substitute.For<IBuiltinResponseComposer>();
        composer
            .ComposeAsync(Arg.Any<BuiltinResponseRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult(ci.Arg<BuiltinResponseRequest>().NeutralFallback));

        return new(music, composer, bus);
    }

    private static BuiltinCommandContext Context(
        string args,
        int roleLevel,
        string personality = PersonalityTone.Informative,
        string messageId = "msg-1"
    ) =>
        new()
        {
            BroadcasterId = Broadcaster,
            TriggeringUserId = "viewer-1",
            TriggeringUserDisplayName = "Viewer",
            TriggeringUserLogin = "viewer",
            RoleLevel = roleLevel,
            Args = args,
            Personality = personality,
            MessageId = messageId,
        };
}
