# Domain: music (R2, R4 draft)

Built 2026-11-28 from `R2-rest-ledger.md` (`## music`, 31 routes), `R9-slice-list.md` (music.skip has one owner) and Grep reads this turn. Status: DRAFT. States: S same, D differs, M missing, ? not checked. `?` is never `same`.

Owner: `IMusicService` (`Music/MusicService.cs`). Calls seen from actions: `PlayAsync`, `PauseAsync`, `SkipAsync`, `PreviousAsync`, `SetVolumeAsync`, `SeekAsync`, `SetShuffleAsync`, `SetRepeatAsync`, `TransferPlaybackAsync`, `GetDevicesAsync`, `GetNowPlayingAsync`, `GetQueueAsync`, `RequestTrackAsync`, `AddToQueueAsync`, `RetractRequestAsync`, `RemoveAllFromRequesterAsync`, `PlayTrackOnceAsync`.

Counts (Grep of `ActionType => "..."`): 22 `music_*` actions (all in `MusicControlActions.cs`), 15 `song_*` and `playlist_add` actions (one file each), 37 in total. One more call site (`PlayTrackOnceAsync`, `MusicControlActions.cs:348`) has an action whose name my pattern did not match: `?`. REST: 31 routes. Script: 2 grants, `music.queue` (tier `tos`, side effect) and `music.nowPlaying` (tier `low`) (`ScriptCapabilityBroker.cs:48-49`). Automation REST: 0 music routes. Stream Deck: `music_` prefix reachable (22 actions), `song_*` and `playlist_add` not (`StreamDeckActions.cs:28`).

## Rows: playback control (REST key in brackets)

| id | owner method | REST | Pipe | Auto | Script | Deck |
|---|---|---|---|---|---|---|
| music.pause | `PauseAsync` | S `POST music/pause` [queue:moderate] | D `music_pause`, `song_pause` (duplicate) | M | M | S `music_pause` only |
| music.resume | `PlayAsync` | S `POST music/resume` [queue:moderate] | D `music_play`, `song_resume` (duplicate) | M | M | S `music_play` only |
| music.play_pause (toggle) | `PauseAsync` / `PlayAsync` | M | S `music_play_pause` | M | M | S |
| music.skip | `SkipAsync` | S `POST music/skip` [queue:moderate] | D `music_next`, `song_skip` (duplicate, see R5) | M | M | S `music_next` only |
| music.previous | `PreviousAsync` | S `POST music/previous` [queue:moderate] | D `music_previous`, `song_previous` (duplicate) | M | M | S `music_previous` only |
| music.volume.set | `SetVolumeAsync` | S `PUT music/volume` [remote:control] | D `music_set_volume`, `song_volume` (duplicate) | M | M | S `music_set_volume` only |
| music.volume.step / mute | `SetVolumeAsync` | M | S `music_volume_up`, `music_volume_down`, `music_volume_mute` | M | M | S |
| music.seek | `SeekAsync` | S `POST music/seek` [remote:control] | S `music_seek` | M | M | S |
| music.shuffle.set | `SetShuffleAsync` | S `PATCH music/shuffle` | S `music_set_shuffle`, `music_toggle_shuffle` | M | M | S |
| music.repeat.set | `SetRepeatAsync` | S `PATCH music/repeat` | S `music_set_repeat`, `music_cycle_repeat` | M | M | S |
| music.device.transfer | `TransferPlaybackAsync` | S `POST music/transfer` | S `music_transfer_device` | M | M | S |
| music.device.list | `GetDevicesAsync` | S `GET music/devices` | M (read inside actions only) | M | M | M |
| music.play_context | (not read) | S `POST music/play-context` | M | M | M | M |

## Rows: queue and requests

