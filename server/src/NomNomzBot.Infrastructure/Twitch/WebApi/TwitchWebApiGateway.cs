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

using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch.WebApi;

namespace NomNomzBot.Infrastructure.Twitch.WebApi;

/// <inheritdoc />
public sealed class TwitchWebApiGateway(
    HttpClient http,
    IApplicationDbContext db,
    ITwitchWebTokenStore tokens,
    ITwitchWebCapabilityHealth health,
    TwitchWebCallBudget budget,
    ILogger<TwitchWebApiGateway> logger
) : ITwitchWebApiGateway
{
    public static readonly Uri Endpoint = new("https://gql.twitch.tv/gql");

    /// <summary>The public client id of Twitch's own web page, which the web API expects.</summary>
    public const string WebClientId = "kimne78kx3ncx6brgo4mv6wki5h1ko";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private const string Unavailable = "This Twitch chat feature is not available right now.";

    public async Task<Result<JsonElement>> CallAsync(
        Guid broadcasterId,
        TwitchWebOperation operation,
        IReadOnlyDictionary<string, string> variables,
        CancellationToken cancellationToken = default
    )
    {
        TwitchWebOperationDefinition definition = TwitchWebCatalogue.Operations[operation];
        if (definition.GuardedByBrowserCheck)
            return await BrokenAsync(
                broadcasterId,
                definition,
                TwitchWebBrokenReasons.BrowserCheck,
                cancellationToken
            );

        string? channelId = await db
            .Channels.Where(channel => channel.Id == broadcasterId)
            .Select(channel => channel.TwitchChannelId)
            .FirstOrDefaultAsync(cancellationToken);
        if (channelId is null)
            return Result.Failure<JsonElement>("This channel has no Twitch account.", "NOT_FOUND");

        Result<string> token = await tokens.ReadAsync(broadcasterId, cancellationToken);
        if (token.IsFailure)
            return Result.Failure<JsonElement>(token.ErrorMessage, token.ErrorCode);

        if (!budget.TryTake(broadcasterId))
            return Result.Failure<JsonElement>(
                "Too many Twitch chat feature calls. Try again in a minute.",
                "RATE_LIMITED"
            );

        Dictionary<string, string> allVariables = new(variables) { ["channelID"] = channelId };
        Answer answer = await SendAsync(definition, allVariables, token.Value, cancellationToken);
        if (answer.FailureReason is { } reason)
            return await BrokenAsync(broadcasterId, definition, reason, cancellationToken);

        await health.RecordWorkingAsync(broadcasterId, definition.Capability, cancellationToken);
        return Result.Success(answer.Data);
    }

    public async Task<Result> ProbeAsync(
        Guid broadcasterId,
        string capability,
        CancellationToken cancellationToken = default
    ) =>
        await CallAsync(
            broadcasterId,
            TwitchWebCatalogue.Probes[capability],
            new Dictionary<string, string>(),
            cancellationToken
        );

    private async Task<Answer> SendAsync(
        TwitchWebOperationDefinition definition,
        Dictionary<string, string> variables,
        string token,
        CancellationToken cancellationToken
    )
    {
        using HttpRequestMessage request = new(HttpMethod.Post, Endpoint);
        request.Headers.TryAddWithoutValidation("Client-Id", WebClientId);
        request.Headers.TryAddWithoutValidation("Authorization", $"OAuth {token}");
        request.Content = JsonContent.Create(new { query = definition.Query, variables });

        try
        {
            using HttpResponseMessage response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return Answer.Failed(TwitchWebFailureReason.FromStatus(response.StatusCode));

            await using System.IO.Stream body = await response.Content.ReadAsStreamAsync(
                cancellationToken
            );
            using JsonDocument document = await JsonDocument.ParseAsync(
                body,
                cancellationToken: cancellationToken
            );
            return Read(document.RootElement, definition);
        }
        catch (HttpRequestException exception)
        {
            return NetworkFailure(definition, exception.GetType().Name);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return NetworkFailure(definition, "timeout");
        }
        catch (JsonException)
        {
            return Answer.Failed(TwitchWebBrokenReasons.ShapeChanged);
        }
    }

    private static Answer Read(JsonElement root, TwitchWebOperationDefinition definition)
    {
        if (
            root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("errors", out JsonElement errors)
            && errors.ValueKind == JsonValueKind.Array
            && errors.GetArrayLength() > 0
        )
            return Answer.Failed(TwitchWebFailureReason.FromErrors(errors));

        if (
            root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("data", out JsonElement data)
            || !TwitchWebAnswerShape.Matches(data, definition.ExpectedPaths)
        )
            return Answer.Failed(TwitchWebBrokenReasons.ShapeChanged);

        return Answer.Succeeded(data.Clone());
    }

    // Only the failure kind is logged: never the request, the answer body or the exception text.
    private Answer NetworkFailure(TwitchWebOperationDefinition definition, string kind)
    {
        logger.LogWarning(
            "Twitch web API call {Operation} did not complete: {Kind}",
            definition.Operation,
            kind
        );
        return Answer.Failed(TwitchWebBrokenReasons.Network);
    }

    private async Task<Result<JsonElement>> BrokenAsync(
        Guid broadcasterId,
        TwitchWebOperationDefinition definition,
        string reason,
        CancellationToken cancellationToken
    )
    {
        await health.RecordBrokenAsync(
            broadcasterId,
            definition.Capability,
            reason,
            cancellationToken
        );
        return Result.Failure<JsonElement>(Unavailable, "FEATURE_DISABLED", reason);
    }

    private readonly record struct Answer(JsonElement Data, string? FailureReason)
    {
        public static Answer Succeeded(JsonElement data) => new(data, FailureReason: null);

        public static Answer Failed(string reason) => new(default, reason);
    }
}
