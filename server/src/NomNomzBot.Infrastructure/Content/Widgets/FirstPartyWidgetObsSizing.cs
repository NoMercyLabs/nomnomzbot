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

using System.Globalization;
using System.Text.Json;
using NomNomzBot.Application.Widgets.Dtos;

namespace NomNomzBot.Infrastructure.Content.Widgets;

/// <summary>
/// The browser source size an overlay needs for its saved settings. The catalogue declares the smallest size at
/// the default settings; a setting that changes how much the overlay draws (the number of chat messages, the
/// number of rows or choices) or how large it draws (the scale) changes the size by the amount its CSS adds.
/// One place computes it, so the dashboard and the OBS install read the same answer.
/// </summary>
public static class FirstPartyWidgetObsSizing
{
    /// <summary>
    /// Pixels one chat message adds to the chat box at the 1.45 card weight of the theme. A message is a 30 px name row
    /// and the text, with 8 px padding above and below, a 4 px border on each side (the sticker look), and text at
    /// 1.5 times the font size; messages wrap, so the text is counted as 1.5 lines on average. Plus the 16 px gap
    /// to the next one. At the default font size of 16: (1.5 lines x 1.5 x 16 + 30 + 16 + 8 + 16) x 1.45 = 154 px.
    /// </summary>
    private const double ChatLineChrome = 30 + 16 + 8 + 16;
    private const double ChatAverageLines = 1.5;
    private const double ChatLineHeight = 1.5;

    /// <summary>A theme card draws one design pixel as 1.45 px (<c>--nnz-u</c> on <c>.nnz-card</c>).</summary>
    private const double CardWeight = 1.45;

    /// <summary>The bottom padding and the shadow of the chat column, in px.</summary>
    private const double ChatColumnExtra = 12 * CardWeight + 8;

    /// <summary>
    /// A list row at the card weight of the theme: a 24 px number plus 12 px padding, plus the 5 px gap to the next row.
    /// (24 + 12 + 5) x 1.45 = 60 px.
    /// </summary>
    private const int RowPx = 60;

    /// <summary>A poll choice: 8 px margin, a 17.5 px label row, 4 px gap and an 18 px bar, at the card weight: 69 px.</summary>
    private const int PollChoicePx = 69;

    private const string ChatBoxKey = "chat_box";
    private const string EventTickerKey = "event_ticker";
    private const string FullWidthKey = "fullWidth";
    private const string CameraFrameKey = "camera_frame";
    private const string WidthKey = "width";
    private const string HeightKey = "height";
    private const string ChatWidthKey = "chatWidth";
    private const int MinChatWidth = 360;

    /// <summary>The room beside a chat line for its border and shadow (chat_box.vue, the list's padding).</summary>
    private const int ChatSidePadding = 14;

    /// <summary>The most rows the list settings accept (the settings form's maximum).</summary>
    private const int MaxListRows = 50;
    private const string MaxMessagesKey = "maxMessages";
    private const string FontSizeKey = "fontSize";
    private const string CountKey = "count";
    private const string LayoutKey = "layout";
    private const string ProgressBarKey = "showProgressBar";
    private const string MaxChoicesKey = "maxChoices";
    private const int DefaultRows = 5;
    private const int DefaultFontSize = 16;

    /// <summary>
    /// True when the overlay spans whatever width its browser source has (the full-width event ticker), so a
    /// settings change must not overwrite the width the streamer gave the source in OBS.
    /// </summary>
    public static bool KeepsSourceWidth(
        FirstPartyWidgetDefinition definition,
        IReadOnlyDictionary<string, object> saved
    ) =>
        definition.Key == EventTickerKey
        && (Flag(saved, FullWidthKey) ?? Flag(definition.DefaultSettings, FullWidthKey) ?? true);

    /// <summary>The size for <paramref name="definition"/> with the settings a streamer saved (an absent key means its default).</summary>
    public static ObsBrowserSource For(
        FirstPartyWidgetDefinition definition,
        IReadOnlyDictionary<string, object> saved
    )
    {
        ObsBrowserSource basis = definition.ObsSetup;
        int height = definition.Key switch
        {
            ChatBoxKey => ChatBoxHeight(definition, saved),
            "sr_queue" or "recent_followers" or "top_cheerers" => basis.Height
                + (Rows(definition, saved, CountKey, MaxListRows) - DefaultRows) * RowPx,
            CameraFrameKey => basis.Height + Grown(definition, saved, HeightKey),
            "poll_prediction" => basis.Height
                + (Rows(definition, saved, MaxChoicesKey, DefaultRows) - DefaultRows)
                    * PollChoicePx,
            _ => basis.Height,
        };
        int width = definition.Key switch
        {
            CameraFrameKey => basis.Width + Grown(definition, saved, WidthKey),
            _ => basis.Width,
        };
        bool placed = definition.DefaultSettings.ContainsKey(
            FirstPartyWidgetCatalogue.ScaleSettingKey
        );
        double scale = placed ? Scale(saved) : 1.0;
        (double extraWidth, double extraHeight) = placed ? MarginGrowth(definition, saved) : (0, 0);
        double exactHeight =
            MusicCardSourceHeight(definition, saved, scale)
            ?? Math.Max(1, height) * scale + extraHeight;

        double exactWidth =
            WidthFromSettings(definition, saved, scale) ?? width * scale + extraWidth;

        return basis with
        {
            Width = Math.Max(1, (int)Math.Ceiling(exactWidth)),
            Height = Math.Max(1, (int)Math.Ceiling(exactHeight)),
        };
    }

