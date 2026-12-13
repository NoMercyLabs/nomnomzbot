# Music playback determinism

Status: design, 2026-10-18 (rev 2: equal engines, separate music and bot audio). No code yet.

Stoney, verbatim (2026-10-18): "i paused spotify and it started playing through my old tts widget
instead of the new audio source. it then started spotify again while it was still active. i need a
better and more reliable solution and more deterninistic behavior from this".

## 1. Facts (read on the live box, 2026-10-18)

Channel `019f146e-8303-71ef-b698-18d1098d7d7e`.

Widgets that carry `enableAudio` (Postgres `Widgets` + `WidgetGalleryItems`):

| Widget | Id | Gallery key | Source | enableAudio | Updated |
|---|---|---|---|---|---|
| TTS Audio | 01a03a23-d5f7-7978-abc8-8954f55a8561 | `audio` | first_party | true | 2026-10-18 19:44 |
| Spotify NowPlaying | 019f7867-58fa-7564-bdc4-f1c5405b243e | none | custom | true | 2026-10-17 23:03 |
| TTS Caption | 01a1190f-70f4-787e-8dba-c603239c9262 | `tts_caption` | first_party | false | 2026-10-08 |

- "TTS Audio" IS the system audio widget (gallery key `audio`). Its name says "TTS".
  So Stoney sees it as "the old TTS widget". There is no second `audio` widget.
- "Spotify NowPlaying" is a custom widget with `enableAudio=true`. It can be a second player. Not proven.
- Presence (which widgets are attached now): not checked.
- The "new audio source" Stoney names: not identified in the database. Ask him which OBS source it is.

The pause, from the event journal and the API log:

| Time (UTC) | Event |
|---|---|
| 20:57:22 | Spotify plays "In This Shirt" (1.7 s). Queue = [No Limit (YouTube), KE6X]. |
| 20:57:29 | `POST music/pause` (dashboard). Spotify IsPlaying=false. |
| 20:57:30.17 | YouTube "No Limit" starts (ProgressMs 28). |
| 20:57:30.27 | Queue snapshot `Items: []`. |
| 20:57:37 | `POST music/resume`. Spotify IsPlaying=true while YouTube plays. |
| 20:57:39 | `POST music/pause`. |

Cause of the pause incident:
- `MusicStatePollingService.cs:277` calls `HandOverNextAsync` on every poll tick.
- With Spotify paused, the "is another engine playing" check passes. So the waiting YouTube head starts.
- A pause is read as "the engine is free". That is wrong. A pause is owner intent.
- `MusicService.ResumeAsync` resumes the active provider (Spotify). It does not know YouTube plays.

Earlier incidents tonight (cause files in the session scratchpad):
1. Queue wipe: `FairQueue.RemoveThrough` removes up to a deep match. 16 rows went.
2. Push+skip played a stray Spotify track.
3. A new Spotify request jumped a waiting YouTube head (`HandOverAdmittedIfIdleAsync`, MusicService.cs:1221).
   Then the head was removed as played.
4. The YouTube player ran in the wrong overlay.
5. Spotify resumed while YouTube played.
6. A manual pause by the owner caused a hand-over (above).

Shared root: six places can start playback (`HandOverNextAsync` callers: OverlayHub.cs:488-489,
MusicStatePollingService.cs:277, SongRequestQueueReconciler.cs:168, YouTubePlayerReportService.cs:80,
PlayOnceResumeHandler.cs:108, YouTubeMusicProvider.cs:160). Each one guesses the state from what it sees.
Nobody owns the state.

Later on 2026-10-18 (owner action, by Arc): `enableAudio` set to false on "Spotify NowPlaying"
(019f7867-...). The old Settings value is backed up in the session scratchpad.

Facts for the equal-engine rules (read in the repo, 2026-10-18):
- `IMusicProvider` (Domain/Music/Interfaces/IMusicProvider.cs:181-215) already has Play, Pause, Skip,
  Previous, SetVolume, Seek, SetShuffle, SetRepeat. Start-a-track is split over `IMusicProviderPlayNow`
  and `IMusicProviderStartTrack`.
