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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.AutomationApi.Stream;

/// <summary>One live socket, seen protocol-side: text frames in/out plus a server-initiated close.</summary>
public interface IAutomationStreamConnection
{
    /// <summary>Writes one text frame; the implementation serializes concurrent sends.</summary>
    Task SendAsync(string frameJson, CancellationToken ct);

    /// <summary>The next text frame, or null when the client closed the socket.</summary>
    Task<string?> ReceiveTextAsync(CancellationToken ct);

    Task CloseAsync(string reason, CancellationToken ct);
}

/// <summary>
/// The automation stream protocol engine (automation-api.md §4.2) — everything between the WebSocket
/// upgrade and the socket close, over an abstract connection so the protocol is testable without
/// Kestrel. <c>hello</c> goes out on connect; an unauthenticated socket accepts ONLY
/// <c>authenticate</c> and is closed after the advertised timeout; authenticated ops
/// (<c>subscribe</c>/<c>invoke</c>/<c>sendChat</c>) enforce the token's scopes through the same
/// command service the REST plane uses, and every request gets a correlated <c>response</c> frame.
/// Subscribed public events arrive via the session the coordinator registers here.
/// </summary>
public sealed class AutomationStreamCoordinator
{
    private static readonly TimeSpan AuthTimeout = TimeSpan.FromSeconds(10);

    // How long an idle socket can outlive a key that was revoked in another process, or that expired.
    private static readonly TimeSpan CredentialCheckInterval = TimeSpan.FromSeconds(5);

    // How long a closed client may take to answer the close before the socket is dropped.
    private static readonly TimeSpan CloseGrace = TimeSpan.FromSeconds(5);

    // The wire event key song.changed subscribers imply wanting fresh music state (SongChangedAutomationEventDescriptor).
    private const string SongChangedEventName = "song.changed";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IAutomationSessionRegistry _sessions;
    private readonly IDeploymentProfileService _profile;
    private readonly IChannelRegistry _channelRegistry;
    private readonly TimeProvider _clock;
    private readonly AutomationWireJson _wire;
    private readonly ILogger<AutomationStreamCoordinator> _logger;

    public AutomationStreamCoordinator(
        IServiceScopeFactory scopeFactory,
        IAutomationSessionRegistry sessions,
        IDeploymentProfileService profile,
        IChannelRegistry channelRegistry,
        TimeProvider clock,
        AutomationWireJson wire,
        ILogger<AutomationStreamCoordinator> logger
    )
    {
        _scopeFactory = scopeFactory;
        _sessions = sessions;
        _profile = profile;
        _channelRegistry = channelRegistry;
        _clock = clock;
        _wire = wire;
        _logger = logger;
    }

    /// <summary>Runs the socket to completion. <paramref name="headerPrincipal"/> is the native-client handshake auth.</summary>
    public async Task RunAsync(
        IAutomationStreamConnection connection,
        AutomationPrincipal? headerPrincipal,
        CancellationToken ct
    )
    {
        await SendAsync(
            connection,
            new
            {
                op = "hello",
                data = new
                {
                    instanceId = _profile.Current.InstanceId,
                    apiVersion = AutomationApiVersion.Current,
                    authRequired = headerPrincipal is null,
                    authTimeoutSeconds = (int)AuthTimeout.TotalSeconds,
                },
            },
            ct
        );

        AutomationPrincipal? principal =
            headerPrincipal ?? await AuthenticatePhaseAsync(connection, ct);
        if (principal is null)
            return; // timed out or closed before authenticating

        // Cancelled only after the close grace: cancelling a receive drops the socket at once.
        using CancellationTokenSource dropped = new(Timeout.InfiniteTimeSpan, _clock);
        using CancellationTokenSource receiving = CancellationTokenSource.CreateLinkedTokenSource(
            ct,
            dropped.Token
        );
        using CancellationTokenSource watching = CancellationTokenSource.CreateLinkedTokenSource(
            ct
        );
        int ended = 0;
        AutomationSession session = new()
        {
            SessionId = Guid.CreateVersion7().ToString(),
            Principal = principal,
            SendAsync = connection.SendAsync,
            EndAsync = async closeCt =>
            {
                if (Interlocked.Exchange(ref ended, 1) == 1)
                    return;
                try
                {
                    // The grace starts first: a client that reads nothing must not hold up the close or its caller.
                    dropped.CancelAfter(CloseGrace);
                    using CancellationTokenSource closing =
                        CancellationTokenSource.CreateLinkedTokenSource(closeCt, dropped.Token);
                    await connection.CloseAsync("the key is no longer valid", closing.Token);
                }
                catch (ObjectDisposedException)
                {
                    // The socket ended by itself in the meantime.
                }
                catch (OperationCanceledException) when (!closeCt.IsCancellationRequested)
                {
                    // The client did not take the close in time; the grace drops the socket.
                }
            },
        };
        _sessions.Register(session);
        Task watcher = WatchKeyAsync(session, watching.Token);
        try
        {
            string? frame;
            while ((frame = await connection.ReceiveTextAsync(receiving.Token)) is not null)
            {
                if (Volatile.Read(ref ended) == 0 && await IsKeyValidAsync(session, ct))
                    await HandleFrameAsync(connection, session, frame, ct);
            }
        }
        finally
        {
            _sessions.Unregister(session.SessionId);
            _channelRegistry.ReleaseMusicDemand(principal.BroadcasterId, session.SessionId);
            await watching.CancelAsync();
            await watcher;
        }
    }

