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

using System.Text.Json;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Infrastructure.Obs.Recovery;

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>
/// The one check that decides whether the bot may write a widget into an OBS input with a given name. A name that
/// OBS does not know is free: the bot creates it. A name that OBS knows is the bot's to update only when it is a
/// browser source that already shows a NomNomzBot overlay; a camera, a capture, a text source or another page
/// belongs to the streamer and is never written. Both routes that place a widget use this block: the layout editor
/// before its batch runs, and the browser source upsert before it writes.
/// </summary>
internal static class ObsWidgetSourceGuard
{
    private const string BrowserSourceKind = "browser_source";

    /// <summary>The name the source gets: the one the person chose, or else the widget's own name.</summary>
    public static string NameFor(string? chosen, string widgetName) =>
        string.IsNullOrWhiteSpace(chosen) switch
        {
            true => widgetName,
            false => chosen.Trim(),
        };

    /// <summary>Sends one request to OBS for the channel being checked.</summary>
    internal delegate Task<Result<ObsResponse>> Send(ObsRequest request);

    /// <summary>
    /// Why the bot must not write the input; null when it may. <paramref name="inputList"/> is the
    /// <c>GetInputList</c> answer when the caller already has it, so it is not asked twice.
    /// </summary>
    public static async Task<string?> RefusalAsync(
        Send send,
        string inputName,
        ObsResponse? inputList = null
    )
    {
        ObsResponse list;
        if (inputList is { } known)
            list = known;
        else
        {
            Result<ObsResponse> listed = await send(new("GetInputList", null));
            if (listed.IsFailure || !listed.Value.Ok)
                return $"OBS did not list its inputs, so \"{inputName}\" was left alone.";
            list = listed.Value;
        }

        if (KindOf(list, inputName) is not { } kind)
            return null;
        if (kind != BrowserSourceKind)
            return $"OBS already has a source named \"{inputName}\" that is not a browser source, so it was left alone. Pick another name.";

        string? url = await UrlOfAsync(send, inputName);
        return ObsWidgetSourceAddress.TryGetWidgetId(url ?? "", out _) switch
        {
            true => null,
            false =>
                $"OBS already has a browser source named \"{inputName}\" that does not show a NomNomzBot overlay, so it was left alone. Pick another name.",
        };
    }

    private static string? KindOf(ObsResponse inputList, string inputName)
    {
        if (inputList.ResponseData?.GetValueOrDefault("inputs") is not string json)
            return null;

        using JsonDocument doc = JsonDocument.Parse(json);
        foreach (JsonElement input in doc.RootElement.EnumerateArray())
            if (
                input.TryGetProperty("inputName", out JsonElement name)
                && name.GetString() == inputName
            )
                return input.TryGetProperty("inputKind", out JsonElement kind) switch
                {
                    true => kind.GetString() ?? "",
                    false => "",
                };
        return null;
    }

    private static async Task<string?> UrlOfAsync(Send send, string inputName)
    {
        Result<ObsResponse> settings = await send(
            new("GetInputSettings", new Dictionary<string, object?> { ["inputName"] = inputName })
        );
        if (
            settings.IsFailure
            || !settings.Value.Ok
            || settings.Value.ResponseData?.GetValueOrDefault("inputSettings") is not string json
        )
            return null;

        using JsonDocument doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("url", out JsonElement url) switch
        {
            true => url.GetString(),
            false => null,
        };
    }
}