    /// <summary>
    /// The inverse of <see cref="For"/> for the width: the setting a streamer's resize in OBS stands for. Null
    /// when the overlay's width is not a setting (or the ticker spans the source), and when the source already has
    /// the width the saved settings compute, so the resize the bot itself made is never written back.
    /// </summary>
    public static IReadOnlyDictionary<string, object>? SettingsForSourceWidth(
        FirstPartyWidgetDefinition definition,
        IReadOnlyDictionary<string, object> saved,
        int sourceWidth
    )
    {
        bool isChat = definition.Key == ChatBoxKey;
        if (!isChat && (definition.Key != EventTickerKey || KeepsSourceWidth(definition, saved)))
            return null;
        if (For(definition, saved).Width == sourceWidth)
            return null;

        (double right, double left) = Margins(definition, saved, 1, 3);
        double drawn = sourceWidth - right - left;
        if (!isChat)
            return new Dictionary<string, object>
            {
                [WidthKey] = Math.Max(1, (int)Math.Round(drawn)),
            };

        bool placed = definition.DefaultSettings.ContainsKey(
            FirstPartyWidgetCatalogue.ScaleSettingKey
        );
        double scale = placed ? Scale(saved) : 1.0;

        return new Dictionary<string, object>
        {
            [ChatWidthKey] = Math.Max(
                MinChatWidth,
                (int)Math.Round(drawn / scale - 2 * ChatSidePadding)
            ),
        };
    }

    // The overlays whose width the streamer types in: what they draw plus the two side margins. The ticker's
    // width is screen pixels; a chat line and the 14 px beside it grow with the scale. Null for every other overlay.
    private static double? WidthFromSettings(
        FirstPartyWidgetDefinition definition,
        IReadOnlyDictionary<string, object> saved,
        double scale
    )
    {
        double? drawn = definition.Key switch
        {
            ChatBoxKey => (
                Math.Max(MinChatWidth, SavedOrDefault(definition, saved, ChatWidthKey))
                + 2 * ChatSidePadding
            ) * scale,
            EventTickerKey when !KeepsSourceWidth(definition, saved) => SavedOrDefault(
                definition,
                saved,
                WidthKey
            ),
            _ => null,
        };
        if (drawn is not { } width)
            return null;

        (double right, double left) = Margins(definition, saved, 1, 3);

        return width + right + left;
    }

    // How much bigger than its start value the streamer made a size setting; the catalogue size holds the start value.
    private static int Grown(
        FirstPartyWidgetDefinition definition,
        IReadOnlyDictionary<string, object> saved,
        string key
    ) =>
        (int)
            Math.Ceiling(
                SavedOrDefault(definition, saved, key)
                    - (Number(definition.DefaultSettings, key) ?? 0)
            );

    private static double SavedOrDefault(
        FirstPartyWidgetDefinition definition,
        IReadOnlyDictionary<string, object> saved,
        string key
    ) => Number(saved, key) ?? Number(definition.DefaultSettings, key) ?? 0;

    // The stacked music cards: the card as drawn plus its two margins. Null for every other overlay.
    private static double? MusicCardSourceHeight(
        FirstPartyWidgetDefinition definition,
        IReadOnlyDictionary<string, object> saved,
        double scale
    )
    {
        string? theme = Text(saved, FirstPartyWidgetCatalogue.ThemeSettingKey);
        double? card = definition.Key switch
        {
            "sr_queue" => MusicCardHeight.Queue(
                theme,
                Rows(definition, saved, CountKey, MaxListRows)
            ),
            "now_playing" => MusicCardHeight.NowPlaying(
                theme,
                (Text(saved, LayoutKey) ?? Text(definition.DefaultSettings, LayoutKey)) == "card",
                Flag(saved, ProgressBarKey) ?? true
            ),
            _ => null,
        };
        if (card is not { } cardHeight)
            return null;

        double reach = MusicCardHeight.ShadowReach(theme, scale);
        (double top, double bottom) = Margins(definition, saved, 0, 2);

        return cardHeight * scale + Math.Max(top, reach) + Math.Max(bottom, reach);
    }

