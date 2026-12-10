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

using System.Collections.Specialized;
using System.Globalization;
using System.Web;

namespace NomNomzBot.Infrastructure.Obs.Recovery;

/// <summary>
/// Reads the widget id out of a browser-source address that points at the bot's widget page
/// (<c>/overlay?widgetId=...&amp;token=...</c>, see <c>WidgetService.BuildOverlayUrl</c>). The host is not
/// compared: the address a streamer pastes into OBS carries whatever origin they reach the bot on, so the page
/// path and the widget id decide.
/// </summary>
internal static class ObsWidgetSourceAddress
{
    private const string WidgetPagePath = "/overlay";

    public static bool TryGetWidgetId(string address, out Guid widgetId)
    {
        widgetId = Guid.Empty;
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? uri))
            return false;

        string path = uri.AbsolutePath.TrimEnd('/');
        if (!path.Equals(WidgetPagePath, StringComparison.OrdinalIgnoreCase))
            return false;

        string? value = HttpUtility.ParseQueryString(uri.Query)["widgetId"];
        return Guid.TryParse(value, out widgetId);
    }

    /// <summary>
    /// The address with <c>canvasHeight</c> set to the OBS canvas height. The widget page sizes its text from it,
    /// so a 1440p canvas gets 1440p text instead of a 1080p page stretched up. Other parameters are kept.
    /// </summary>
    public static string WithCanvasHeight(string address, int canvasHeight)
    {
        if (canvasHeight <= 0 || !Uri.TryCreate(address, UriKind.Absolute, out Uri? uri))
            return address;

        NameValueCollection query = HttpUtility.ParseQueryString(uri.Query);
        query["canvasHeight"] = canvasHeight.ToString(CultureInfo.InvariantCulture);
        UriBuilder builder = new(uri) { Query = query.ToString() };
        return builder.Uri.AbsoluteUri;
    }
}