- The Stream Deck plugin (tools/streamdeck/music/src/actions, 24 actions) calls the Automation API through
  `automationClient.invoke` (musicAction.ts:95). It names no engine. It is engine-neutral today on its side.
- The overlay already gets a Spotify Web Playback SDK token: `GET /api/v{version}/overlay/spotify-token`
  (server/openapi/v1.json:69473). So the music widget can host both engines in the browser.
- The YouTube provider no-ops Previous, Shuffle, Repeat, Devices, Transfer and the embedded token; the dashboard gates on `Capabilities`.

## 2. Rule: one playback owner per channel

- One class owns playback for a channel: `PlaybackDirector` (one instance state per channel).
- It is the ONLY code that starts, pauses, resumes, skips, seeks, sets volume or hands over an engine.
- Every other code sends it an input event. No other code calls an engine's play, pause or push.
- Inputs are handled one at a time per channel (a per-channel lock or channel queue).
- Every transition writes one journal event: `PlaybackTransitionedEvent { From, To, Input, Engine, QueueItemId, Reason }`.

### 2.1 Equal engines (Stoney, verbatim, 2026-10-18)

"i need youtube and spotify to get equal treatment, controls via streamdeck/ui and the now playing widgets
should ALL work with both. the queue MUST be able to switch effortlessly and obey the fair queue system."

- One engine interface: `IPlaybackEngine`. Spotify and YouTube each implement all of it. No optional part.

  | Member | Meaning |
  |---|---|
  | `EngineKind Kind` | `Spotify` or `YouTube`. Data only; no caller branches on it. |
  | `Start(item)` | Play this queue item now. Spotify: PUT /me/player/play {uris}. YouTube: `music.play` to the music widget. |
  | `Pause()` / `Resume()` | Pause or resume the current track. |
  | `Stop()` | Pause and forget the track (used at a hand-over). |
  | `Seek(ms)` | Move inside the current track. |
  | `SetVolume(0-100)` | Engine volume (the music level, see 3). |
  | `Previous()` | Restart the current track if progress > 3 s, else replay the last played item (see below). |
  | `Reports` | A stream of `EngineReport` and `TrackEnded` in one shape for both. |

- `Previous` is the director's job, not the engine's. The director keeps a played-history list per channel
  (the last 20 played items). Previous puts the last played item back at the head and starts it.
  Spotify's own previous is never called: it would leave our queue and history.
- One now-playing shape for both engines: `NowPlaying { Engine, ItemId?, Title, Artists[], AlbumArtUrl,
  DurationMs, ProgressMs, IsPlaying, RequestedBy?, Volume, Muted, State }`. The director builds it from reports.
  One hub event carries it: `music.nowPlaying`. One REST read returns it: `GET music/now-playing`.
- Every control surface sends director inputs, never engine calls:
  - Dashboard music page and the mini player.
  - Automation API (the Stream Deck plugin and any client). Same action names as today.
  - Chat commands (`!skip`, `!pause`, `!resume`, `!volume`, `!song`, `!previous`).
  - Pipeline actions (music play/pause/skip/seek/volume/previous).
- Every now-playing widget (first-party and custom) reads `music.nowPlaying` only. A widget never calls
  the Spotify API or reads a YouTube player for its data.
- Account features with no YouTube counterpart (save track, follow artist, add to a Spotify playlist) stay as
  they are. They act on the Spotify catalog id of the item. For a YouTube item they return a typed
  `NotSupportedForEngine` result. The Stream Deck key shows it dimmed (the `disallows` path, musicAction.ts:58).
  They are account actions, not playback controls, so they do not break equal playback treatment.
- Guard: a source-scan test fails if any controller, chat command, pipeline action, Automation handler or widget
  file names `Spotify` or `YouTube` while it calls a playback control (allow-list: the two engine classes and their adapters).

### States

