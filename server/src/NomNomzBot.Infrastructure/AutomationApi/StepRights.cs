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

namespace NomNomzBot.Infrastructure.AutomationApi;

/// <summary>
/// The rights the maker of an automation key must hold now before that key runs a step: the same right the
/// dashboard asks for the same thing. A step listed under more than one right needs all of them. Only the
/// automation API asks this; pipelines, scripts and overlays run as the streamer.
/// </summary>
/// <remarks>
/// A right that every viewer holds never stands here: it would let a key outlive the role of its maker.
/// </remarks>
internal static class StepRights
{
    private static readonly (string Right, string[] Steps)[] StepsByRight =
    [
        (
            "pipelines:write",
            [
                "adjust_counter",
                "break",
                "continue",
                "lookup_user",
                "pick_from_list",
                "require_tier",
                "return_value",
                "run_pipeline",
                "schedule_pipeline",
                "set_counter",
                "set_variable",
                "stop",
                "wait",
                "wait_for_event",
                "wait_until_raid_fires",
            ]
        ),
        ("code:script:author", ["run_code"]),
        ("webhooks:outbound:write", ["send_webhook"]),
        ("commands:write", ["switch_builtin", "switch_command"]),
        ("chattriggers:write", ["switch_chat_trigger"]),
        ("voicetriggers:write", ["switch_voice_trigger"]),
        ("timers:write", ["switch_timer"]),
        ("feature:write", ["switch_feature"]),
        ("engagement:write", ["switch_greetings"]),
        ("dashboard:replay", ["replay_activity"]),
        ("picklists:write", ["change_pick_list"]),
        // A VIP may write quotes on the dashboard. A key asks for a moderator, as for every other step.
        ("quotes:delete", ["add_quote", "delete_quote", "edit_quote"]),
        (
            "chat:send",
            [
                "post_quote",
                "send_message",
                "send_random_message",
                "send_reply",
                "send_whisper",
                "set_chat_color",
            ]
        ),
        ("chat:announce", ["announce"]),
        ("chatpolls:write", ["end_chat_poll", "start_chat_poll"]),
        ("moderation:ban", ["ban", "timeout"]),
        ("moderation:unban", ["unban"]),
        ("moderation:warn", ["warn"]),
        ("moderation:delete_message", ["clear_chat", "delete_message"]),
        ("moderation:note:write", ["add_viewer_note", "report_viewer"]),
        ("moderation:queue:resolve", ["answer_held_message"]),
        ("moderation:unbanrequest:resolve", ["answer_unban_request"]),
        ("moderation:escalation:write", ["reset_escalation"]),
        ("moderation:automod:twitch:manage", ["set_automod_level"]),
        ("moderation:blocklist:write", ["set_blocked_term"]),
        ("moderation:chat:settings:write", ["set_chat_mode"]),
        ("moderation:moderator:write", ["set_moderator"]),
        ("moderation:shieldmode:write", ["set_shield_mode"]),
        ("moderation:suspicioususer:write", ["set_standing", "set_suspicious"]),
        ("moderation:vip", ["set_vip"]),
        ("moderation:shoutout", ["dismiss_shoutout_suggestion", "set_auto_shoutout", "shoutout"]),
        ("community:trust:write", ["set_trust"]),
        ("spam:lockdown:manage", ["end_lockdown", "extend_lockdown", "start_lockdown"]),
        ("spam:detections:manage", ["restore_follow_bots", "undo_spam_catch"]),
        ("permit:issue", ["permit", "unpermit"]),
        ("roles:manage", ["unwhitelist", "whitelist"]),
        (
            "viewerdata:write",
            [
                "adjust_viewer_data",
                "clear_viewer_data",
                "delete_viewer_data",
                "set_pronoun",
                "set_viewer_data",
            ]
        ),
        (
            "economy:account:adjust",
            [
                "adjust_currency",
                "check_balance",
                "deduct_currency",
                "grant_currency",
                "jar_contribute",
                "jar_withdraw",
                "purchase_item",
                "transfer_currency",
            ]
        ),
        ("economy:account:freeze", ["freeze_wallet"]),
        ("economy:catalog:refund", ["refund_purchase"]),
        ("economy:games:write", ["play_game", "switch_game"]),
        ("games:session:start", ["start_live_game"]),
        ("games:session:cancel", ["cancel_live_game"]),
        (
            "giveaways:write",
            [
                "close_giveaway",
                "draw_giveaway",
                "enter_giveaway",
                "open_giveaway",
                "redraw_giveaway",
            ]
        ),
        ("reward:manage", ["redemption_timer", "reward_update"]),
        ("reward:redemption:fulfill", ["redemption_fulfill"]),
        ("reward:redemption:refund", ["redemption_refund"]),
        ("live-ops:ads:write", ["run_ad", "snooze_ad"]),
        ("live-ops:clips:write", ["clip_to_youtube", "create_clip"]),
        ("live-ops:marker:create", ["create_marker"]),
        ("live-ops:polls:write", ["end_poll", "start_poll"]),
        ("live-ops:predictions:write", ["end_prediction", "start_prediction"]),
        ("live-ops:raids:write", ["cancel_raid", "start_raid"]),
        (
            "guest-star:write",
            [
                "guest_star_invite",
                "guest_star_session",
                "guest_star_settings",
                "guest_star_slot",
                "guest_star_slot_settings",
            ]
        ),
        ("channel:title:write", ["set_stream_info"]),
        ("channel:game:write", ["set_stream_info"]),
        ("channel:tags:write", ["set_stream_info"]),
        ("discord:config:write", ["send_discord_message", "send_discord_notification"]),
        ("discord:optin:write", ["discord_role"]),
        ("discord:role:write", ["discord_role_button"]),
        (
            "widget:write",
            [
                "set_overlay_color",
                "set_widget_setting",
                "show_raid_recap",
                "stage_effect",
                "switch_widget",
                "widget_event",
            ]
        ),
        (
            "media:moderate",
            [
                "media_move",
                "media_playback",
                "media_remove",
                "media_review",
                "show_media",
                "submit_media",
            ]
        ),
        ("media:write", ["switch_media_share"]),
        ("sounds:write", ["play_sound", "set_audio_mix", "stop_sound", "switch_sound"]),
        ("tts:voice:test", ["play_tts", "tts_synthesize"]),
        ("tts:playback:control", ["scene_release", "scene_reserve", "tts_playback"]),
        ("tts:queue:review", ["tts_review"]),
        ("tts:uservoice:write", ["tts_clear_voice", "tts_set_voice"]),
        (
            "music:queue:moderate",
            [
                "play_track_once",
                "playlist_add",
                "song_ban",
                "song_clear_requester",
                "song_current",
                "song_move",
                "song_pause",
                "song_previous",
                "song_promote",
                "song_queue",
                "song_queue_close",
                "song_queue_open",
                "song_remove",
                "song_request",
                "song_request_favorite",
                "song_restore",
                "song_resume",
                "song_skip",
                "song_unban",
                "song_volume",
                "song_wrong",
            ]
        ),
        (
            "music:control:write",
            [
                "music_add_to_playlist",
                "music_cycle_repeat",
                "music_follow_artist",
                "music_next",
                "music_pause",
                "music_play",
                "music_play_pause",
                "music_play_playlist",
                "music_previous",
                "music_remove_from_playlist",
                "music_save_track",
                "music_seek",
                "music_set_repeat",
                "music_set_shuffle",
                "music_set_volume",
                "music_toggle_saved",
                "music_toggle_shuffle",
                "music_transfer_device",
                "music_unfollow_artist",
                "music_unsave_track",
                "music_volume_down",
                "music_volume_mute",
                "music_volume_up",
            ]
        ),
        // A hotkey or a raw request that touches the broadcast is caught per call by ObsBroadcastRequests.
        (
            "obs:control",
            [
                "obs_add_browser_source",
                "obs_create_scene",
                "obs_filter",
                "obs_hotkey",
                "obs_input_mute",
                "obs_input_sync",
                "obs_input_volume",
                "obs_media",
                "obs_refresh_browser",
                "obs_replay_buffer",
                "obs_request",
                "obs_save_replay",
                "obs_screenshot",
                "obs_set_preview_scene",
                "obs_set_source",
                "obs_show_nested_scene",
                "obs_switch_scene",
                "obs_transition",
                "obs_virtual_cam",
            ]
        ),
        (
            "obs:control:broadcast",
            ["obs_call_vendor", "obs_recording", "obs_request_batch", "obs_streaming"]
        ),
        (
            "vts:control",
            [
                "vts_color_tint",
                "vts_load_model",
                "vts_move_model",
                "vts_request",
                "vts_set_expression",
                "vts_trigger_hotkey",
            ]
        ),
    ];

    private static readonly ILookup<string, string> RightsByStep = StepsByRight
        .SelectMany(entry => entry.Steps.Select(step => (Step: step, entry.Right)))
        .ToLookup(pair => pair.Step, pair => pair.Right, StringComparer.OrdinalIgnoreCase);

    /// <summary>Every right in this table, for the test that each one exists and is no viewer right.</summary>
    internal static IReadOnlyList<string> AllRights { get; } =
    [.. StepsByRight.Select(entry => entry.Right)];

    /// <summary>The rights a step needs, all of them. Empty for a step without a line here: refuse it.</summary>
    internal static IReadOnlyList<string> Of(string actionType) => [.. RightsByStep[actionType]];
}
