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

using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NomNomzBot.Infrastructure.CustomCode;

/// <summary>
/// The request a script's standard <c>fetch</c> sends through the <c>http.fetch</c> grant: the method, the headers
/// and the body, read from the options JSON the sandbox passes as the second argument. The answer goes back as an
/// envelope (status, status text, final URL, headers, body as base64), so any status reaches the script, as in
/// the web standard.
/// </summary>
internal sealed partial class ScriptFetchRequest
{
    private static readonly HashSet<string> ForbiddenMethods = new(StringComparer.Ordinal)
    {
        "CONNECT",
        "TRACE",
        "TRACK",
    };

    private ScriptFetchRequest(
        HttpMethod method,
        IReadOnlyList<KeyValuePair<string, string>> headers,
        byte[]? body
    )
    {
        Method = method;
        Headers = headers;
        Body = body;
    }

    private HttpMethod Method { get; }
    private IReadOnlyList<KeyValuePair<string, string>> Headers { get; }
    private byte[]? Body { get; }

    /// <summary>The bytes this request sends besides its URL, counted against the run's egress cap.</summary>
    internal long ByteCount =>
        (Body?.Length ?? 0)
        + Headers.Sum(h => Encoding.UTF8.GetByteCount(h.Key) + Encoding.UTF8.GetByteCount(h.Value));

    /// <summary>Reads the options JSON. Returns the reason it is refused, or null with the request set.</summary>
    internal static string? TryParse(string json, out ScriptFetchRequest? request)
    {
        request = null;
        JObject options;
        try
        {
            options = JObject.Parse(json);
        }
        catch (JsonReaderException)
        {
            return "http.fetch options must be a JSON object.";
        }

        string method = (options.Value<string>("method") ?? "GET").ToUpperInvariant();
        if (!MethodToken().IsMatch(method) || ForbiddenMethods.Contains(method))
            return $"http.fetch cannot send the method '{method}'.";

        List<KeyValuePair<string, string>> headers = [];
        foreach (JToken pair in options["headers"] as JArray ?? [])
        {
            if (pair is not JArray { Count: 2 } entry)
                return "http.fetch headers must be pairs of a name and a value.";
            headers.Add(new((string)entry[0]!, (string)entry[1]!));
        }

        byte[]? body = null;
        string? bodyBase64 = options.Value<string>("bodyBase64");
        if (bodyBase64 is not null)
        {
            if (method is "GET" or "HEAD")
                return $"A {method} request cannot have a body.";
            try
            {
                body = Convert.FromBase64String(bodyBase64);
            }
            catch (FormatException)
            {
                return "http.fetch body must be base64.";
            }
        }

        request = new(new(method), headers, body);
        return null;
    }

    /// <summary>The message to send. A content header on a request without a body is dropped.</summary>
    internal HttpRequestMessage ToMessage(Uri uri)
    {
        HttpRequestMessage message = new(Method, uri);
        if (Body is not null)
            message.Content = new ByteArrayContent(Body);
        foreach ((string name, string value) in Headers)
        {
            if (!message.Headers.TryAddWithoutValidation(name, value))
                message.Content?.Headers.TryAddWithoutValidation(name, value);
        }
        return message;
    }

    /// <summary>The envelope the sandbox turns into a <c>Response</c>.</summary>
    internal static string Envelope(
        HttpResponseMessage response,
        Uri requested,
        byte[] body,
        int length
    )
    {
        JArray headers = [];
        foreach (
            (string name, IEnumerable<string> values) in response.Headers.Concat(
                response.Content.Headers
            )
        )
            headers.Add(new JArray(name.ToLowerInvariant(), string.Join(", ", values)));

        return new JObject
        {
            ["status"] = (int)response.StatusCode,
            ["statusText"] = response.ReasonPhrase ?? "",
            ["url"] = (response.RequestMessage?.RequestUri ?? requested).AbsoluteUri,
            ["headers"] = headers,
            ["bodyBase64"] = Convert.ToBase64String(body, 0, length),
        }.ToString(Formatting.None);
    }

    [GeneratedRegex("^[!#$%&'*+.^_`|~0-9A-Z-]+$")]
    private static partial Regex MethodToken();
}