| State | Meaning |
|---|---|
| `Idle` | Nothing plays. Queue empty or no engine ready. |
| `Starting(engine, item)` | A start was sent. We wait to SEE it play. Deadline 10 s. |
| `Playing(engine, item?)` | An engine plays. `item` is the queue head, or null for the owner's own music. |
| `PausedByOwner(engine, item?)` | The owner paused. Nothing starts until the owner acts. |
| `Blocked(reason)` | A start is needed but impossible (music widget not open, token dead). Visible error. |

Music mute is not a state. It is a flag on the music output (see 3). A muted engine keeps playing and
keeps its place in the queue.

### Inputs

| Input | Source |
|---|---|
| `RequestAdded` | Song request admitted to the fair queue. |
| `EngineReport(engine, uri, isPlaying, progress)` | Spotify poll, YouTube player report. Same shape. |
| `TrackEnded(engine, uri)` | YouTube ENDED; Spotify: uri changed or progress reset after near-end. |
| `OwnerPause / OwnerResume / OwnerSkip / OwnerPrevious` | Any control surface (2.1), or detected in an engine (see 4). |
| `OwnerSeek(ms) / OwnerVolume(level) / OwnerMute(on)` | Any control surface. |
| `DuckStart(percent) / DuckEnd` | Bot audio (TTS, sounds) starts and ends. While ducked the music level is the owner level times percent. |
| `OutputAttached / OutputDetached` | Music widget presence. |
| `StartTimeout` | `Starting` deadline passed. |

### Transitions (the full table; anything not listed is ignored and logged)

`next` means the fair-queue head (`FairQueue<T>`, music-sr.md §3.8/§3.9). The director never picks an item itself.

| From | Input | To | Action |
|---|---|---|---|
| Idle | RequestAdded, head ready | Starting(head.engine, head) | start head on its engine |
| Idle | EngineReport playing (owner music) | Playing(engine, null) | none |
| Starting(e, i) | EngineReport e plays i.uri | Playing(e, i) | mark i as played (see 6) |
| Starting(e, i) | StartTimeout | Blocked("did not start") | keep i at head; show error. When the start paused the owner's music on another engine, that music resumes and the director follows it |
| Playing(Spotify, *) | any input or deadline tick, a Spotify request waits, none lined up, 15 s or less left of the song that plays | same | the first Spotify item in fair order (not only the head) goes into Spotify's own queue (`QueueNext`), journal `lined_up`. One at a time. A refused add is retried on a later input or tick |
| Playing(Spotify, *) | EngineReport Spotify plays the lined-up row, head is not YouTube | Playing(Spotify, row) | the row leaves the queue as played; the next Spotify item is lined up |
| Playing(Spotify, *) | EngineReport Spotify plays a new uri, head is YouTube | Starting(YouTube, head) | pause Spotify, seek it to 0, remember the pause, start the head. A lined-up row seen there stays in the queue unplayed |
| Playing(e, null) | RequestAdded | Playing(e, null) | line up as above; no cut of the owner track |
| Playing(YouTube, i) | TrackEnding(YouTube, i.uri), next is not YouTube, Spotify paused by us | Playing(YouTube, i) | resume Spotify; Skip instead when a lined-up row waits and Spotify's paused track is not that row |
| Playing(YouTube, i) | TrackEnded(YouTube, i.uri), next is YouTube | Starting(YouTube, next) | Spotify stays paused |
| Playing(YouTube, i) | TrackEnded(YouTube, i.uri), Spotify paused by us, no TrackEnding came | Playing(Spotify, *) | resume (or skip, as above) at ENDED: fallback for an old cached page |
| Playing(e, i) | TrackEnded(e, i.uri) | Starting(next) or Idle | if next.engine != e: e already ended, start next on its engine |
| Playing(e, *) | OwnerSkip, e has its own queue (Spotify) | Starting(next) or Playing(e, null) | e is never paused: a head e already holds plays through e's skip; another head on e starts over the current track; no head: e's skip moves on to the owner's next track |
| Playing(e, *) | OwnerSkip, e has no queue of its own (YouTube) or the head is on another engine | Starting(next) or Idle | stop e; wait for e's paused report (max 2 s); start next |
| Playing(e, *) | OwnerPrevious, progress > 3 s | Playing(e, *) | seek e to 0 |
| Playing(e, *) | OwnerPrevious, progress <= 3 s | Starting(last.engine, last) | put last played item at head; stop e; start it |
| Playing(e, *) | OwnerSeek / OwnerVolume / OwnerMute | Playing(e, *) | apply to e (mute: see 3) |
| Playing(e, *) | DuckStart / DuckEnd | Playing(e, *) | set e to the effective level: muted ? 0 : ducked ? volume * percent / 100 : volume |
| PausedByOwner(e, *) | OwnerSeek / OwnerVolume / OwnerMute / DuckStart / DuckEnd | PausedByOwner(e, *) | apply to e, same effective level |
| Playing(e, *) | OwnerPause | PausedByOwner(e, *) | pause e |
| PausedByOwner(e, *) | OwnerResume | Playing(e, *) | resume e ONLY |
| PausedByOwner(e, *) | RequestAdded, EngineReport paused, poll tick | PausedByOwner | none |
| PausedByOwner(e, *) | OwnerSkip | Starting(next) or Idle | start head; a head e already holds in its own queue plays through e's skip |
| PausedByOwner(e, *) | OwnerSeek / OwnerVolume / OwnerMute | PausedByOwner(e, *) | apply to e. Arc's decision, pending Stoney: OwnerSeek, OwnerVolume, OwnerMute are accepted in PausedByOwner |
| any | EngineReport of an engine that is not the owner engine, playing | same | pause that engine; log `foreign_engine_silenced` |
| Blocked | EngineReport playing | Idle, then Playing(engine, null) or Playing(engine, row) | follow that music (journal `music_playing`); a waiting head lines up at its end |
| Blocked | OutputAttached / token restored | Idle | re-evaluate |
| Blocked | RequestAdded | Idle, then Starting(head) | an engine whose last report plays is followed first, so the head never starts over it; otherwise re-evaluate the kept head and start it as Idle + RequestAdded does; journal reason `request_added`. While the head's engine still cannot start (no Music Player page open), the tick changes nothing |

