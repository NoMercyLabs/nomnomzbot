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
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Resilience;
using NomNomzBot.Infrastructure.Platform.Transport;

namespace NomNomzBot.Infrastructure.Chat.Kick;

/// <summary>
/// <see cref="IKickApiClient"/> over api.kick.com/public/v1 (wire facts verified against live
/// docs.kick.com 2026-07-11). Same degradation contract as the YouTube twin: every transport/HTTP
/// failure becomes a typed <see cref="Result"/> (never throws), 401/403 map to <c>MISSING_SCOPE</c> so
/// an insufficient grant surfaces as a reauth need.
/// </summary>
public sealed class KickApiClient : IKickApiClient
{
    private const string KickApiBase = "https://api.kick.com/public/v1";
    private const string CategoriesAddress = "https://api.kick.com/public/v2/categories";
    private const int MessageCap = 500;
    private const int ReasonCap = 100;
    private const int CategoryNameMinimum = 3;
    private const int CategoryNameCap = 100;
    private const int CategoryPageSize = 1000;

    private readonly HttpClient _http;
    private readonly ILogger<KickApiClient> _logger;
    private readonly IProviderTokenRejections _rejections;

    public KickApiClient(
        IHttpClientFactory httpClientFactory,
        ILogger<KickApiClient> logger,
        IProviderTokenRejections rejections
    )
    {
        _http = httpClientFactory.CreateClient("kick");
        _logger = logger;
        _rejections = rejections;
    }

    public async Task<Result<string>> SendMessageAsync(
        string accessToken,
        long broadcasterUserId,
        KickChatSender sender,
        string content,
        string? replyToMessageId = null,
        CancellationToken cancellationToken = default
    )
    {
        // Kick rejects >500-char messages — fail closed locally with the precise reason instead of
        // burning the call on a guaranteed 400.
        if (string.IsNullOrWhiteSpace(content))
            return Result.Failure<string>("The message is empty.", "VALIDATION_FAILED");
        if (content.Length > MessageCap)
            return Result.Failure<string>(
                "Kick chat messages are capped at 500 characters.",
                "VALIDATION_FAILED"
            );

        HttpRequestMessage request = new(HttpMethod.Post, $"{KickApiBase}/chat");
        request.Headers.Authorization = new("Bearer", accessToken);
        request.Options.Set(KickRequestTags.SendOnce, true);
        // Kick ignores broadcaster_user_id for type "bot" and posts in the channel of the token.
        object body = sender switch
        {
            KickChatSender.AppBot => new
            {
                content,
                type = "bot",
                reply_to_message_id = replyToMessageId,
            },
            _ => new
            {
                content,
                type = "user",
                broadcaster_user_id = broadcasterUserId,
                reply_to_message_id = replyToMessageId,
            },
        };
        request.Content = JsonContent.Create(body);

        Result<SendChatResponse> sent = await SendForBodyAsync<SendChatResponse>(
            request,
            $"send to channel {broadcasterUserId}",
            cancellationToken
        );
        if (sent.IsFailure)
            return Result.Failure<string>(sent.ErrorMessage!, sent.ErrorCode, sent.ErrorDetail);

        if (sent.Value.Data?.IsSent == false)
            return Result.Failure<string>("Kick did not send the message.", "NOT_SENT");

        return Result.Success(sent.Value.Data?.MessageId ?? string.Empty);
    }

    public async Task<Result> DeleteMessageAsync(
        string accessToken,
        string messageId,
        CancellationToken cancellationToken = default
    )
    {
        HttpRequestMessage request = new(
            HttpMethod.Delete,
            $"{KickApiBase}/chat/{Uri.EscapeDataString(messageId)}"
        );
        request.Headers.Authorization = new("Bearer", accessToken);
        return await SendAsync(request, $"delete message {messageId}", cancellationToken);
    }

    public Task<Result> TimeoutUserAsync(
        string accessToken,
        long broadcasterUserId,
        long userId,
        int durationMinutes,
        string? reason = null,
        CancellationToken cancellationToken = default
    ) =>
        PostBanAsync(
            accessToken,
            new
            {
                broadcaster_user_id = broadcasterUserId,
                user_id = userId,
                duration = durationMinutes,
                reason = Truncate(reason),
            },
            $"timeout {userId} in {broadcasterUserId}",
            cancellationToken
        );

    public Task<Result> BanUserAsync(
        string accessToken,
        long broadcasterUserId,
        long userId,
        string? reason = null,
        CancellationToken cancellationToken = default
    ) =>
        PostBanAsync(
            accessToken,
            new
            {
                broadcaster_user_id = broadcasterUserId,
                user_id = userId,
                reason = Truncate(reason),
            },
            $"ban {userId} in {broadcasterUserId}",
            cancellationToken
        );