    private async Task<bool> IsKeyValidAsync(AutomationSession session, CancellationToken ct)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        IAutomationTokenAuthenticator authenticator =
            scope.ServiceProvider.GetRequiredService<IAutomationTokenAuthenticator>();
        return await authenticator.EndUnlessValidAsync(session, ct);
    }

    /// <summary>Ends an idle session whose key expired or was changed by another process.</summary>
    private async Task WatchKeyAsync(AutomationSession session, CancellationToken ct)
    {
        using PeriodicTimer timer = new(CredentialCheckInterval, _clock);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                try
                {
                    if (!await IsKeyValidAsync(session, ct))
                        return;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(
                        ex,
                        "Automation stream key check failed for session {Session}; it is tried again.",
                        session.SessionId
                    );
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The socket is gone; there is nothing left to watch.
        }
    }

    /// <summary>Browser-client auth window: only <c>authenticate</c> is accepted; the socket closes on timeout.</summary>
    private async Task<AutomationPrincipal?> AuthenticatePhaseAsync(
        IAutomationStreamConnection connection,
        CancellationToken ct
    )
    {
        using CancellationTokenSource timeout = new(AuthTimeout, _clock);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            ct,
            timeout.Token
        );
        try
        {
            string? frame;
            while ((frame = await connection.ReceiveTextAsync(linked.Token)) is not null)
            {
                using JsonDocument? doc = ParseFrame(frame);
                if (doc is null)
                {
                    await RespondBadFrameAsync(connection, null, ct);
                    continue;
                }

                string op = GetString(doc, "op") ?? "";
                string? id = GetString(doc, "id");
                if (op != "authenticate")
                {
                    await RespondErrorAsync(
                        connection,
                        id,
                        "unauthenticated",
                        "Authenticate first.",
                        ct
                    );
                    continue;
                }

                string secret = GetString(doc, "token") ?? "";
                using IServiceScope scope = _scopeFactory.CreateScope();
                IAutomationTokenAuthenticator authenticator =
                    scope.ServiceProvider.GetRequiredService<IAutomationTokenAuthenticator>();
                Result<AutomationPrincipal> authenticated = await authenticator.AuthenticateAsync(
                    secret,
                    ct
                );
                if (authenticated.IsFailure)
                {
                    await RespondErrorAsync(
                        connection,
                        id,
                        "unauthenticated",
                        "Invalid automation token.",
                        ct
                    );
                    continue; // the client may retry until the timeout closes the window
                }

                await RespondOkAsync(connection, id, new { authenticated = true }, ct);
                return authenticated.Value;
            }
            return null; // client closed
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            await connection.CloseAsync("authentication timeout", CancellationToken.None);
            return null;
        }
    }

    private async Task HandleFrameAsync(
        IAutomationStreamConnection connection,
        AutomationSession session,
        string frame,
        CancellationToken ct
    )
    {
        using JsonDocument? doc = ParseFrame(frame);
        if (doc is null)
        {
            await RespondBadFrameAsync(connection, null, ct);
            return;
        }

        string? id = null;
        try
        {
            string op = GetString(doc, "op") ?? "";
            id = GetString(doc, "id");
            switch (op)
            {
                case "subscribe":
                    await HandleSubscribeAsync(connection, session, doc, id, ct);
                    break;
                case "invoke":
                    await HandleInvokeAsync(connection, session, doc, id, ct);
                    break;
                case "sendChat":
                    await HandleSendChatAsync(connection, session, doc, id, ct);
                    break;
                case "authenticate":
                    await RespondErrorAsync(
                        connection,
                        id,
                        "already_authenticated",
                        "This socket is already authenticated.",
                        ct
                    );
                    break;
                default:
                    await RespondErrorAsync(
                        connection,
                        id,
                        "unknown_op",
                        $"Unknown op '{op}'.",
                        ct
                    );
                    break;
            }
        }
        catch (JsonException)
        {
            // A field of the wrong shape: the same request REST would refuse.
            await RespondErrorAsync(
                connection,
                id,
                "invalid_request",
                "A field of this request has the wrong form.",
                ct
            );
        }
    }

    private static JsonDocument? ParseFrame(string frame)
    {
        try
        {
            JsonDocument doc = JsonDocument.Parse(frame);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
                return doc;

            doc.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private Task RespondBadFrameAsync(
        IAutomationStreamConnection connection,
        string? id,
        CancellationToken ct
    ) =>
        RespondErrorAsync(connection, id, "invalid_request", "Frames must be one JSON object.", ct);

    private async Task HandleSubscribeAsync(
        IAutomationStreamConnection connection,
        AutomationSession session,
        JsonDocument doc,
        string? id,
        CancellationToken ct
    )
    {
        if (!session.Principal.Scopes.Contains("events"))
        {
            await RespondErrorAsync(
                connection,
                id,
                "scope_denied",
                "This token lacks the 'events' scope.",
                ct
            );
            return;
        }

        List<string> patterns = [];
        if (
            doc.RootElement.TryGetProperty("events", out JsonElement eventsEl)
            && eventsEl.ValueKind == JsonValueKind.Array
        )
        {
            foreach (JsonElement item in eventsEl.EnumerateArray())
                if (item.ValueKind == JsonValueKind.String)
                    patterns.Add(item.GetString()!);
        }
        if (patterns.Count == 0)
        {
            await RespondErrorAsync(
                connection,
                id,
                "invalid_request",
                "subscribe needs a non-empty 'events' array.",
                ct
            );
            return;
        }

        session.Subscribe(patterns);
        if (session.IsSubscribedTo(SongChangedEventName))
            _channelRegistry.TouchMusicDemand(session.Principal.BroadcasterId, session.SessionId);
        await RespondOkAsync(connection, id, new { subscribed = patterns }, ct);
    }

    private async Task HandleInvokeAsync(
        IAutomationStreamConnection connection,
        AutomationSession session,
        JsonDocument doc,
        string? id,
        CancellationToken ct
    )
    {
        AutomationInvokeRequest? request = AutomationInvokeFrame.Read(doc.RootElement, _wire.Rest);
        if (request is null)
        {
            await RespondErrorAsync(
                connection,
                id,
                "invalid_request",
                "A field of this request is too long.",
                ct
            );
            return;
        }

        using IServiceScope scope = _scopeFactory.CreateScope();
        IAutomationCommandService commands =
            scope.ServiceProvider.GetRequiredService<IAutomationCommandService>();
        Result<AutomationInvokeResult> result = await commands.InvokePipelineAsync(
            session.Principal,
            request,
            ct
        );
        if (result.IsFailure)
        {
            await RespondFailureAsync(connection, id, result.ErrorCode, result.ErrorMessage, ct);
            return;
        }
        await RespondOkAsync(
            connection,
            id,
            JsonSerializer.SerializeToElement(result.Value, _wire.Rest),
            ct
        );
    }

    private async Task HandleSendChatAsync(
        IAutomationStreamConnection connection,
        AutomationSession session,
        JsonDocument doc,
        string? id,
        CancellationToken ct
    )
    {
        AutomationChatRequest request = new()
        {
            Text = GetString(doc, "text") ?? "",
            ReplyToMessageId = GetString(doc, "replyToMessageId"),
            WhisperToTwitchUserId = GetString(doc, "whisperToTwitchUserId"),
        };

        using IServiceScope scope = _scopeFactory.CreateScope();
        IAutomationCommandService commands =
            scope.ServiceProvider.GetRequiredService<IAutomationCommandService>();
        Result result = await commands.SendChatAsync(session.Principal, request, ct);
        if (result.IsFailure)
        {
            await RespondFailureAsync(connection, id, result.ErrorCode, result.ErrorMessage, ct);
            return;
        }
        await RespondOkAsync(connection, id, new { sent = true }, ct);
    }

    /// <summary>Maps the Result error vocabulary onto the §4.2 wire codes.</summary>
    private async Task RespondFailureAsync(
        IAutomationStreamConnection connection,
        string? id,
        string? errorCode,
        string? message,
        CancellationToken ct
    )
    {
        string wireCode = errorCode switch
        {
            "FORBIDDEN" => "scope_denied",
            "RATE_LIMITED" => "rate_limited",
            "NOT_FOUND" => "not_found",
            "VALIDATION_FAILED" => "invalid_request",
            "UNAUTHENTICATED" => "unauthenticated",
            _ => "internal_error",
        };
        await RespondErrorAsync(connection, id, wireCode, message ?? "Request failed.", ct);
    }

    private Task RespondOkAsync(
        IAutomationStreamConnection connection,
        string? id,
        object data,
        CancellationToken ct
    ) =>
        SendAsync(
            connection,
            new
            {
                op = "response",
                id,
                status = "ok",
                data,
            },
            ct
        );

    private Task RespondErrorAsync(
        IAutomationStreamConnection connection,
        string? id,
        string code,
        string message,
        CancellationToken ct
    ) =>
        SendAsync(
            connection,
            new
            {
                op = "response",
                id,
                status = "error",
                error = new { code, message },
            },
            ct
        );

    private Task SendAsync(
        IAutomationStreamConnection connection,
        object frame,
        CancellationToken ct
    ) => connection.SendAsync(JsonSerializer.Serialize(frame, _wire.Frames), ct);

    private static string? GetString(JsonDocument doc, string property) =>
        doc.RootElement.TryGetProperty(property, out JsonElement el)
        && el.ValueKind == JsonValueKind.String
            ? el.GetString()
            : null;
}