Changed 2026-10-19 night (owner logic). Stoney, verbatim:

"so let me be clear one more time about the logic.
spotify plays it's own auto queue and does its own magic, the fair queue system will ALWAYS dispatch ONE song into the manual spotify queue if there is one requested, so spotify has its auto queue AND 1 song dispatched automatically. and then handle the youtube transition on top of that by pausing spotify playback right as the next song plays, then make youtube play, when youtube is end - 3s we resume spotify again
it is really important to keep spotify doing what it does best while we correctly handle youtube's takeover and its ending of playback"

"so if the queue says: 1 yt:abcd, 2: sp:abcd then we queue sp:abcd to spotify even if yt:abcd needs to play first, it ensures that spotify plays the right song when we resume it's playback after youtube has finished, the same goes for when there are 3 youtube songs before the next spotify song"

Arc's decisions under these words (main session): the near-end cut (6 s) and the head-only 15 s line-up are
gone. Exactly one Spotify request sits in Spotify's own queue at a time, lined up as soon as Spotify has a
device. A YouTube head never cuts a Spotify song: it takes over when Spotify reports its next track (pause,
seek 0, start YouTube). The Music Player page reports `ENDING` once at 3 s left (input `TrackEnding`); Spotify
resumes then. Only YouTube: no Spotify command is sent. Only Spotify: Spotify's own queue does every song change.