    public async Task<Result> UnbanUserAsync(
        string accessToken,
        long broadcasterUserId,
        long userId,
        CancellationToken cancellationToken = default
    )
    {
        HttpRequestMessage request = new(HttpMethod.Delete, $"{KickApiBase}/moderation/bans");
        request.Headers.Authorization = new("Bearer", accessToken);
        request.Content = JsonContent.Create(
            new { broadcaster_user_id = broadcasterUserId, user_id = userId }
        );
        return await SendAsync(
            request,
            $"unban {userId} in {broadcasterUserId}",
            cancellationToken
        );
    }

    public async Task<Result<IReadOnlyList<KickEventSubscription>>> ListEventSubscriptionsAsync(
        string accessToken,
        CancellationToken cancellationToken = default
    )
    {
        HttpRequestMessage request = new(HttpMethod.Get, $"{KickApiBase}/events/subscriptions");
        request.Headers.Authorization = new("Bearer", accessToken);

        Result<EventSubscriptionListResponse> listed =
            await SendForBodyAsync<EventSubscriptionListResponse>(
                request,
                "list event subscriptions",
                cancellationToken
            );
        if (listed.IsFailure)
            return Result.Failure<IReadOnlyList<KickEventSubscription>>(
                listed.ErrorMessage!,
                listed.ErrorCode,
                listed.ErrorDetail
            );

        IReadOnlyList<KickEventSubscription> subscriptions =
        [
            .. (listed.Value.Data ?? []).Select(item => new KickEventSubscription(
                item.Id ?? string.Empty,
                item.Event ?? string.Empty,
                item.Version,
                item.Method ?? string.Empty,
                item.BroadcasterUserId
            )),
        ];
        return Result.Success(subscriptions);
    }

    public async Task<Result> SubscribeAsync(
        string accessToken,
        IReadOnlyList<KickEventRequest> events,
        CancellationToken cancellationToken = default
    )
    {
        if (events.Count == 0)
            return Result.Success();

        HttpRequestMessage request = new(HttpMethod.Post, $"{KickApiBase}/events/subscriptions");
        request.Headers.Authorization = new("Bearer", accessToken);
        request.Content = JsonContent.Create(
            new
            {
                events = events.Select(e => new { name = e.Name, version = e.Version }).ToArray(),
                method = "webhook",
            }
        );

        Result<EventSubscriptionCreateResponse> created =
            await SendForBodyAsync<EventSubscriptionCreateResponse>(
                request,
                $"subscribe to {string.Join(", ", events.Select(e => e.Name))}",
                cancellationToken
            );
        if (created.IsFailure)
            return Result.Failure(created.ErrorMessage!, created.ErrorCode, created.ErrorDetail);

        // The create is per-event: a 200 can still carry a per-item error (limits, duplicates) —
        // surface it instead of pretending the subscription exists.
        string? itemError = created
            .Value.Data?.Select(item => item.Error)
            .FirstOrDefault(error => !string.IsNullOrEmpty(error));
        return itemError is null
            ? Result.Success()
            : Result.Failure($"Kick rejected the subscription: {itemError}", "SERVICE_UNAVAILABLE");
    }

    public async Task<Result> UnsubscribeAsync(
        string accessToken,
        IReadOnlyList<string> subscriptionIds,
        CancellationToken cancellationToken = default
    )
    {
        if (subscriptionIds.Count == 0)
            return Result.Success();

        string query = string.Join(
            "&",
            subscriptionIds.Select(id => $"id={Uri.EscapeDataString(id)}")
        );
        HttpRequestMessage request = new(
            HttpMethod.Delete,
            $"{KickApiBase}/events/subscriptions?{query}"
        );
        request.Headers.Authorization = new("Bearer", accessToken);

        return await SendAsync(
            request,
            $"unsubscribe {string.Join(", ", subscriptionIds)}",
            cancellationToken
        );
    }

