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
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Twitch.Events;

namespace NomNomzBot.Infrastructure.Platform.Transport.Helix;

/// <summary>
/// The DTO-agnostic Helix send pipeline (twitch-helix.md §3, §7) every per-endpoint method rides on. It owns
/// the cross-cutting transport concerns so the hand-written sub-client methods stay thin:
/// <list type="bullet">
///   <item>resolves the per-call bearer (app/bot vs broadcaster user token) and stows it + the bucket key on
///   the request options for the delegating handlers;</item>
///   <item>builds the <c>https://api.twitch.tv/helix/{path}?{query}</c> URL with URL-encoded query values;</item>
///   <item>serialises the body and deserialises the <c>data[]</c> / <c>pagination</c> / <c>total</c> envelope
///   (System.Text.Json, snake_case wire);</item>
///   <item>handles the 401 → single refresh-and-retry, then maps the outcome to a typed <see cref="Result"/>.</item>
/// </list>
/// Adaptive rate limiting (header-driven) and resilience (retry+breaker, no-retry on 4xx) are layered as
/// delegating handlers on the named <c>twitch-helix</c> client — this class never re-implements them.
/// </summary>
public sealed class TwitchHelixTransport(
    IHttpClientFactory httpClientFactory,
    ITwitchTokenResolver tokenResolver,
    ISystemCredentialsProvider credentials,
    IEventBus eventBus,
    IOutboundSanctionAccessor sanctions,
    TwitchReauthLedger reauthLedger,
    ILogger<TwitchHelixTransport> logger
) : ITwitchHelixTransport
{
    private const string HelixBase = "https://api.twitch.tv/helix";
    private const string WholeSignIn = "";

    /// <summary>
    /// Every outbound call funnels through <c>SendCoreAsync</c>, so this is the one place that can make
    /// "the bot only changes a third party's state when sanctioned" true rather than merely believed.
    /// Fails CLOSED: a write with nothing claiming responsibility for it does not leave the process.
    /// Reads pass untouched — reading changes nothing that belongs to anybody else.
    /// </summary>
    private Result RequireSanction(TwitchHelixRequest request)
    {
        if (!IsWrite(request.Method) || sanctions.Current is not null)
            return Result.Success();

        logger.LogError(
            "Refused an unsanctioned outbound {Method} {Path} for {BroadcasterId}: no user action or "
                + "configured basis claimed it. A write must name what authorised it.",
            request.Method,
            request.Path,
            request.BroadcasterId
        );

        return Result.Failure(
            "This action was not sanctioned: nothing recorded who or what authorised changing another "
                + "platform's state.",
            "UNSANCTIONED_WRITE"
        );
    }

    private static bool IsWrite(HttpMethod method) =>
        method == HttpMethod.Post
        || method == HttpMethod.Patch
        || method == HttpMethod.Put
        || method == HttpMethod.Delete;

    // Twitch wire JSON is snake_case end to end (read and write). The naming policy lets the
    // per-endpoint DTOs stay plain PascalCase records with no per-property annotations, and
    // WhenWritingNull keeps PATCH bodies to only the fields the caller actually set.
    private static readonly JsonSerializerOptions WireJson = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // Twitch sends "" (not null) for an absent timestamp — e.g. "expires_at": "" on a PERMANENT ban.
        // Without this the whole response fails to deserialize. See the converter for the live incident.
        Converters =
        {
            new HelixEmptyStringDateTimeOffsetConverter(),
            new NullAsDefaultConverterFactory(),
        },
    };

    private readonly HttpClient _http = httpClientFactory.CreateClient("twitch-helix");

    public async Task<Result<TResponse>> GetSingleAsync<TResponse>(
        TwitchHelixRequest request,
        CancellationToken ct = default
    )
    {
        Result<HelixEnvelope<TResponse>> result = await SendEnvelopeAsync<TResponse>(request, ct);
        if (result.IsFailure)
            return result.WithValue<TResponse>(default!);

        TResponse? first = (result.Value.Data ?? []).FirstOrDefault();
        return first is null
            ? Result.Failure<TResponse>("Twitch returned no data.", TwitchErrorCodes.NotFound)
            : Result.Success(first);
    }

    public async Task<Result<IReadOnlyList<TResponse>>> GetListAsync<TResponse>(
        TwitchHelixRequest request,
        CancellationToken ct = default
    )
    {
        Result<HelixEnvelope<TResponse>> result = await SendEnvelopeAsync<TResponse>(request, ct);
        if (result.IsFailure)
            return result.WithValue<IReadOnlyList<TResponse>>(default!);

        return Result.Success<IReadOnlyList<TResponse>>(result.Value.Data ?? []);
    }

    public async Task<Result<TwitchPage<TResponse>>> GetPageAsync<TResponse>(
        TwitchHelixRequest request,
        CancellationToken ct = default
    )
    {
        Result<HelixEnvelope<TResponse>> result = await SendEnvelopeAsync<TResponse>(request, ct);
        if (result.IsFailure)
            return result.WithValue<TwitchPage<TResponse>>(default!);

        HelixEnvelope<TResponse> envelope = result.Value;
        return Result.Success(
            new TwitchPage<TResponse>(
                envelope.Data ?? [],
                envelope.Pagination?.Cursor,
                envelope.Total ?? 0
            )
        );
    }

    public async Task<Result<int>> GetTotalAsync(
        TwitchHelixRequest request,
        CancellationToken ct = default
    )
    {
        Result<HelixEnvelope<JsonElement>> result = await SendEnvelopeAsync<JsonElement>(
            request,
            ct
        );
        return result.IsFailure ? result.WithValue(0) : Result.Success(result.Value.Total ?? 0);
    }

    public async Task<Result<string>> GetRawAsync(
        TwitchHelixRequest request,
        CancellationToken ct = default
    )
    {
        Result<HttpResponseMessage> sent = await SendCoreAsync(request, ct);
        if (sent.IsFailure)
            return sent.WithValue<string>(default!);

        using HttpResponseMessage response = sent.Value;
        if (!response.IsSuccessStatusCode)
        {
            Result error = await MapErrorAsync(request, response, ct);
            return error.WithValue<string>(default!);
        }

        string body = await response.Content.ReadAsStringAsync(ct);
        return Result.Success(body);
    }

    public async Task<Result> SendAsync(TwitchHelixRequest request, CancellationToken ct = default)
    {
        Result<HttpResponseMessage> sent = await SendCoreAsync(request, ct);
        if (sent.IsFailure)
            return sent;

        using HttpResponseMessage response = sent.Value;
        return response.IsSuccessStatusCode
            ? Result.Success()
            : await MapErrorAsync(request, response, ct);
    }

    public Task<Result<TResponse>> SendWithResultAsync<TResponse>(
        TwitchHelixRequest request,
        CancellationToken ct = default
    ) => GetSingleAsync<TResponse>(request, ct);

    private async Task<Result<HelixEnvelope<TResponse>>> SendEnvelopeAsync<TResponse>(
        TwitchHelixRequest request,
        CancellationToken ct
    )
    {
        Result<HttpResponseMessage> sent = await SendCoreAsync(request, ct);
        if (sent.IsFailure)
            return sent.WithValue<HelixEnvelope<TResponse>>(default!);

        using HttpResponseMessage response = sent.Value;
        if (!response.IsSuccessStatusCode)
        {
            Result error = await MapErrorAsync(request, response, ct);
            return error.WithValue<HelixEnvelope<TResponse>>(default!);
        }

        try
        {
            HelixEnvelope<TResponse>? envelope = await response.Content.ReadFromJsonAsync<
                HelixEnvelope<TResponse>
            >(WireJson, ct);
            return Result.Success(envelope ?? new HelixEnvelope<TResponse>());
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "Failed to deserialize Helix response for {Path}", request.Path);
            return Result.Failure<HelixEnvelope<TResponse>>(
                "Malformed Twitch response.",
                TwitchErrorCodes.Transport
            );
        }
    }

    /// <summary>
    /// Resolves the bearer, builds + sends the request, and performs the single 401 refresh-and-retry.
    /// Returns the raw response for the caller to interpret; a failed token resolution or a transport
    /// exception short-circuits to a typed failure.
    /// </summary>
    private async Task<Result<HttpResponseMessage>> SendCoreAsync(
        TwitchHelixRequest request,
        CancellationToken ct
    )
    {
        Result sanctioned = RequireSanction(request);
        if (sanctioned.IsFailure)
            return sanctioned.WithValue<HttpResponseMessage>(null!);

        Result<TwitchAccessContext> tokenResult = request.Auth switch
        {
            TwitchHelixAuth.Operator
                when request is { OperatorUserId: { } op, OperatorScope: { } operatorScope } =>
                await tokenResolver.GetUserTokenAsync(op, operatorScope, ct),
            // An operator call without its user or permission never goes out as the bot.
            TwitchHelixAuth.Operator => Result.Failure<TwitchAccessContext>(
                "The call names no operator or no Twitch permission.",
                TwitchErrorCodes.NoToken
            ),
            // The bot-token fallback is a READ convenience: the bot's grant carries read scopes, so a
            // partially-onboarded tenant can still populate dashboards. It is never right for a mutation —
            // Twitch checks the token's own user against broadcaster_id on write endpoints, so borrowing the
            // bot token turns a missing grant into a confusing 400/403 at the API instead of a clear
            // no_token here. Observed in production: POST moderation/moderators 400, custom_rewards 403.
            TwitchHelixAuth.User when request.BroadcasterId is { } tenant =>
                await tokenResolver.GetBroadcasterTokenAsync(
                    tenant,
                    allowBotFallback: request.Method == HttpMethod.Get,
                    ct
                ),
            TwitchHelixAuth.UserStrict when request.BroadcasterId is { } strictTenant =>
                await tokenResolver.GetBroadcasterTokenAsync(
                    strictTenant,
                    allowBotFallback: false,
                    ct
                ),
            TwitchHelixAuth.ChannelBot when request.BroadcasterId is { } botChannel =>
                await tokenResolver.GetChannelBotTokenAsync(botChannel, ct),
            TwitchHelixAuth.BotApp => await tokenResolver.GetAppTokenAsync(ct),
            _ => await tokenResolver.GetBotTokenAsync(ct),
        };

        if (tokenResult.IsFailure)
            return tokenResult.WithValue<HttpResponseMessage>(default!);

        TwitchAccessContext context = tokenResult.Value;
        string url = BuildUrl(request);

        // Resolve the app Client-Id the same DB-vaulted-first way the OAuth flows do, so a wizard-configured
        // (config-less) deployment still sends the right Client-Id header. Null only on a wholly unconfigured
        // system, in which case the token resolution above would already have failed.
        string? clientId = await credentials.GetValueAsync(
            AuthEnums.IntegrationProvider.Twitch,
            "client_id",
            ct
        );

        for (int attempt = 0; attempt < 2; attempt++)
        {
            HttpResponseMessage response;
            try
            {
                using HttpRequestMessage message = BuildMessage(request, url, context, clientId);
                response = await _http.SendAsync(message, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "Helix transport failed for {Path}", request.Path);
                return Result.Failure<HttpResponseMessage>(
                    "Twitch request failed.",
                    TwitchErrorCodes.Transport
                );
            }

            // 401 on the first attempt ⇒ refresh once and retry. This includes the bot/platform token
            // (BroadcasterId == null): it is a real user token (the bot account, or the owner's account
            // standing in as the bot) that carries a refresh token, so a stale bot access token must recover
            // the same way a broadcaster's does. RefreshAsync resolves the right connection from the context;
            // if no refresh token exists it fails cleanly and we fall through to the reauth signal below.
            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                response.Dispose();
                Result<TwitchAccessContext> refreshed = await tokenResolver.RefreshAsync(
                    context,
                    ct
                );
                if (refreshed.IsFailure)
                {
                    await PublishReauthAsync(context, ct);
                    return Result.Failure<HttpResponseMessage>(
                        "Twitch rejected the token.",
                        TwitchErrorCodes.Unauthorized
                    );
                }

                context = refreshed.Value;
                continue;
            }

            if (response.IsSuccessStatusCode)
                ForgetReportedReauth(request, context);
            return Result.Success(response);
        }

        // Both attempts returned 401 — the refreshed token was still rejected.
        await PublishReauthAsync(context, ct);
        return Result.Failure<HttpResponseMessage>(
            "Twitch rejected the token after refresh.",
            TwitchErrorCodes.Unauthorized
        );
    }

    private static HttpRequestMessage BuildMessage(
        TwitchHelixRequest request,
        string url,
        TwitchAccessContext context,
        string? clientId
    )
    {
        HttpRequestMessage message = new(request.Method, url);
        message.Options.Set(HelixRequestOptions.AccessToken, context.AccessToken);
        message.Options.Set(HelixRequestOptions.TokenBucketKey, context.TokenBucketKey);
        message.Options.Set(HelixRequestOptions.BroadcasterId, context.BroadcasterId);
        if (!string.IsNullOrEmpty(clientId))
            message.Options.Set(HelixRequestOptions.ClientId, clientId);

        if (request.Body is not null)
            message.Content = JsonContent.Create(request.Body, options: WireJson);

        return message;
    }

    private static string BuildUrl(TwitchHelixRequest request)
    {
        StringBuilder url = new($"{HelixBase}/{request.Path}");
        if (request.Query is { Count: > 0 })
        {
            url.Append('?');
            bool first = true;
            foreach (KeyValuePair<string, string> pair in request.Query)
            {
                if (!first)
                    url.Append('&');
                url.Append(Uri.EscapeDataString(pair.Key))
                    .Append('=')
                    .Append(Uri.EscapeDataString(pair.Value));
                first = false;
            }
        }

        return url.ToString();
    }

    /// <summary>Maps a non-success Helix status to the closed error-code set (twitch-helix.md §3).</summary>
    private async Task<Result> MapErrorAsync(
        TwitchHelixRequest request,
        HttpResponseMessage response,
        CancellationToken ct
    )
    {
        string code = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => TwitchErrorCodes.Unauthorized,
            HttpStatusCode.Forbidden => TwitchErrorCodes.Forbidden,
            HttpStatusCode.NotFound => TwitchErrorCodes.NotFound,
            HttpStatusCode.TooManyRequests => TwitchErrorCodes.RateLimited,
            HttpStatusCode.Conflict => TwitchErrorCodes.Conflict,
            _ => TwitchErrorCodes.TwitchError,
        };

        string? detail = await SafeReadBodyAsync(response, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            await PublishReauthAsync(request, ct);

        logger.Log(
            LogLevelFor(response.StatusCode),
            "Helix {Method} {Path} failed: {Status} ({Code}) {Detail}",
            request.Method,
            request.Path,
            (int)response.StatusCode,
            code,
            detail
        );

        return Result.Failure($"Twitch request failed ({(int)response.StatusCode}).", code, detail);
    }

    /// <summary>Expected client responses (validation, not found, conflict, rate limited) are normal Helix
    /// traffic and the caller already surfaces them as typed errors, so they log at Debug. 5xx, 401 after the
    /// refresh-once retry, 403 (missing scope) and anything unexpected stay at Warning.</summary>
    private static LogLevel LogLevelFor(HttpStatusCode status) =>
        status
            is HttpStatusCode.BadRequest
                or HttpStatusCode.NotFound
                or HttpStatusCode.Conflict
                or HttpStatusCode.UnprocessableEntity
                or HttpStatusCode.TooManyRequests
            ? LogLevel.Debug
            : LogLevel.Warning;

    private static async Task<string?> SafeReadBodyAsync(
        HttpResponseMessage response,
        CancellationToken ct
    )
    {
        try
        {
            HelixErrorBody? body = await response.Content.ReadFromJsonAsync<HelixErrorBody>(
                WireJson,
                ct
            );
            return body?.Message ?? body?.Error;
        }
        catch (Exception ex) when (ex is JsonException or HttpRequestException)
        {
            return null;
        }
    }

    // The whole sign-in is dead: the refresh itself failed.
    private async Task PublishReauthAsync(TwitchAccessContext context, CancellationToken ct)
    {
        // The app access token has no user connection to reauth — a 401 on it is a config/permission gap the
        // chat send simply falls back over, not a stale grant. Never nag.
        if (context.ServiceName != TwitchTokenResolver.AppServiceName)
            await PublishReauthOnceAsync(
                context.BroadcasterId,
                context.ServiceName,
                WholeSignIn,
                ct
            );
    }

    // One endpoint refuses a sign-in that just refreshed fine.
    private async Task PublishReauthAsync(TwitchHelixRequest request, CancellationToken ct)
    {
        if (request.Auth != TwitchHelixAuth.BotApp)
            await PublishReauthOnceAsync(
                request.BroadcasterId,
                ServiceNameOf(request),
                CallKeyOf(request),
                ct
            );
    }

    private async Task PublishReauthOnceAsync(
        Guid? broadcasterId,
        string serviceName,
        string call,
        CancellationToken ct
    )
    {
        if (!reauthLedger.TryReport(broadcasterId, serviceName, call))
            return;

        await eventBus.PublishAsync(
            new TwitchHelixReauthRequiredEvent
            {
                BroadcasterId = broadcasterId ?? Guid.Empty,
                Provider = AuthEnums.IntegrationProvider.Twitch,
                ServiceName = serviceName,
                Reason = "unauthorized",
            },
            ct
        );
    }

    private void ForgetReportedReauth(TwitchHelixRequest request, TwitchAccessContext context)
    {
        reauthLedger.Clear(context.BroadcasterId, context.ServiceName, WholeSignIn);
        reauthLedger.Clear(request.BroadcasterId, ServiceNameOf(request), CallKeyOf(request));
    }

    private static string ServiceNameOf(TwitchHelixRequest request) =>
        request.Auth switch
        {
            TwitchHelixAuth.App or TwitchHelixAuth.ChannelBot => "twitch_bot",
            _ => AuthEnums.IntegrationProvider.Twitch,
        };

    private static string CallKeyOf(TwitchHelixRequest request) =>
        $"{request.Method} {request.Path}";
}
