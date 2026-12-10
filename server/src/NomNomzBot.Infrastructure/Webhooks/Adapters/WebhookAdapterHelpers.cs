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
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NomNomzBot.Infrastructure.Webhooks.Adapters;

/// <summary>Shared parsing for the inbound adapters: case-insensitive header lookup, form decode, and JSON flattening.</summary>
internal static class WebhookAdapterHelpers
{
    /// <summary>Case-insensitive header lookup (HTTP headers are case-insensitive regardless of the dispatcher's dict).</summary>
    public static string? GetHeader(IReadOnlyDictionary<string, string> headers, string name)
    {
        foreach (KeyValuePair<string, string> header in headers)
            if (string.Equals(header.Key, name, StringComparison.OrdinalIgnoreCase))
                return header.Value;
        return null;
    }

    /// <summary>Decodes an <c>application/x-www-form-urlencoded</c> body (Ko-fi sends a single <c>data</c> field).</summary>
    public static Dictionary<string, string> ParseForm(ReadOnlySpan<byte> body)
    {
        Dictionary<string, string> result = new(StringComparer.Ordinal);
        foreach (
            string pair in Encoding
                .UTF8.GetString(body)
                .Split('&', StringSplitOptions.RemoveEmptyEntries)
        )
        {
            int equals = pair.IndexOf('=');
            if (equals < 0)
            {
                result[Uri.UnescapeDataString(pair.Replace('+', ' '))] = string.Empty;
                continue;
            }
            string key = Uri.UnescapeDataString(pair[..equals].Replace('+', ' '));
            result[key] = Uri.UnescapeDataString(pair[(equals + 1)..].Replace('+', ' '));
        }
        return result;
    }

    /// <summary>
    /// Hard ceiling on flatten recursion — a deeply nested (or adversarially crafted) inbound payload must not
    /// be able to grow the call stack unbounded. Branches at or below this depth are truncated: the container
    /// itself is recorded as its serialized JSON instead of being recursed into further.
    /// </summary>
    private const int MaxFlattenDepth = 32;

    /// <summary>Flattens a JSON document into a dotted-key string→string bag; malformed JSON yields an empty bag.</summary>
    public static Dictionary<string, string> FlattenJson(string json)
    {
        Dictionary<string, string> variables = new(StringComparer.Ordinal);
        try
        {
            Flatten(JToken.Parse(json), string.Empty, variables, 0);
        }
        catch (JsonException)
        {
            // Malformed JSON — callers treat an empty bag / missing fields as a verification or parse failure.
        }
        return variables;
    }

    private static void Flatten(
        JToken token,
        string prefix,
        Dictionary<string, string> variables,
        int depth
    )
    {
        if (depth >= MaxFlattenDepth)
        {
            if (prefix.Length != 0)
                variables[prefix] = token.ToString(Formatting.None);
            return;
        }

        switch (token)
        {
            case JObject obj:
                foreach (JProperty property in obj.Properties())
                    Flatten(
                        property.Value,
                        prefix.Length == 0 ? property.Name : $"{prefix}.{property.Name}",
                        variables,
                        depth + 1
                    );
                break;
            case JArray array:
                for (int i = 0; i < array.Count; i++)
                    Flatten(array[i], $"{prefix}.{i}", variables, depth + 1);
                break;
            default:
                if (prefix.Length != 0)
                    variables[prefix] = ScalarText(token);
                break;
        }
    }

    /// <summary>
    /// Renders a scalar JSON value to its string form <b>culture-invariantly</b>. <see cref="JToken.ToString()"/>
    /// formats numbers with the current culture (e.g. <c>2,5</c> under a comma-decimal locale), which then
    /// mis-parses downstream; a serialization boundary must be locale-stable, so numbers/dates go through their
    /// invariant <see cref="IFormattable"/> form while strings pass through unchanged.
    /// </summary>
    private static string ScalarText(JToken token) =>
        token switch
        {
            JValue { Value: IFormattable formattable } => formattable.ToString(
                null,
                CultureInfo.InvariantCulture
            ),
            _ => token.ToString(),
        };
}