**Changed 2026-11-17.** Stoney: "the fair queue system really needs to enqueue the next song later, almost at the
end of the current song so that other people can queue their slot without having to do the whole juggling of
removing it and requeueing the person who got moved down". The line-up waits for the last 15 s of the song that
plays (Spotify's song, or the video Spotify is held for); the 1 s deadline tick checks it. Until then the request
stays in the fair queue, where a later request can still rank above it. A song of unknown length lines up at once.
15 s is above Spotify's longest crossfade (12 s) and the owner hand-over (6 s).

**Changed 2026-12-01.** Stoney, during his stream: "when a song request comes in at the very last moment right
before it needs to transition it needs to not override the pending track, we already enqueue a song at the last
moment so lets not override this at the very last moment, this is bad for the music flow". The pending song is
locked: the lined-up request, else the request that is starting, else the queue head (a waiting video) once the
playing song has 15 s or less left. A later request is placed behind it, and a fair re-sort does not pass it.
Requests already ranked above it keep their place. A manual move by the streamer or a moderator still wins
(then "fair order first" of 2026-11-08 applies to that move).

Changed 2026-10-19 evening (qtkitte live: every YouTube request was refused twice and dropped while her OBS had no
Music Player page open). An engine that cannot take a start (no player page, Spotify not connected, a typed
engine block) is not a fault of the item: the item waits at the head and never counts a failed start. Only a
start the engine accepts the shape of and then refuses or times out counts.

Changed 2026-10-19 (behavior audit). Source: Stoney 2026-10-19, "the music should NEVER EVER be cleared out".
Arc's reading: a skip, a failed start or a Blocked state never leaves the music paused or stopped. The old
rows paused Spotify on every skip and left it paused after a failed YouTube hand-over. Row 28 still blocks at
the device change itself; the next playing report from the new device is followed (no transfer is sent).

Engine switch (Spotify to YouTube or back) happens ONLY at the queue head, in the rows above.
No timer guesses the gap. The next engine starts after the old engine's `TrackEnded` or its confirmed
paused report, never on a fixed delay. A missing confirmation after 2 s is logged `stop_unconfirmed`
and the start goes ahead (the foreign-engine row silences the old engine if it plays on).

The poll tick is NOT an input. A poll only produces `EngineReport`. The recovery tick at
MusicStatePollingService.cs:277 goes away; `Blocked` plus `OutputAttached` replace it.

Decided (Stoney, 2026-10-19, picked 'Blocked error'): when the bot cannot start a requested song, the requester sees a clear, visible Blocked error that says why, the same as other blocked actions.

Arc's decision, pending Stoney: a play-once video that ends with no resume pending lets the director start the waiting request.

Arc's decision, pending Stoney: Blocked + RequestAdded retries the head (Blocked -> Idle, re-evaluate head).

Arc's decision, pending Stoney: PREMIUM_REQUIRED already wired. A Spotify start that answers PremiumRequired ends the director Blocked with the premium reason (thrown at SpotifyMusicProvider.cs:2056-2059, mapped at EngineBlockMap.cs:28, proven by commit 217872749).

## 3. Rule: two system widgets, two audio levels

Stoney, verbatim (2026-10-18): "we need a separate widget for the music, and one for the tts and other audio
comming from the bot. music must be controllable individually and be allowed to run on the users machine with
a different volume than chat hears."

### 3.1 Two first-party widgets

| Widget | Gallery key | Plays | Never plays |
|---|---|---|---|
| Music Player | `music_player` (new) | YouTube iframe player and the Spotify Web Playback SDK player | TTS, alerts, sounds |
| Bot Audio | `audio` (existing, renamed) | TTS, alert sounds, sound commands, other bot audio | music |

- Music output goes to ONE widget: the enabled widget with gallery key `music_player`. Lookup by gallery key only.
- `enableAudio` on any other widget is ignored for music. A custom widget never gets a music command.
- Before `Starting` on any engine that plays in the overlay: the director checks presence of the music widget.
  Missing → `Blocked("music widget not open")`, an error in the actionable-errors inbox, and one chat notice.
- Two `music_player` widgets present: the director picks the newest connection, tells the others `music.stop`,
  and logs `duplicate_output`.
- Each widget is its own OBS browser source. So OBS shows two mixer rows: "Music" and "Bot Audio".

### 3.2 Music level, mute and pause apart from bot audio

- The music widget has its own level and mute, set by `OwnerVolume` / `OwnerMute`. Bot audio has a separate level.
- Music mute sets the player volume to 0 and keeps it playing. Music pause pauses the engine. Neither touches bot audio.
- TTS ducking (if enabled) lowers the music widget level while TTS plays. It is a director action, so a
  ducked level never overwrites the owner's set level.

### 3.3 Hear music at home at a different level than the stream

Options:

| Option | How | Verdict |
|---|---|---|
| A. Local monitor player in sync | A second player in the dashboard tab plays the same track at the same position. | Rejected. Spotify plays on one device per account at a time; a second Spotify player takes the stream away from OBS. Sync drift on YouTube needs constant seeks. |
| B. OBS monitoring of the Music source | Music source set to "Monitor and Output". | Chosen, with a condition (below). One player, so no drift and no second Spotify device. |
| C. Spotify desktop app as the engine device | OBS captures the Spotify app with application audio capture. | Allowed for owner music only. The bot cannot reach a YouTube item that way. |

Condition for B: in plain OBS, the monitor plays the source after its volume fader (not checked; S-PD-9
proves it). Then the stream and the monitor hear the same level. Two ways to split them:
1. The streamer's monitor device has its own volume in the OS mixer (Windows: the OBS row in the volume mixer, or a
   separate output device). Simple; it changes all monitored sources together.
