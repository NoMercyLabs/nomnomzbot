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

using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.MediaPop;
using NomNomzBot.Infrastructure.Stage;
using NomNomzBot.Infrastructure.Stream.Clips;

namespace NomNomzBot.Infrastructure.Content.Widgets;

/// <summary>
/// The immutable per-widget metadata for one first-party overlay widget. <c>SourceCode</c> is NOT here — it is
/// read at seed time from the embedded SFC asset keyed by <see cref="Key"/>. This is the single source of truth
/// for the first-party catalogue: both <see cref="FirstPartyWidgetCatalogueSeeder"/> (which seeds the gallery
/// rows) and <see cref="WidgetSettingsSchemaProvider"/> (which authors the typed settings schema) read it, so a
/// key + its default settings can never drift between the two.
/// </summary>
public sealed record FirstPartyWidgetDefinition(
    string Key,
    string Name,
    string Description,
    Dictionary<string, object> DefaultSettings,
    List<string> DefaultEventSubscriptions,
    ObsBrowserSource ObsSetup
)
{
    /// <summary>
    /// Translation key of the display name, derived from <see cref="Key"/> so the pair can never drift from the
    /// entry. <see cref="Name"/> stays as the English fallback for a client that does not know the key.
    /// </summary>
    public string NameKey => $"widget.gallery.{Key}.name";

    /// <summary>Translation key of the description (see <see cref="NameKey"/>).</summary>
    public string DescriptionKey => $"widget.gallery.{Key}.description";
}

/// <summary>
/// The first-party overlay widgets shipped in-repo (widgets-overlays.md). Each declares its <c>key</c>, display
/// metadata, the settings keys + defaults its Vue <c>cfg</c> honours, and the event topics it subscribes to by
/// default. Kept as one static list so the seeder and the settings-schema provider share exactly one definition.
/// </summary>
public static class FirstPartyWidgetCatalogue
{
    /// <summary>
    /// Natural keys of catalogue entries that are actually channel-owned system surfaces (widgets-overlays.md
    /// §1.2), not browsable/installable gallery items — <c>tts_caption</c> and <c>alerts</c> are each provisioned
    /// automatically by <c>IWidgetService.EnsureSystemWidgetAsync</c> the moment their owner page (TTS / Alerts
    /// &amp; Events) needs them, never chosen from the gallery. The third system surface in §1.2 (Sound) has no
    /// distinct catalogue entry yet, so it is not listed here. The <c>WidgetGalleryItem</c> rows still exist (the
    /// seeder still upserts them, and <c>EnsureSystemWidgetAsync</c> looks each up by natural key) — this set only
    /// excludes them from the user-facing browse/search listing.
    /// </summary>
    public static readonly IReadOnlyCollection<string> SystemSurfaceNaturalKeys =
    [
        "tts_caption",
        // The stage: full-screen one-off effects (run across, confetti, shake, flash) a command or pipeline triggers.
        StageSurface.WidgetKey,
        // The media pop: any picture, GIF or clip a reward or command pipeline shows, placed per step.
        MediaPopSurface.WidgetKey,
        WidgetKeyAliases.Audio,
        WidgetKeyAliases.MusicPlayer,
        "alerts",
        // The media share player: without it no approved clip or video plays on stream.
        "media_share",
    ];

    /// <summary>Every Twitch + supporter alert type the alerts widget and ticker default to listening for.</summary>
    public static readonly string[] SupporterAndTwitchEvents =
    [
        "follow",
        "subscription",
        "resub",
        "gift",
        "cheer",
        "raid",
        "supporter.tip",
        "supporter.membership",
        "supporter.merch",
        "supporter.charity",
    ];

    /// <summary>What the two alert surfaces offer in their settings: the alerts and a chat voice trigger.</summary>
    public static readonly string[] AlertSurfaceEvents =
    [
        .. SupporterAndTwitchEvents,
        "voice_trigger",
    ];

    /// <summary>
    /// A visual overlay at its own smallest real size: the page lays out inside the browser source, anchored to a
    /// corner, an edge or the centre of that source with a 4 px margin (so the card's shadow is not clipped), and its
    /// widths are fixed pixel values, never a share of a 1920 x 1080 screen. A source made earlier at 1920 x 1080
    /// still looks right: the widget stays in the same corner, edge or centre, at its natural size. OBS audio
    /// control stays off: none plays sound. Shutdown stays off: OBS would unload the page while hidden, so it would
    /// miss events and lose what it holds (a queue, a round, a rolling window, the chat so far).
    /// </summary>
    private static ObsBrowserSource Overlay(int width, int height) =>
        new(width, height, false, false);