| id | owner method | REST | Pipe | Auto | Script | Deck |
|---|---|---|---|---|---|---|
| music.request.add | `RequestTrackAsync` / `AddToQueueAsync` | S `POST music/queue` [request:submit] | S `song_request`, `song_request_favorite` | M | S `music.queue` (side effect, tier `tos`) | M |
| music.queue.get | `GetQueueAsync` | S `GET music/queue` [queue:read] | S `song_queue` | M | D `music.queue` also queues; read path `?` | M |
| music.now_playing.get | `GetNowPlayingAsync` | S `GET music/now-playing` | S `song_current` | M | S `music.nowPlaying` | M |
| music.queue.remove | (not read) | S `DELETE music/queue/{position}` | M | M | M | M |
| music.queue.move / promote | (not read) | S 2 routes | M | M | M | M |
| music.queue.ban_track | (not read) | S `POST .../ban` | D `song_ban` (current track, then skip) | M | M | M |
| music.queue.remove_by_requester | `RemoveAllFromRequesterAsync` | S `POST .../remove-by-requester` | S `song_clear_requester` | M | M | M |
| music.queue.retract_own (!wrong) | `RetractRequestAsync` | M | S `song_wrong` | M | M | M |
| music.requests_open.set | (not read) | S `PUT .../requests-open` | S `song_queue_open`, `song_queue_close` | M | M | M |
| music.blocked_track.list / add / remove | (not read) | S 3 routes | D `song_ban` covers add only | M | M | M |

## Rows: library, config, history

| id | REST | Pipe | Script |
|---|---|---|---|
| music.library.save / unsave / toggle | M | S `music_save_track`, `music_unsave_track`, `music_toggle_saved` | M |
| music.playlist.add / remove track | M | S `music_add_to_playlist`, `music_remove_from_playlist`, `playlist_add` (second add path: duplicate?) | M |
| music.playlist.list | S `GET music/playlists` (key `library:write` on a read: R6 oddity) | M | M |
| music.artist.follow / unfollow | M | S `music_follow_artist`, `music_unfollow_artist` | M |
| music.config.get / update / defaults | S 3 routes [config:read, write] | M | M |
| music.history.get, top_requesters.get | S 2 routes [config:read] | M | M |
| music.sr_page_token.get / rotate | S 2 routes [token:read, rotate] | M | M |

Chat built-ins (`MusicBuiltins.cs`, `BanSongBuiltin.cs`): `!skip` read in R5. Others `?`. Auto, Deck, UI cells for the library rows: `?` or M by rule.

## Events
Not read in this draft. Whether `SkipAsync`, request add or track change emit domain events, and which events reach script, overlay and webhook: `?`.

## Differences (R5 first pass)
1. **Eight duplicate action pairs** (`song_*` against `music_*`) for pause, resume, skip, previous, volume, plus the `playlist_add` against `music_add_to_playlist`. Same owner call, different names and behavior (`song_skip` posts English chat text). Per plan: one id, one owner. Severity: medium.
2. **Stream Deck reach splits the pairs by prefix**, not by meaning: the `music_` copy works, the `song_` copy does not. Also all request and queue management actions (`song_request`, `song_queue_open`, `song_ban`...) are out of reach. High.
3. **Script reaches 2 direct members, plus all 37 music actions through `actions.invoke:<type>` (no allowlist; `R9-slice-list.md` D10).** So skip, pause and volume are reachable when they have an action; queue reads and management with no action are not. Original text follows: script reaches 2 of about 68 capabilities. `music.queue` is a request add under a read-sounding name (also a read of the queue? `?`). No skip, pause, volume or queue management. High.
4. **Automation REST has 0 music routes.** Reach only through Stream Deck action keys, and only for `music_*`. Medium.
5. **Permission key oddities (REST):** `GET music/playlists` needs `music:library:write`; `GET music/devices` needs `remote:control`; `GET music/history` needs `config:read`. Keys may be too strong for the verb. Severity: low; R6.
6. **REST misses what pipeline has:** library save, artist follow, playlist edit, play-pause toggle, queue retract. Pipeline misses what REST has: queue remove, move, promote, config, history, tokens, blocked-track list and remove. Both directions have gaps, so neither surface is the superset. High for the "same on every surface" goal.
7. **Volume has three action families** (set, step, mute) over one `SetVolumeAsync`. R7 question: one `music.volume.set` with absolute, relative and mute modes.

## Not read in this draft
IMusicService full method list and the REST controller bodies (owners for queue remove, move, promote, ban and config). Argument names and option sources per action (`device`, `playlist`, `provider` lists could be dropdowns from `GET music/devices` and `GET music/playlists`: autocomplete gap, `?` per action). Provider split (Spotify, YouTube): per-provider capability differences. The unmatched action behind `PlayTrackOnceAsync`. Events. Overlay and webhook surfaces.
