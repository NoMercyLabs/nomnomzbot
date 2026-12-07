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

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NomNomzBot.Domain.Moderation.ChatSafety;

namespace NomNomzBot.Infrastructure.Platform.Security;

/// <summary>
/// The last stop before text leaves for Twitch, Kick, YouTube or Discord. A write whose text holds
/// <see cref="BannableSpeech"/> never leaves: the caller gets a 422. It rides the HttpClient, so chat,
/// announcements, whispers, titles, polls and calls nobody has written yet are all covered.
/// </summary>
public sealed class BannableSpeechHandler(
    SplitSpeechMemory splitSpeech,
    ILogger<BannableSpeechHandler> logger
) : DelegatingHandler
{
    public const string RefusalMessage =
        "The bot did not send this: it holds words that can get the account banned.";

    private const string NeutralReason = "Removed by a moderator";

    // These send words to Twitch to have them blocked or checked. Nobody sees them in chat.
    private static readonly string[] WordListPaths =
    [
        "/moderation/blocked_terms",
        "/moderation/enforcements/status",
    ];

    private static readonly string[] ChatLineFields = ["message", "content", "messageText"];

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        if (request.Content?.Headers.ContentType?.MediaType != "application/json")
            return await base.SendAsync(request, cancellationToken);

        string path = request.RequestUri?.AbsolutePath ?? string.Empty;
        if (WordListPaths.Any(path.EndsWith))
            return await base.SendAsync(request, cancellationToken);

        string json = await request.Content.ReadAsStringAsync(cancellationToken);
        if (Parse(json) is not JContainer body)
            return await base.SendAsync(request, cancellationToken);

        List<JValue> texts = [.. body.Descendants().OfType<JValue>().Where(IsText)];

        // A ban must still happen when the moderator quotes the slur as the reason.
        List<JValue> reasons =
        [
            .. texts.Where(text => FieldOf(text) == "reason" && IsBannable(text)),
        ];
        foreach (JValue reason in reasons)
            reason.Value = NeutralReason;
        if (reasons.Count > 0)
            request.Content = new StringContent(
                body.ToString(Formatting.None),
                System.Text.Encoding.UTF8,
                "application/json"
            );

        if (texts.Any(IsBannable) || CompletesSplitSpeech(path, body, texts))
        {
            // The text itself stays out of the log.
            logger.LogWarning(
                "Refused an outbound {Method} {Path}: the text can get the account banned",
                request.Method,
                path
            );
            return new(HttpStatusCode.UnprocessableEntity)
            {
                RequestMessage = request,
                Content = JsonContent.Create(new { message = RefusalMessage }),
            };
        }

        return await base.SendAsync(request, cancellationToken);
    }

    private bool CompletesSplitSpeech(string path, JContainer body, List<JValue> texts)
    {
        JValue? line = texts.Find(text => ChatLineFields.Contains(FieldOf(text)));
        if (line is null)
            return false;

        string? room = (string?)(
            body.SelectToken("$..broadcaster_id")
            ?? body.SelectToken("$..broadcaster_user_id")
            ?? body.SelectToken("$..liveChatId")
        );
        return splitSpeech.Completes($"{path}|{room}", (string)line!);
    }

    private static bool IsBannable(JValue text) => BannableSpeech.IsIn((string?)text);

    // An id or an encoded picture is random characters, not speech.
    private static bool IsText(JValue value) =>
        value.Type == JTokenType.String
        && !FieldOf(value).EndsWith("id", StringComparison.OrdinalIgnoreCase)
        && !FieldOf(value).EndsWith("ids", StringComparison.OrdinalIgnoreCase)
        && !((string)value!).StartsWith("data:", StringComparison.Ordinal);

    /// <summary>The name of the field that holds the value; a value in a list has the name of its list.</summary>
    private static string FieldOf(JValue value) =>
        value.Ancestors().OfType<JProperty>().FirstOrDefault()?.Name ?? string.Empty;

    private static JToken? Parse(string json)
    {
        try
        {
            using JsonTextReader reader = new(new StringReader(json))
            {
                // A date stays the text it was.
                DateParseHandling = DateParseHandling.None,
            };
            return JToken.ReadFrom(reader);
        }
        catch (JsonReaderException)
        {
            return null;
        }
    }
}