    /// <summary>
    /// The overlays whose content really spans the screen, so their source is the whole 1920 x 1080 canvas: the
    /// emote wall floats emotes the full screen height, the stage runs text and confetti edge to edge, the drop
    /// game drops parachutes down the screen onto a ground that spans its width, and the raid recap and the
    /// starting, break and ending scenes are full scenes whose type sizes follow the 1920 x 1080 frame. Every other drawing widget declares a smaller size.
    /// </summary>
    private static readonly ObsBrowserSource FullCanvas = new(1920, 1080, false, false);

    /// <summary>
    /// A source that only plays sound and draws nothing: 1 x 1 (its root fills the source and the optional
    /// indicator is 12 px). OBS audio control is ticked so the sound reaches the stream's mixer. Shutdown stays off:
    /// a shut-down source stops playing and listening.
    /// </summary>
    private static readonly ObsBrowserSource SoundOnly = new(1, 1, true, false);

    /// <summary>
    /// The overlays that draw and play sound: the TTS Caption shows the words and plays the spoken message itself,
    /// and Media Share plays the video's own sound, so OBS audio control is ticked. Shutdown stays off for the same
    /// reason as the rest.
    /// </summary>
    private static ObsBrowserSource OverlayWithSound(int width, int height) =>
        new(width, height, true, false);

    /// <summary>The setting every widget that draws carries: which look of the overlay theme it wears.</summary>
    public const string ThemeSettingKey = "overlayTheme";

    /// <summary>The looks in <c>Content/Widgets/Theme/overlay-theme.css</c>; the first is the default.</summary>
    public static readonly IReadOnlyList<string> Themes = ["sticker", "ink", "print", "classic"];

    /// <summary>
    /// The one main color of each look, the value its <c>--nnz-accent</c> (or, for print, <c>--nnz-surface</c>) holds in
    /// <c>overlay-theme.css</c>. The color setting changes exactly this variable, and its default is the main color of
    /// the default look, so the picker shows the real color. The overlay SDK holds the same table; a test keeps the
    /// two equal.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> ThemeMainColors = new Dictionary<
        string,
        string
    >
    {
        ["sticker"] = "#ff2d6f",
        ["ink"] = "#c8ff2e",
        ["print"] = "#d4ff3a",
        ["classic"] = "#9146ff",
    };

    /// <summary>The color setting every widget with an accent carries.</summary>
    public const string AccentSettingKey = "accentColor";

    /// <summary>Where the overlay sits in its browser source: one of <see cref="Anchors"/>.</summary>
    public const string AnchorSettingKey = "anchor";

    /// <summary>The distance in pixels between the overlay and the browser source edge it is anchored to.</summary>
    public const string EdgeOffsetSettingKey = "edgeOffset";

    /// <summary>
    /// The four side margins in pixels. Each replaces the edge distance on its own side; an empty value keeps it.
    /// </summary>
    public static readonly IReadOnlyList<string> MarginSettingKeys =
    [
        "marginTop",
        "marginRight",
        "marginBottom",
        "marginLeft",
    ];

    /// <summary>The size of the overlay in percent of its natural size.</summary>
    public const string ScaleSettingKey = "scale";

    /// <summary>
    /// The browser source width the overlay is drawn for on a 1920x1080 canvas (read only). OBS gets it times the
    /// canvas height / 1080; the page itself never zooms.
    /// </summary>
    public const string DesignWidthSettingKey = "designWidth";

    /// <summary>The browser source height the overlay is drawn for (read only).</summary>
    public const string DesignHeightSettingKey = "designHeight";

    /// <summary>
    /// The effective setting (read only) that tells the OBS resize to leave the source width alone: the overlay
    /// spans whatever width the streamer gave it.
    /// </summary>
    public const string KeepSourceWidthSettingKey = "keepSourceWidth";

    /// <summary>The nine places an overlay can sit in its browser source.</summary>
    public static readonly IReadOnlyList<string> Anchors =
    [
        "top-left",
        "top",
        "top-right",
        "left",
        "center",
        "right",
        "bottom-left",
        "bottom",
        "bottom-right",
    ];

    /// <summary>The distance from the source edge every overlay starts with, so a card's shadow is not clipped.</summary>
    public const int DefaultEdgeOffset = 4;

    /// <summary>The scale in percent every overlay starts with.</summary>
    public const int DefaultScale = 100;

    public const int MinScale = 50;
    public const int MaxScale = 200;