2. The exeldro "Audio Monitor" OBS plugin gives the Music source its own monitor volume. Per source; an extra plugin.

The setup guide lists both. The dashboard shows a one-time hint on the Music Player widget: "To hear music at a
different level, set the Music source to Monitor and Output in OBS".

What Spotify's own client does: Spotify plays on one active device per account. If the streamer opens Spotify on the
PC while the overlay player is the active device, playback moves to the PC app and the stream loses the music. The
director sees the device change in the poll (`device.id` differs) and reports `Blocked("Spotify moved to another
device")` with a one-click "Move back" (the existing transferDevice action). It never moves the device back by itself.

## 4. Rule: owner intent wins

- Owner pause, resume, skip and previous are inputs. They never cause a hand-over by themselves.
- Every control surface sends `OwnerPause` etc. to the director. Not to an engine.
- `music/resume` resumes the engine in the state. If the state is `Playing(youtube)` it never touches Spotify.
- Detection in the Spotify app (no API call from us):
  - The director keeps `expected` = what it last told Spotify (play or pause) and when.
  - A Spotify report of `isPlaying=false` with the same uri, mid-track (progress < duration - 6 s),
    and no pause sent by us in the last 5 s = `OwnerPause`.
  - `isPlaying=true` while state is `PausedByOwner(spotify)` and we sent no resume = `OwnerResume`.
  - A uri change mid-track that we did not send = `OwnerSkip` (owner picked a track in Spotify).
    The new track is owner music: `Playing(spotify, null)`. The queue head stays.
- Detection in YouTube: the music widget reports PAUSED without a `music.pause` from us = `OwnerPause`.

## 5. Rule: no engine resumes while another is active

- Only the director resumes. It resumes only the engine of its state.
- `ResumeSpotifyAfterYouTubeAsync` runs only on `TrackEnded(youtube)` with an empty queue,
  and only if Spotify was playing owner music before the YouTube item started (remembered in state).
  The same rule holds the other way: owner music on YouTube is resumed after a Spotify item on the same terms.
- Hand-over happens only at `TrackEnded`, at Spotify's next track while a YouTube head waits, at `OwnerSkip`,
  or at `OwnerPrevious`. A Spotify song is never cut.
- A new request goes to an engine only as the head in `Idle` or a hand-over, or as the one Spotify line-up.
  This removes the jump in incident 3 (`HandOverAdmittedIfIdleAsync` must route through the director).
- At most one request waits in Spotify's own queue at a time (the line-up, owner 2026-10-19 night). It is the
  first Spotify request in fair order, even when YouTube requests are above it. It is lined up in the last 15 s
  of the song that plays (2026-11-17).

