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
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.Contracts.Federation;
using NomNomzBot.Domain.Federation.Enums;

namespace NomNomzBot.Infrastructure.Tests.Federation;

/// <summary>One server's own RSA key pair, as its config would hold it.</summary>
internal sealed class FederationTestKey
{
    public FederationTestKey(string keyId)
    {
        using RSA rsa = RSA.Create(2048);
        KeyId = keyId;
        PrivatePem = rsa.ExportRSAPrivateKeyPem();
        PublicPem = rsa.ExportSubjectPublicKeyInfoPem();
    }

    public string KeyId { get; }
    public string PrivatePem { get; }
    public string PublicPem { get; }

    public IFederationSigningKeyProvider Provider() => new FixedSigningKeyProvider(this);

    /// <summary>The config a server reads its own identity and key from.</summary>
    public IConfiguration Configuration(
        string instanceId,
        string baseUrl,
        string? handshakeOrigin = "https://origin.test"
    ) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Federation:InstanceId"] = instanceId,
                    ["Federation:DisplayName"] = instanceId,
                    ["Federation:PublicBaseUrl"] = baseUrl,
                    ["Federation:SigningKeyId"] = KeyId,
                    ["Federation:SigningKeyPem"] = PrivatePem,
                    ["Federation:HandshakeOrigin"] = handshakeOrigin,
                }
            )
            .Build();

    private sealed class FixedSigningKeyProvider(FederationTestKey key)
        : IFederationSigningKeyProvider
    {
        public Result<FederationSigningKey> GetActiveSigningKey() =>
            Result.Success(new FederationSigningKey(key.KeyId, key.PrivatePem));
    }
}

/// <summary>A server whose signing key is not configured: every sign attempt fails.</summary>
internal sealed class MissingSigningKeyProvider : IFederationSigningKeyProvider
{
    public Result<FederationSigningKey> GetActiveSigningKey() =>
        Result.Failure<FederationSigningKey>("not configured", "SERVICE_UNAVAILABLE");
}

/// <summary>Dictionary-backed cache; exposes its keys so a test can prove what the origin keeps.</summary>
internal sealed class DictionaryCache(TimeProvider clock) : ICacheService
{
    private readonly Dictionary<string, (object Value, DateTimeOffset EndsAt)> _store = [];

    public IReadOnlyCollection<string> Keys => _store.Keys;

    /// <summary>Plays a second reader that got its answer just before the entry was removed.</summary>
    public bool KeepsRemovedEntries { get; set; }

    public Task<T?> GetAsync<T>(string key, CancellationToken ct = default)
    {
        bool found = _store.TryGetValue(key, out (object Value, DateTimeOffset EndsAt) entry);
        return Task.FromResult(
            (found && entry.EndsAt > clock.GetUtcNow()) switch
            {
                true => (T?)entry.Value,
                false => default,
            }
        );
    }

    public Task SetAsync<T>(
        string key,
        T value,
        TimeSpan? expiry = null,
        CancellationToken ct = default
    )
    {
        DateTimeOffset endsAt = expiry switch
        {
            null => DateTimeOffset.MaxValue,
            { } lifetime => clock.GetUtcNow() + lifetime,
        };
        _store[key] = (value!, endsAt);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string key, CancellationToken ct = default)
    {
        if (!KeepsRemovedEntries)
            _store.Remove(key);
        return Task.CompletedTask;
    }

    public Task<bool> ExistsAsync(string key, CancellationToken ct = default) =>
        Task.FromResult(_store.ContainsKey(key));
}

/// <summary>An HTTP handler that hands each request to a test function and records it.</summary>
internal sealed class RoutingHttpHandler(
    Func<HttpRequestMessage, string, Task<HttpResponseMessage>> route
) : HttpMessageHandler
{
    public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        string body = request.Content switch
        {
            null => string.Empty,
            { } content => await content.ReadAsStringAsync(cancellationToken),
        };
        Requests.Add((request, body));
        return await route(request, body);
    }
}

internal sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
}

/// <summary>Records every journal append; a second append of the same id reads as a replay.</summary>
internal sealed class RecordingJournal(string eventType, DateTime now) : IEventJournal
{
    private long _position;

    public List<AppendEventRequest> Appended { get; } = [];

    public Task<Result<EventRecord>> AppendAsync(
        AppendEventRequest request,
        CancellationToken cancellationToken = default
    )
    {
        Appended.Add(request);
        long position = ++_position;
        return Task.FromResult(Result.Success(Record(position, request.EventId)));
    }

    public Task<Result<EventRecord>> GetByEventIdAsync(
        Guid eventId,
        CancellationToken cancellationToken = default
    ) =>
        Task.FromResult(
            Appended.Any(a => a.EventId == eventId) switch
            {
                true => Result.Success(Record(1, eventId)),
                false => Result.Failure<EventRecord>("Not found.", "NOT_FOUND"),
            }
        );

    private EventRecord Record(long position, Guid eventId) =>
        new(
            position,
            eventId,
            null,
            position,
            eventType,
            1,
            "federation",
            "{}",
            false,
            null,
            null,
            null,
            null,
            null,
            null,
            "{}",
            now,
            now
        );

    public Task<Result<IReadOnlyList<EventRecord>>> AppendBatchAsync(
        IReadOnlyList<AppendEventRequest> requests,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException();

    public Task<Result<IReadOnlyList<EventRecord>>> ReadStreamAsync(
        Guid? broadcasterId,
        long afterPosition,
        int limit,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException();

    public Task<Result<IReadOnlyList<EventRecord>>> ReadAllAsync(
        long afterId,
        int limit,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException();

    public Task<Result<IReadOnlySet<Guid>>> GetExistingEventIdsAsync(
        IReadOnlyCollection<Guid> candidateEventIds,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException();

    public Task<Result<long>> GetHeadPositionAsync(
        Guid? broadcasterId,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException();

    public Task<Result<PagedList<EventRecord>>> QueryAsync(
        EventJournalQuery query,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException();
}

/// <summary>Counts translations; the inbound gateway calls it only after every gate passed.</summary>
internal sealed class CountingTranslator : IFederationInboundTranslator
{
    public int Calls { get; private set; }

    public Task<Result<int>> TranslateAndApplyAsync(
        Guid peerId,
        FederationEventEnvelope envelope,
        CancellationToken cancellationToken = default
    )
    {
        Calls++;
        return Task.FromResult(Result.Success(1));
    }
}

/// <summary>Puts one event type in the accept-set; the gateway routes through the translator, not here.</summary>
internal sealed class AcceptSetHandler(string type) : IFederationInboundHandler
{
    public string Type => type;

    public string GatingOptInType => FederationOptInType.SharedChatBans;

    public Task<Result> ApplyAsync(
        Guid peerId,
        Guid targetBroadcasterId,
        FederationEventEnvelope envelope,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException();
}

internal static class FederationHttp
{
    public static HttpResponseMessage Status(HttpStatusCode status, string json) =>
        new(status)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
        };
}