    public async Task<Result<KickChannel>> GetChannelAsync(
        string accessToken,
        long broadcasterUserId,
        CancellationToken cancellationToken = default
    )
    {
        HttpRequestMessage request = new(
            HttpMethod.Get,
            $"{KickApiBase}/channels?broadcaster_user_id={broadcasterUserId}"
        );
        request.Headers.Authorization = new("Bearer", accessToken);

        Result<ChannelListResponse> listed = await SendForBodyAsync<ChannelListResponse>(
            request,
            $"read channel {broadcasterUserId}",
            cancellationToken
        );
        if (listed.IsFailure)
            return Result.Failure<KickChannel>(
                listed.ErrorMessage!,
                listed.ErrorCode,
                listed.ErrorDetail
            );

        ChannelItem? item = listed.Value.Data?.FirstOrDefault();
        if (item is null)
            return Result.Failure<KickChannel>("The Kick channel was not found.", "NOT_FOUND");

        return Result.Success(
            new KickChannel(
                item.BroadcasterUserId,
                item.StreamTitle,
                item.Category?.Name,
                item.Category?.Id,
                item.Stream?.IsLive ?? false,
                item.Stream?.ViewerCount ?? 0
            )
        );
    }

    public async Task<Result> UpdateChannelAsync(
        string accessToken,
        string? streamTitle,
        int? categoryId,
        CancellationToken cancellationToken = default
    )
    {
        HttpRequestMessage request = new(HttpMethod.Patch, $"{KickApiBase}/channels");
        request.Headers.Authorization = new("Bearer", accessToken);
        request.Content = JsonContent.Create(
            new { stream_title = streamTitle, category_id = categoryId }
        );
        return await SendAsync(request, "update channel", cancellationToken, namesRefusal: true);
    }

    public async Task<Result<KickCategoryMatch>> FindCategoryAsync(
        string accessToken,
        string name,
        CancellationToken cancellationToken = default
    )
    {
        Result<KickCategoryMatch> notFound = Result.Failure<KickCategoryMatch>(
            "The Kick category was not found.",
            "NOT_FOUND"
        );
        if (name.Length is < CategoryNameMinimum or > CategoryNameCap)
            return notFound;

        HttpRequestMessage request = new(
            HttpMethod.Get,
            $"{CategoriesAddress}?name={Uri.EscapeDataString(name)}&limit={CategoryPageSize}"
        );
        request.Headers.Authorization = new("Bearer", accessToken);

        Result<CategoryListResponse> listed = await SendForBodyAsync<CategoryListResponse>(
            request,
            "find category",
            cancellationToken
        );
        if (listed.IsFailure)
            return Result.Failure<KickCategoryMatch>(
                listed.ErrorMessage!,
                listed.ErrorCode,
                listed.ErrorDetail
            );

        // Kick does not say whether its name filter is exact, so a look-alike is not taken.
        ChannelCategory? match = listed.Value.Data?.FirstOrDefault(category =>
            string.Equals(category.Name, name, StringComparison.OrdinalIgnoreCase)
        );
        return match switch
        {
            { Name: { } exactName } => Result.Success(new KickCategoryMatch(match.Id, exactName)),
            _ => notFound,
        };
    }

    private async Task<Result> PostBanAsync(
        string accessToken,
        object body,
        string operation,
        CancellationToken ct
    )
    {
        HttpRequestMessage request = new(HttpMethod.Post, $"{KickApiBase}/moderation/bans");
        request.Headers.Authorization = new("Bearer", accessToken);
        request.Content = JsonContent.Create(body);
        return await SendAsync(request, operation, ct);
    }

    /// <summary>Kick caps a moderation reason at 100 characters — truncate locally, never 400.</summary>
    private static string? Truncate(string? reason) =>
        reason is { Length: > ReasonCap } ? reason[..ReasonCap] : reason;