## 6. Rule: only the owner of state changes the queue

- The queue is `FairQueue<T>` (Bamo's algorithm, music-sr.md §3.8/§3.9). The director reads its head; it never
  reorders. One queue holds both engines' items; engine is a field of the item, not a separate queue.
- An item leaves the queue only when the director sees it play as the head (`Starting → Playing`),
  or by an explicit remove (owner, mod, requester), or when it fails to start twice (`Blocked`, then dropped with a notice).
  An engine that cannot take a start at all (no Music Player page open) never counts as a failed start.
- `FairQueue.RemoveThrough` is deleted. No removal by a match at any depth.
- A report of a queued track that is not the head (Spotify played it on its own) removes that one row only
  and logs `played_out_of_order`. Rows above it stay.
- The reconciler stops changing the queue. It becomes a report adapter that sends `EngineReport` / `TrackEnded`.

## 7. Test matrix (scenario tests, Infrastructure.Tests/Music/PlaybackDirectorTests)

Each test drives inputs into the director with fake engines and a fake clock. It asserts the final state,
the engine calls made (and not made), the queue rows, the `music.nowPlaying` payload, and the journal transition events.
Every control test (marked E) runs twice: once with the playing item on Spotify, once on YouTube. Same assertions.

| # | Scenario | Expected |
|---|---|---|
| 1 | 16 items, Spotify reports item 16 playing | 15 rows stay; only row 16 removed; `played_out_of_order` |
| 2 | Push+skip path: start head | one `PlayNowAsync(head)`; no push, no skip call |
| 3 | YouTube head waits on owner Spotify music; Spotify request arrives | Spotify request stays #2 and is lined up in Spotify's queue in the last 15 s of the owner's song; when Spotify reaches it, Spotify pauses on it and the YouTube head starts; the Spotify request leaves only when it plays after the resume; nothing removed early |
| 4 | Two widgets have `enableAudio`; one has gallery key `music_player` | music commands only to `music_player` |
| 5 | YouTube plays; dashboard resume | no Spotify call; YouTube resumes if paused |
| 6 | Owner Spotify music; YouTube head waits; owner pauses in dashboard | `PausedByOwner`; YouTube not started on 10 poll ticks |
| 7 | Same as 6, pause detected from Spotify report | same as 6 |
| 8 | PausedByOwner; owner resumes in Spotify | `Playing(spotify)`; queue untouched |
| 9 | PausedByOwner; owner skips | head starts |
| 10 | YouTube plays; owner pauses in the widget | `PausedByOwner(youtube)`; Spotify untouched |
| 11 | Spotify starts on its own while YouTube plays | Spotify paused; `foreign_engine_silenced` |
| 12 | YouTube ends, queue empty, Spotify was playing before | Spotify resumes once |
| 13 | YouTube ends, queue empty, Spotify was paused by owner before | Spotify stays paused |
| 14 | Music widget missing at start | `Blocked`; error in inbox; head kept |
| 15 | Music widget attaches while `Blocked` | head starts |
| 16 | Start sent, no report in 10 s | `Blocked("did not start")`; head kept |
| 17 | Owner picks a non-queue track in Spotify mid-request | `Playing(spotify, null)`; head kept |
| 18 E | Pause, resume, skip, seek, volume from dashboard | same state, same engine-call count, same journal events for both engines |
| 19 E | Same controls through the Automation API (Stream Deck path) | identical to 18 |
| 20 E | Same controls through chat commands and pipeline actions | identical to 18 |
| 21 E | `music.nowPlaying` payload | every field filled for both engines; `Engine` differs only |
| 22 E | Previous at progress 10 s / at 1 s | seek to 0 / last played item back at head and started; queue order below unchanged |
| 23 | Queue: Spotify A (user1), YouTube B (user2), Spotify C (user1); A ends | B starts on YouTube after A's `TrackEnded`; no fixed delay; then C; order equals the FairQueue order |
| 24 | Spotify item ends; YouTube head; Spotify never reports paused | YouTube starts at 2 s; `stop_unconfirmed` logged |
| 25 | Music mute while TTS plays | music level 0, music still plays; bot audio level unchanged; no TTS call |
| 26 | TTS ducking ends after owner changed the volume mid-TTS | music returns to the owner's new level |
| 27 | TTS played: which widget gets it | only `audio` (Bot Audio); `music_player` gets no TTS |
| 28 | Spotify device changes to the PC app while the overlay was active | `Blocked("Spotify moved to another device")`; no automatic transfer |
| 29 | Save-track on a YouTube item | `NotSupportedForEngine`; no Spotify call |
| 30 | Source-scan guard | fails when a control surface or widget names an engine at a control call |
| 31 | Spotify plays; queue [yt1, sp1] | sp1 lined up in the song's last 15 s; Spotify song plays to its end; next Spotify track: pause + seek 0, yt1 starts, sp1 stays queued; ENDING of yt1: Spotify resumes; Spotify plays sp1, sp1 played |
| 32 | Spotify plays; queue [yt1, yt2, yt3, sp1] | sp1 lined up; yt1, yt2, yt3 start at each ENDED with Spotify paused; ENDING of yt3: Spotify resumes |
| 33 | Spotify plays; queue [sp1, yt1, sp2] | sp1 lined up; Spotify plays sp1 (played); sp2 lined up; Spotify reaches sp2: pause + seek 0, yt1 starts, sp2 stays queued; ENDING: resume; sp2 played |
| 34 | A Spotify request arrives while YouTube plays (Spotify paused by us) | it is lined up in the video's last 15 s; at ENDING Spotify skips (its paused track is not the request) |
| 35 | Only Spotify, 2 requests | one lined up; after it plays, the second; no pause, skip or start sent |
| 36 | Only YouTube, 2 requests | yt1 starts, yt2 at ENDED; no Spotify command; empty queue = Idle |
| 37 | ENDING never arrives | Spotify resumes at ENDED |

## 8. Implementation plan (one builder item each)

Built: the director, the `IPlaybackEngine` adapters (Spotify, YouTube), queue ownership in the director, the single entry point (the legacy hand-over was deleted in S-PD-4c2b), control surfaces, owner-intent detection, the `music_player` widget and Bot Audio split, the channel migration (`acbdf1ffd`), now-playing widgets and dashboard state. No S-PD slice remains in the execution plan. The live proof on the box (the six incidents, an engine switch both ways, every Stream Deck control on both engines, the OBS monitor level check in 3.3) is not checked here.

## 9. Migration for existing channels

Runs once per channel (a run-once guard by DB provider; both migration sets if a column changes).

1. Every channel gets one `music_player` widget row, created disabled-for-music until its first OBS attach.
   Name "Music Player". It is a new widget, so OBS needs a new browser source: the dashboard shows an
   actionable-errors entry "Add the Music Player to OBS" with the URL and a copy button.
2. Until that widget attaches, the existing `audio` widget keeps playing music (the current behavior), so no
   channel loses music on deploy. The first `music_player` attach moves music over; `audio` then plays bot audio only.
3. The existing `audio` widget (first-party): default name changes to "Bot Audio" only where the row still has the
   default name "TTS Audio". A name the streamer changed stays.
4. Custom widgets with `enableAudio=true`: nothing is changed in their row. They never got music after S-PD-7
   (gallery-key rule). The dashboard lists them once: "These custom widgets have audio on: <names>. Music now plays
   in the Music Player."
5. Stoney's channel: "Spotify NowPlaying" (019f7867-...) already has `enableAudio=false` (backup in the session
   scratchpad). After S-PD-10 it reads `music.nowPlaying`, so it shows YouTube items too. If his custom code calls
   Spotify directly, it keeps working for Spotify only; the migration does not edit custom code. S-PD-9 reports it.
6. No music volume is stored on the `audio` widget settings (checked 2026-10-18). The music level is a new stored value, seeded with 100. The bot audio level keeps the old value.