    // The catalogue size holds the default edge distance on every side. A side margin, or a changed edge
    // distance where a side has no margin, moves the box by the difference; margins are screen pixels, so they
    // are not scaled.
    private static (double Width, double Height) MarginGrowth(
        FirstPartyWidgetDefinition definition,
        IReadOnlyDictionary<string, object> saved
    )
    {
        double defaultEdge = DefaultEdge(definition);
        (double right, double left) = Margins(definition, saved, 1, 3);
        (double top, double bottom) = Margins(definition, saved, 0, 2);

        return (right + left - 2 * defaultEdge, top + bottom - 2 * defaultEdge);
    }

    private static double DefaultEdge(FirstPartyWidgetDefinition definition) =>
        Number(definition.DefaultSettings, FirstPartyWidgetCatalogue.EdgeOffsetSettingKey)
        ?? FirstPartyWidgetCatalogue.DefaultEdgeOffset;

    // Two sides by their index in MarginSettingKeys, with the same rule as the SDK: a negative or empty margin
    // keeps the edge distance, a margin stops at 2000.
    private static (double First, double Second) Margins(
        FirstPartyWidgetDefinition definition,
        IReadOnlyDictionary<string, object> saved,
        int first,
        int second
    )
    {
        double edge =
            Number(saved, FirstPartyWidgetCatalogue.EdgeOffsetSettingKey)
            ?? DefaultEdge(definition);
        double Side(int index) =>
            Number(saved, FirstPartyWidgetCatalogue.MarginSettingKeys[index]) switch
            {
                >= 0 and { } margin => Math.Min(margin, 2000),
                _ => edge,
            };

        return (Side(first), Side(second));
    }

    private static string? Text(IReadOnlyDictionary<string, object> settings, string key) =>
        settings.TryGetValue(key, out object? value) switch
        {
            true => value switch
            {
                string text => text,
                JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
                _ => null,
            },
            false => null,
        };

    private static bool? Flag(IReadOnlyDictionary<string, object> settings, string key) =>
        settings.TryGetValue(key, out object? value) switch
        {
            true => value switch
            {
                bool flag => flag,
                JsonElement { ValueKind: JsonValueKind.True } => true,
                JsonElement { ValueKind: JsonValueKind.False } => false,
                _ => null,
            },
            false => null,
        };

    private static int ChatBoxHeight(
        FirstPartyWidgetDefinition definition,
        IReadOnlyDictionary<string, object> saved
    )
    {
        // Past 5 messages the box stays as it is and drops the oldest line.
        int messages = Rows(definition, saved, MaxMessagesKey, DefaultRows);
        // A bigger font shows fewer lines in the same box; the box never grows for it.
        double fontSize = Math.Min(Number(saved, FontSizeKey) ?? DefaultFontSize, DefaultFontSize);
        double perMessage = Math.Ceiling(
            (ChatAverageLines * ChatLineHeight * fontSize + ChatLineChrome) * CardWeight
        );

        return (int)Math.Ceiling(messages * perMessage + ChatColumnExtra);
    }

    private static int Rows(
        FirstPartyWidgetDefinition definition,
        IReadOnlyDictionary<string, object> saved,
        string key,
        int most
    )
    {
        double? savedValue = Number(saved, key);
        double fallback = Number(definition.DefaultSettings, key) ?? DefaultRows;

        return Math.Clamp((int)Math.Round(savedValue ?? fallback), 1, most);
    }

    private static double Scale(IReadOnlyDictionary<string, object> saved)
    {
        double percent =
            Number(saved, FirstPartyWidgetCatalogue.ScaleSettingKey)
            ?? FirstPartyWidgetCatalogue.DefaultScale;

        return Math.Clamp(
                percent,
                FirstPartyWidgetCatalogue.MinScale,
                FirstPartyWidgetCatalogue.MaxScale
            ) / 100.0;
    }

    // A saved number is a JsonElement when it came from the database and a CLR number when it was authored in code.
    private static double? Number(IReadOnlyDictionary<string, object> settings, string key) =>
        settings.TryGetValue(key, out object? value) ? NumberOf(value) : null;

    private static double? NumberOf(object value)
    {
        return value switch
        {
            JsonElement { ValueKind: JsonValueKind.Number } element => element.GetDouble(),
            JsonElement { ValueKind: JsonValueKind.String } element
                when double.TryParse(
                    element.GetString(),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out double parsed
                ) => parsed,
            IConvertible convertible and not string => convertible.ToDouble(
                CultureInfo.InvariantCulture
            ),
            _ => null,
        };
    }
}
