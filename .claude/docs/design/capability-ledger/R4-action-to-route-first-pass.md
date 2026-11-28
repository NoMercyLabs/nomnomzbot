# R4: pipeline action to REST route, first pass (name match, not verified)

Built 2026-11-28. Method: a scratch script split each of the 125 action types into words and looked for REST route ids from `R2-rest-ledger.md` (996 ids) that contain all the words. I read the output and kept only pairs where the verb and the noun agree. This is a name match. I did not open any controller or service, so each pair is `?` until the owner method is read. States: pair = same capability by name; none = no route id matched by name.

## Pairs I accept as likely the same capability (47 actions, counted by script)
| action | REST route id | note |
|---|---|---|
| `announce` | `chat.announce` | |
| `send_message` | `chat.send_message` | `viewer_chat.send_message` is a third door (R5 chat trace) |
| `delete_message` | `chat.delete_message` | |
| `ban` | `moderation.ban_user` | `community.ban_user` also exists: two REST doors |
| `shoutout` | `moderation.shoutout` | |
| `permit` | `permits.grant_capability`, `permits.grant_role` | one action, two routes |
| `open_giveaway` | `giveaways.open` | |
| `draw_giveaway` | `giveaways.draw` | `giveaways.redraw` has no action |
| `jar_contribute` | `savings_jars.contribute` | |
| `play_game` | `games.play` | |
| `redemption_fulfill` | `rewards.fulfill_redemption` | |
| `redemption_refund` | `rewards.refund_redemption` | |
| `music_pause`, `song_pause` | `music.pause` | two actions, one route |
| `song_resume` | `music.resume` | |
| `music_previous`, `song_previous` | `music.previous` | two actions, one route |
| `song_skip` | `music.skip` | `music_next` has no route by name (probably the same) |
| `music_seek` | `music.seek` | |
| `music_set_repeat` | `music.set_repeat` | |
| `music_set_shuffle` | `music.set_shuffle` | |
| `music_set_volume`, `song_volume` | `music.set_volume` | volume up, down and mute: no route |
| `obs_call_vendor` | `obs.call_vendor` | |
| `obs_hotkey` | `obs.trigger_hotkey` | |
| `obs_input_mute` | `obs.set_input_mute` | |
| `obs_input_volume` | `obs.set_input_volume` | |
| `obs_recording` | `obs.set_recording` | |
| `obs_refresh_browser` | `obs.refresh_browser_input` | |
| `obs_replay_buffer` | `obs.set_replay_buffer` | |
| `obs_request_batch` | `obs.raw_request_batch` | |
| `obs_save_replay` | `obs.save_replay_buffer` | |
| `obs_screenshot` | `obs.capture_screenshot` | |
| `obs_set_preview_scene` | `obs.set_preview_scene` | |
| `obs_streaming` | `obs.set_streaming` | |
| `obs_switch_scene` | `obs.switch_scene` | |
| `obs_transition` | `obs.set_current_transition` | |
| `obs_virtual_cam` | `obs.set_virtual_cam` | |
| `set_stream_info` | `stream.update_stream_info` | |
| `start_raid` | `live_ops.start_raid` | |
| `set_viewer_data` | `viewer_data.set` | |
| `stop_sound` | `sound_clips.stop` | |
| `tts_set_voice`, `tts_clear_voice` | `tts_config.set_user_voice`, `tts_config.clear_user_voice` | |
| `widget_event` | `widget_test_event.fire` | test only, not the real emit (R5 open point) |
| `run_pipeline` | `pipelines.test_run_pipeline` | test run, likely not the same capability |
| `run_code` | `code_scripts.test_run` | test run, likely not the same |

## No route id matched by name (78 actions: 69 real actions plus 9 flow-control actions; exact rows in `R4-action-table.md`, generated, checked)
These actions have no REST twin by name. Each is either a real REST gap (a dashboard or token cannot do it) or a name mismatch I could not see. Not verified.

- **Music control (14):** `music_play`, `music_play_pause`, `music_next`, `music_volume_up`, `music_volume_down`, `music_volume_mute`, `music_toggle_shuffle`, `music_cycle_repeat`, `music_transfer_device`, `music_save_track`, `music_unsave_track`, `music_toggle_saved`, `music_add_to_playlist`, `music_remove_from_playlist`; plus `music_follow_artist`, `music_unfollow_artist`, `play_track_once`, `playlist_add`.
- **Song queue (9):** `song_ban`, `song_clear_requester`, `song_current`, `song_queue`, `song_queue_open`, `song_queue_close`, `song_request`, `song_request_favorite`, `song_wrong`.
- **OBS (7):** `obs_add_browser_source`, `obs_create_scene`, `obs_filter`, `obs_set_source`, `obs_media`, `obs_request`, and the scene build pair.
- **Chat and identity (8):** `send_reply`, `send_whisper`, `unpermit`, `whitelist`, `unwhitelist`, `set_pronoun` (REST has `pronouns.put_me`: probably a pair), `timeout`, `enter_giveaway`.
- **Economy and viewer data (7):** `grant_currency`, `deduct_currency`, `check_balance`, `adjust_viewer_data`, `clear_viewer_data`, `set_counter`, `adjust_counter` (REST has `currency.adjust`: likely the pair of grant and deduct).
- **Stream and games (6):** `start_live_game`, `cancel_live_game`, `wait_until_raid_fires`, `submit_media`, `media_playback`, `stage_effect`.
- **TTS and sound (6):** `play_tts`, `tts_synthesize`, `scene_reserve`, `scene_release`, `play_sound`, and `pick_from_list` / `post_quote` (no REST create-by-action twin by name).
- **Webhook, Discord, VTube Studio (8):** `send_webhook`, `send_discord_notification`, six `vts_*` actions.
- **Pure flow control (9, no REST twin expected):** `break`, `continue`, `stop`, `return_value`, `set_variable`, `wait`, `wait_for_event`, `schedule_pipeline`, `require_tier`.

(The counts in the bullets add up approximately; exact per-action table comes with the R7 names.)

## What this says
1. **Where an action and a route both exist, the keys differ** (`R6-join-actions.md`): the REST route is checked against its own key, the action is not.
2. **69 of 116 non-flow actions (59%) have no REST twin by name** (exact count from `gen-action-table.mjs`; the 9 flow-control actions need none). For the plan's "same on every surface" goal, a REST door is missing for them: music control beyond pause/skip, song queue management, OBS scene building, whisper, reply, whitelist, currency grant and deduct, VTube Studio, Discord notification. These are M in the REST column, not in the script column. Project rule: add, never remove.
3. **Several capabilities have two or three REST doors** (`ban_user` in two controllers, `send_message` in three). R7 merges them.

## Not done
Open each pair's controller and service to confirm. Fix the bullet totals into one exact per-action table (125 rows) with the R7 ids.
