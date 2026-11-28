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

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// The permission each pipeline action needs on top of "may edit pipelines". Every registered action is either in
/// <see cref="ByAction"/> or in <see cref="OpenToModerators"/>; a test fails when a new action is in neither.
/// </summary>
public static class ActionPermissionKeys
{
    private const string ObsBroadcast = "obs:control:broadcast";
    private const string Obs = "obs:control";

    public static readonly IReadOnlyDictionary<string, string> ByAction = new Dictionary<
        string,
        string
    >(StringComparer.OrdinalIgnoreCase)
    {
        ["obs_streaming"] = ObsBroadcast,
        ["obs_recording"] = ObsBroadcast,
        ["obs_request"] = ObsBroadcast,
        ["obs_request_batch"] = ObsBroadcast,
        ["obs_call_vendor"] = ObsBroadcast,
        // A hotkey can start or stop the stream.
        ["obs_hotkey"] = ObsBroadcast,
        ["obs_replay_buffer"] = Obs,
        ["obs_virtual_cam"] = Obs,
        ["obs_switch_scene"] = Obs,
        ["obs_set_preview_scene"] = Obs,
        ["obs_set_source"] = Obs,
        ["obs_filter"] = Obs,
        ["obs_transition"] = Obs,
        ["obs_input_mute"] = Obs,
        ["obs_input_volume"] = Obs,
        ["obs_media"] = Obs,
        ["obs_refresh_browser"] = Obs,
        ["obs_screenshot"] = Obs,
        ["obs_save_replay"] = Obs,
        ["obs_create_scene"] = Obs,
        ["obs_add_browser_source"] = Obs,
        ["start_raid"] = "live-ops:raids:write",
        ["send_whisper"] = "chat:whisper:send",
        ["send_webhook"] = "webhooks:outbound:write",
        ["send_discord_notification"] = "discord:config:write",
        ["permit"] = "permit:issue",
        ["unpermit"] = "permit:issue",
        ["whitelist"] = "roles:manage",
        ["unwhitelist"] = "roles:manage",
    };

    /// <summary>An action that needs a permission only when a parameter is used.</summary>
    public static readonly IReadOnlyList<(
        string Action,
        string Parameter,
        string Key
    )> ByParameter =
    [
        ("set_stream_info", "labels_on", "channel:ccl:write"),
        ("set_stream_info", "labels_off", "channel:ccl:write"),
        ("set_stream_info", "branded_content", "channel:brandedcontent:write"),
    ];

    public static readonly IReadOnlySet<string> OpenToModerators = new HashSet<string>(
        (
            "pick_from_list post_quote vts_load_model vts_trigger_hotkey vts_set_expression vts_move_model "
            + "vts_color_tint vts_request require_tier jar_contribute play_game deduct_currency check_balance "
            + "grant_currency schedule_pipeline set_counter adjust_counter send_message send_reply announce "
            + "song_queue music_play music_pause music_play_pause music_next music_previous play_track_once "
            + "music_set_volume music_volume_up music_volume_down music_volume_mute music_seek "
            + "music_set_shuffle music_toggle_shuffle music_set_repeat music_cycle_repeat "
            + "music_transfer_device music_save_track music_unsave_track music_toggle_saved "
            + "music_add_to_playlist music_remove_from_playlist music_follow_artist music_unfollow_artist "
            + "song_volume song_clear_requester song_request_favorite song_resume song_ban playlist_add "
            + "song_current song_wrong song_request song_previous song_queue_open song_queue_close "
            + "song_skip song_pause timeout delete_message ban media_playback submit_media stop wait "
            + "return_value continue wait_for_event break run_pipeline set_variable stop_sound play_sound "
            + "set_viewer_data adjust_viewer_data clear_viewer_data open_giveaway draw_giveaway "
            + "enter_giveaway play_tts scene_reserve tts_set_voice tts_clear_voice tts_synthesize "
            + "scene_release run_code redemption_fulfill redemption_refund set_stream_info "
            + "wait_until_raid_fires shoutout stage_effect start_live_game cancel_live_game set_pronoun "
            + "widget_event show_raid_recap"
        ).Split(' '),
        StringComparer.OrdinalIgnoreCase
    );
}
