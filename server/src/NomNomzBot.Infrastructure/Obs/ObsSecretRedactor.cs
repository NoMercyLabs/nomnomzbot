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

using System.Text.Json.Nodes;
using NomNomzBot.Application.Obs.Dtos;

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>
/// Hides the stream key, password and bearer token in an OBS answer before it leaves the server.
/// Both transports hand nested objects back as raw JSON strings, so the settings are parsed, masked and re-written.
/// </summary>
internal static class ObsSecretRedactor
{
    private const string SettingsField = "streamServiceSettings";
    private const string Hidden = "[hidden]";
    private static readonly string[] SecretKeys = ["key", "password", "bearer_token"];

    public static ObsResponse Redact(ObsResponse response)
    {
        if (response.ResponseData?.GetValueOrDefault(SettingsField) is not string raw)
            return response;

        Dictionary<string, object?> data = new(response.ResponseData);
        data[SettingsField] = MaskSettings(raw);
        return response with { ResponseData = data };
    }

    public static IReadOnlyList<ObsResponse> Redact(IReadOnlyList<ObsResponse> responses) =>
        responses.Select(Redact).ToList();

    private static string MaskSettings(string raw)
    {
        if (TryParse(raw) is not JsonObject settings)
            return Hidden;

        foreach (string key in SecretKeys.Where(settings.ContainsKey))
            settings[key] = Hidden;
        return settings.ToJsonString();
    }

    private static JsonNode? TryParse(string raw)
    {
        try
        {
            return JsonNode.Parse(raw);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