    /// <summary>Every shipped widget. Its settings, theme and layout included, are the ones its own code declares.</summary>
    public static readonly IReadOnlyList<FirstPartyWidgetDefinition> All =
    [
        new(
            Key: "alerts",
            // The card is up to 600 wide and a sticker alert lands at a random spot in the middle band of the source.
            ObsSetup: Overlay(1280, 720),
            Name: "Alerts",
            Description: "Shows an alert for each follow, sub, cheer and raid, one at a time.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("alerts"),
            DefaultEventSubscriptions: [.. AlertSurfaceEvents]
        ),
        new(
            Key: "goal_bar",
            // One 520 px card (drawn at 1.45x) holding a title row, the bar and a foot line.
            ObsSetup: Overlay(780, 180),
            Name: "Goal Bar",
            Description: "A bar that fills up toward your follower, sub or bits goal.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("goal_bar"),
            DefaultEventSubscriptions: ["goal", "follow", "subscription", "gift", "cheer"]
        ),
        new(
            Key: "labels",
            // One tilted pill with a 26 px line of text, room for a 25-character name.
            ObsSetup: Overlay(640, 120),
            Name: "Labels",
            Description: "One live number or name, such as your latest follower or sub count.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("labels"),
            DefaultEventSubscriptions:
            [
                "follow",
                "subscription",
                "resub",
                "gift",
                "cheer",
                "goal",
                "count",
            ]
        ),
        new(
            Key: "drop_game",
            // Full screen: the theme pack's 1920x1080 stage scales to the source. One widget, two game types.
            ObsSetup: FullCanvas,
            Name: "Drop Game",
            Description: "Viewers type !drop and try to land on the target.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("drop_game"),
            DefaultEventSubscriptions: ["game.lobby", "game.running", "game.resolved"]
        ),
        new(
            Key: "raffle",
            // One 720 px card (1.45x) with a header and a wrapping roster of entrants.
            ObsSetup: Overlay(1070, 420),
            Name: "Raffle",
            Description: "Shows who joined the raffle, the pot, and the winner.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("raffle"),
            DefaultEventSubscriptions: ["game.lobby", "game.running", "game.resolved"]
        ),
        new(
            Key: "event_ticker",
            // A one-line bar that fills its source; the width is only the length of the scroll lane.
            ObsSetup: Overlay(1280, 110),
            Name: "Event Ticker",
            Description: "A scrolling line of your latest follows, subs and cheers.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("event_ticker"),
            DefaultEventSubscriptions: [.. AlertSurfaceEvents]
        ),
        new(
            Key: "chat_box",
            // The size FirstPartyWidgetObsSizing gives at the default settings. Width: the 630 px chat width, 14 px
            // beside it and the 4 px edge distance. Height: 5 messages of 154 px, plus the padding.
            ObsSetup: Overlay(666, 796),
            Name: "Chat Box",
            Description: "Your chat on stream, with emotes, badges and name colors.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("chat_box"),
            DefaultEventSubscriptions:
            [
                "ChatMessage",
                "ChatMessageEnriched",
                "ChatCleared",
                "MessageDeleted",
                "UserMessagesCleared",
            ]
        ),
        new(
            Key: "now_playing",
            // The default pill (art, a marquee title, artist, requester) is at most 440 px wide (1.45x).
            ObsSetup: Overlay(680, 170),
            Name: "Now Playing",
            Description: "Shows the song that plays now. Hidden while nothing plays.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("now_playing"),
            DefaultEventSubscriptions: ["music.nowPlaying", "track_saved_changed"]
        ),
        new(
            Key: "sr_queue",
            // One card as wide as the Now Playing card (616 px), with a heading and the default 5 rows.
            ObsSetup: Overlay(680, 408),
            Name: "SR Queue",
            Description: "The next requested songs. Hidden while the queue is empty.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("sr_queue"),
            DefaultEventSubscriptions: ["sr_queue"]
        ),
        new(
            Key: "media_share",
            // Its root fills the source: a 480p video frame (854 x 480) plus the title line below it.
            ObsSetup: OverlayWithSound(854, 520),
            Name: "Media Share",
            Description: "Plays the clips and videos viewers shared, after you approve them.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("media_share"),
            DefaultEventSubscriptions: ["media_share_command"]
        ),
        new(
            Key: ShoutoutClipPlayer.WidgetKey,
            // Its card fills the source: a 480p video frame (854 x 480) plus the title and credit lines below it.
            ObsSetup: OverlayWithSound(854, 560),
            Name: "Shoutout Clip",
            Description: "Plays a random clip of the channel you shout out with !soclip, with credit to its maker.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf(ShoutoutClipPlayer.WidgetKey),
            DefaultEventSubscriptions: [ShoutoutClipPlayer.EventType]
        ),
        new(
            Key: WidgetKeyAliases.Audio,
            ObsSetup: SoundOnly,
            Name: "Bot Audio",
            Description: "Plays sound clips. Keep \"Control audio via OBS\" on.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf(WidgetKeyAliases.Audio),
            DefaultEventSubscriptions: ["tts_speak"]
        ),
        new(
            Key: WidgetKeyAliases.MusicPlayer,
            ObsSetup: SoundOnly,
            Name: "Music Player",
            Description: "Plays Spotify and YouTube music. Keep \"Control audio via OBS\" on.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf(WidgetKeyAliases.MusicPlayer),
            DefaultEventSubscriptions: ["now_playing"]
        ),
        new(
            Key: "tts_caption",
            // One pill up to 700 px wide (1.45x) with a caption of up to three lines.
            ObsSetup: OverlayWithSound(1040, 200),
            Name: "TTS Caption",
            Description: "Plays spoken messages and shows their text. Keep \"Control audio via OBS\" on.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("tts_caption"),
            DefaultEventSubscriptions: ["tts_speak"]
        ),
        new(
            Key: StageSurface.WidgetKey,
            // Full screen: effects run edge to edge, fall the whole height and flash the whole frame.
            ObsSetup: FullCanvas,
            Name: "Stage",
            Description: "A full-screen layer for effects like confetti, a shake or a flash.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf(StageSurface.WidgetKey),
            DefaultEventSubscriptions: [StageSurface.EventType]
        ),
        new(
            Key: MediaPopSurface.WidgetKey,
            // Full screen: a pop is placed anywhere on the source by pixels. A clip may carry sound, so OBS audio control is ticked.
            ObsSetup: OverlayWithSound(1920, 1080),
            Name: "Media Pop",
            Description: "Shows your pictures, GIFs and clips, placed and sized the way you want.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf(MediaPopSurface.WidgetKey),
            DefaultEventSubscriptions: [MediaPopSurface.EventType]
        ),
        new(
            Key: "poll_prediction",
            // One 340 px card (1.45x) with a title and up to five choice bars.
            ObsSetup: Overlay(520, 520),
            Name: "Poll / Prediction",
            Description: "Shows the votes of a running poll or prediction.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("poll_prediction"),
            DefaultEventSubscriptions:
            [
                "poll_begin",
                "poll_progress",
                "poll_end",
                "prediction_begin",
                "prediction_progress",
                "prediction_lock",
                "prediction_end",
            ]
        ),
        new(
            Key: "redemption_alert",
            // One tilted pill up to 600 px wide (1.45x) with an avatar, a title and two sub lines.
            ObsSetup: Overlay(900, 220),
            Name: "Redemption Alert",
            Description: "Shows who redeemed which channel point reward.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("redemption_alert"),
            DefaultEventSubscriptions: ["reward_redeemed"]
        ),
        new(
            Key: "countdown_timer",
            // One centered card: a label chip over a 52 px HH:MM:SS readout.
            ObsSetup: Overlay(440, 190),
            Name: "Countdown / Timer",
            Description: "A countdown for \"starting soon\" or \"be right back\".",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("countdown_timer"),
            DefaultEventSubscriptions: []
        ),
        new(
            Key: "emote_wall",
            // Full screen: emotes float up or rain down the whole screen height.
            ObsSetup: FullCanvas,
            Name: "Emote Wall",
            Description: "Emotes from chat float across the screen.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("emote_wall"),
            DefaultEventSubscriptions: ["ChatMessage"]
        ),
        new(
            Key: "custom_data",
            // One small card: a label chip, a 38 px value, and for the gauge a bar with its bounds.
            ObsSetup: Overlay(260, 230),
            Name: "Custom Data",
            Description: "Shows a live value you send in, such as your heart rate.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("custom_data"),
            DefaultEventSubscriptions: ["custom.heartrate"]
        ),
        new(
            Key: "recent_followers",
            // One 300 px card (1.45x) with a heading and the default 5 rows.
            ObsSetup: Overlay(460, 370),
            Name: "Recent Followers",
            Description: "A list of your newest followers.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("recent_followers"),
            DefaultEventSubscriptions: ["follow"]
        ),
        new(
            Key: "sub_train",
            // One pill: the line "Sub train. All aboard." and the count.
            ObsSetup: Overlay(420, 100),
            Name: "Sub Train",
            Description: "Counts subs that come in quickly after each other.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("sub_train"),
            DefaultEventSubscriptions: ["subscription", "resub", "gift"]
        ),
        new(
            Key: "socials",
            // One tilted pill: a platform chip and a 20 px handle.
            ObsSetup: Overlay(600, 100),
            Name: "Socials",
            Description: "Shows your social accounts, one after the other.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("socials"),
            DefaultEventSubscriptions: []
        ),
        new(
            Key: "top_cheerers",
            // One 300 px card (1.45x) with a heading and the default 5 rows.
            ObsSetup: Overlay(460, 370),
            Name: "Top Cheerers",
            Description: "The viewers who cheered the most bits this stream.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("top_cheerers"),
            DefaultEventSubscriptions: ["cheer"]
        ),
        new(
            Key: "raid_recap",
            // Full screen: a whole scene (credits roll or card grid) whose type sizes follow the 1920 x 1080 frame.
            ObsSetup: FullCanvas,
            Name: "Raid Recap",
            Description: "End credits of your stream, shown when you raid out.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("raid_recap"),
            DefaultEventSubscriptions: ["raid_recap.show"]
        ),
        new(
            Key: "lucky_feather",
            // A banner pill stacked over a holder pill, centered at the bottom.
            ObsSetup: Overlay(760, 200),
            Name: "Lucky Feather",
            Description: "Shows who holds the Lucky Feather and announces every steal.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("lucky_feather"),
            DefaultEventSubscriptions: []
        ),
        new(
            Key: "scene_starting",
            // Full screen: a whole scene that fills the canvas behind its card.
            ObsSetup: FullCanvas,
            Name: "Starting Soon",
            Description: "A full-screen start scene with a countdown.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("scene_starting"),
            DefaultEventSubscriptions: []
        ),
        new(
            Key: "scene_brb",
            // Full screen: a whole scene that fills the canvas behind its card.
            ObsSetup: FullCanvas,
            Name: "Be Right Back",
            Description: "A full-screen scene for your breaks.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("scene_brb"),
            DefaultEventSubscriptions: []
        ),
        new(
            Key: "scene_ending",
            // Full screen: a whole scene that fills the canvas behind its card.
            ObsSetup: FullCanvas,
            Name: "Stream Ending",
            Description: "A full-screen scene to thank your viewers at the end.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("scene_ending"),
            DefaultEventSubscriptions: []
        ),
        new(
            Key: "camera_frame",
            // A 480 x 270 opening, and on each side a 12 px band, a 5 px border and room for the shadow.
            ObsSetup: Overlay(552, 342),
            Name: "Camera Frame",
            Description: "A frame around your camera, with your name on it.",
            DefaultSettings: FirstPartyWidgetSettings.DefaultsOf("camera_frame"),
            DefaultEventSubscriptions: []
        ),
    ];