    /// <summary>Shared outcome mapping: 401/403 → MISSING_SCOPE, 404 → NOT_FOUND, other non-success →
    /// SERVICE_UNAVAILABLE; transport exceptions degrade the same way (never throw). With
    /// <paramref name="namesRefusal"/>, another 4xx is a refusal that carries Kick's own reason.</summary>
    private async Task<Result> SendAsync(
        HttpRequestMessage request,
        string operation,
        CancellationToken cancellationToken,
        bool namesRefusal = false
    )
    {
        try
        {
            HttpResponseMessage response = await _http.SendAsync(request, cancellationToken);
            await _rejections.ReportAsync(request, response, cancellationToken);
            if (namesRefusal && IsRefusedRequest(response.StatusCode))
                return Result.Failure(
                    "Kick refused the change.",
                    "VALIDATION_FAILED",
                    await ReadReasonAsync(response, cancellationToken)
                );
            return MapStatus(response.StatusCode);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "Kick API call threw for {Operation}", operation);
            return Result.Failure("Kick is temporarily unavailable.", "SERVICE_UNAVAILABLE");
        }
    }

    /// <summary>The <see cref="SendAsync"/> variant for calls whose response body the caller needs.</summary>
    private async Task<Result<TBody>> SendForBodyAsync<TBody>(
        HttpRequestMessage request,
        string operation,
        CancellationToken cancellationToken
    )
        where TBody : class
    {
        try
        {
            HttpResponseMessage response = await _http.SendAsync(request, cancellationToken);
            await _rejections.ReportAsync(request, response, cancellationToken);
            Result mapped = MapStatus(response.StatusCode);
            if (mapped.IsFailure)
                return Result.Failure<TBody>(
                    mapped.ErrorMessage!,
                    mapped.ErrorCode,
                    mapped.ErrorDetail
                );

            TBody? body = await response.Content.ReadFromJsonAsync<TBody>(
                ProviderJson.Web,
                cancellationToken: cancellationToken
            );
            return body is null
                ? Result.Failure<TBody>("Kick is temporarily unavailable.", "SERVICE_UNAVAILABLE")
                : Result.Success(body);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "Kick API call threw for {Operation}", operation);
            return Result.Failure<TBody>("Kick is temporarily unavailable.", "SERVICE_UNAVAILABLE");
        }
    }

    // 401, 403, 404 and 429 have their own meaning in MapStatus.
    private static bool IsRefusedRequest(HttpStatusCode status) =>
        (int)status is >= 400 and < 500
        && status
            is not (
                HttpStatusCode.Unauthorized
                or HttpStatusCode.Forbidden
                or HttpStatusCode.NotFound
                or HttpStatusCode.TooManyRequests
            );

    private static async Task<string?> ReadReasonAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken
    )
    {
        string body = await response.Content.ReadAsStringAsync(cancellationToken);
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            JsonElement root = document.RootElement;
            return root.ValueKind switch
            {
                JsonValueKind.Object
                    when root.TryGetProperty("message", out JsonElement message)
                        && message.ValueKind == JsonValueKind.String => message.GetString(),
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null; // A refusal without a readable body still is a refusal.
        }
    }

    private static Result MapStatus(HttpStatusCode status)
    {
        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return Result.Failure(
                "The Kick connection is missing the required scope.",
                "MISSING_SCOPE",
                status == HttpStatusCode.Forbidden ? KickErrorDetails.Forbidden : null
            );
        if (status == HttpStatusCode.NotFound)
            return Result.Failure("The Kick resource was not found.", "NOT_FOUND");
        return (int)status is >= 200 and < 300
            ? Result.Success()
            : Result.Failure("Kick is temporarily unavailable.", "SERVICE_UNAVAILABLE");
    }

    // ─── Wire models (Kick public v1) ─────────────────────────────────────────

    private sealed class SendChatResponse
    {
        [JsonPropertyName("data")]
        public SendChatData? Data { get; set; }
    }

    private sealed class SendChatData
    {
        [JsonPropertyName("is_sent")]
        public bool? IsSent { get; set; }

        [JsonPropertyName("message_id")]
        public string? MessageId { get; set; }
    }

    private sealed class EventSubscriptionListResponse
    {
        [JsonPropertyName("data")]
        public List<EventSubscriptionItem>? Data { get; set; }
    }

    private sealed class EventSubscriptionItem
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("event")]
        public string? Event { get; set; }

        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("method")]
        public string? Method { get; set; }

        [JsonPropertyName("broadcaster_user_id")]
        public long BroadcasterUserId { get; set; }
    }

    private sealed class EventSubscriptionCreateResponse
    {
        [JsonPropertyName("data")]
        public List<EventSubscriptionCreateItem>? Data { get; set; }
    }

    private sealed class EventSubscriptionCreateItem
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("subscription_id")]
        public string? SubscriptionId { get; set; }

        [JsonPropertyName("error")]
        public string? Error { get; set; }
    }

    private sealed class ChannelListResponse
    {
        [JsonPropertyName("data")]
        public List<ChannelItem>? Data { get; set; }
    }

    private sealed class ChannelItem
    {
        [JsonPropertyName("broadcaster_user_id")]
        public long BroadcasterUserId { get; set; }

        [JsonPropertyName("stream_title")]
        public string? StreamTitle { get; set; }

        [JsonPropertyName("category")]
        public ChannelCategory? Category { get; set; }

        [JsonPropertyName("stream")]
        public ChannelStream? Stream { get; set; }
    }

    private sealed class CategoryListResponse
    {
        [JsonPropertyName("data")]
        public List<ChannelCategory>? Data { get; set; }
    }

    private sealed class ChannelCategory
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }
    }

    private sealed class ChannelStream
    {
        [JsonPropertyName("is_live")]
        public bool IsLive { get; set; }

        [JsonPropertyName("viewer_count")]
        public int ViewerCount { get; set; }
    }
}