    /// <summary>
    /// Keeps an overlay where it is when its saved settings are older than the layout settings. Without a saved anchor
    /// it sits at its old <c>position</c> setting, else at the place the widget starts with. Without a saved edge
    /// distance it keeps <see cref="DefaultEdgeOffset"/>, also when the shipped code now starts with another one.
    /// </summary>
    public static void KeepPlace(
        string? naturalKey,
        IDictionary<string, object> saved,
        IDictionary<string, object> effective
    )
    {
        if (
            Find(naturalKey) is not { } widget
            || TextOf(widget.DefaultSettings, AnchorSettingKey) is not { } place
        )
            return;

        if (TextOf(saved, AnchorSettingKey) is null)
            effective[AnchorSettingKey] =
                TextOf(saved, "position") ?? TextOf(effective, AnchorSettingKey) ?? place;
        if (
            widget.DefaultSettings.ContainsKey(EdgeOffsetSettingKey)
            && TextOf(saved, EdgeOffsetSettingKey) is null
            && TextOf(effective, EdgeOffsetSettingKey)
                == TextOf(widget.DefaultSettings, EdgeOffsetSettingKey)
        )
            effective[EdgeOffsetSettingKey] = DefaultEdgeOffset;
    }

    // A saved value comes back from the database as a JSON element; a saved null gives an empty text.
    private static string? TextOf(IDictionary<string, object> settings, string key) =>
        settings.TryGetValue(key, out object? value)
        && Convert.ToString(value) is { Length: > 0 } text
            ? text
            : null;

    /// <summary>
    /// The entry for a gallery natural key; a retired key resolves to its canonical entry, and a key the catalogue
    /// does not hold (a custom widget, a community submission) gives null.
    /// </summary>
    public static FirstPartyWidgetDefinition? Find(string? naturalKey) =>
        All.FirstOrDefault(w => w.Key == WidgetKeyAliases.Canonical(naturalKey));
}
