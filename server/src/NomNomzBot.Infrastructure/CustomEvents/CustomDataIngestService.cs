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

using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.CustomEvents.Services;
using NomNomzBot.Domain.CustomEvents.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.CustomEvents;

internal sealed class CustomDataIngestService : ICustomDataIngestService
{
    private const int MaxRawPayloadBytes = 64 * 1024; // 64 KB raw cap (spec D4)

    private readonly IApplicationDbContext _db;
    private readonly IEventBus _eventBus;
    private readonly ICacheService _cache;

    public CustomDataIngestService(
        IApplicationDbContext db,
        IEventBus eventBus,
        ICacheService cache
    )
    {
        _db = db;
        _eventBus = eventBus;
        _cache = cache;
    }

    public Task<Result> IngestAsync(
        Guid broadcasterId,
        Guid sourceId,
        string rawPayload,
        CancellationToken ct = default
    ) => IngestAsync(broadcasterId, sourceId, rawPayload, isTest: false, ct);

    public Task<Result> IngestTestAsync(
        Guid broadcasterId,
        Guid sourceId,
        string samplePayload,
        CancellationToken ct = default
    ) => IngestAsync(broadcasterId, sourceId, samplePayload, isTest: true, ct);

    private async Task<Result> IngestAsync(
        Guid broadcasterId,
        Guid sourceId,
        string rawPayload,
        bool isTest,
        CancellationToken ct
    )
    {
        Domain.CustomEvents.Entities.CustomDataSource? source =
            await _db.CustomDataSources.FirstOrDefaultAsync(
                s =>
                    s.BroadcasterId == broadcasterId
                    && s.Id == sourceId
                    && s.IsEnabled
                    && s.DeletedAt == null,
                ct
            );

        if (source is null)
            return Result.Failure(
                "This custom data source is switched off or removed.",
                "SOURCE_NOT_FOUND"
            );

        string sourceName = source.Name;

        // Clamp raw payload size
        string boundedRaw =
            rawPayload.Length > MaxRawPayloadBytes ? rawPayload[..MaxRawPayloadBytes] : rawPayload;

        // Extract named fields from the raw payload via JSONPath — a broken mapping among several correct ones
        // still lets the working fields through; the broken one is recorded as a per-field error, not dropped.
        (Dictionary<string, string> fields, Dictionary<string, string> fieldErrors) = ExtractFields(
            boundedRaw,
            source.FieldMapJson
        );

        // Stamp last-received and persist
        source.LastReceivedAt = DateTime.UtcNow;
        source.LastFieldErrorsJson =
            fieldErrors.Count == 0 ? null : JsonConvert.SerializeObject(fieldErrors);
        await _db.SaveChangesAsync(ct);

        // Update the latest-value cache (D4): TTL 24 h — transient fast-access store
        string cacheKey = $"customdata:{broadcasterId}:{sourceName}";
        await _cache.SetAsync(
            cacheKey,
            new CustomDataLatestValue(sourceName, fields, boundedRaw, source.LastReceivedAt.Value),
            TimeSpan.FromHours(24),
            ct
        );

        // Publish the domain event — fires pipeline triggers and feeds overlays
        CustomDataReceivedEvent domainEvent = new()
        {
            BroadcasterId = broadcasterId,
            SourceName = sourceName,
            Fields = fields,
            RawPayload = boundedRaw,
            IsTest = isTest,
        };
        await _eventBus.PublishAsync(domainEvent, ct);
        await _eventBus.PublishAsync(
            new CustomDataSourceChangedEvent
            {
                BroadcasterId = broadcasterId,
                SourceName = sourceName,
                Change = "received",
            },
            ct
        );

        return Result.Success();
    }

    /// <summary>
    /// Extracts the field-map's named fields from the raw JSON payload. Each mapping is evaluated independently: a
    /// field whose JSONPath resolves lands in the returned values; a field whose path is malformed, or does not
    /// match anything in this payload, lands in the returned errors instead — it never aborts extraction of the
    /// other, working fields (S100).
    /// </summary>
    private static (
        Dictionary<string, string> Fields,
        Dictionary<string, string> FieldErrors
    ) ExtractFields(string rawPayload, string fieldMapJson)
    {
        Dictionary<string, string> result = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> errors = new(StringComparer.OrdinalIgnoreCase);

        Dictionary<string, string>? fieldMap = null;
        try
        {
            fieldMap = JsonConvert.DeserializeObject<Dictionary<string, string>>(fieldMapJson);
        }
        catch
        {
            // Malformed field-map — return empty (caller gets raw only)
        }

        if (fieldMap is null || fieldMap.Count == 0)
            return (result, errors);

        JObject jObj;
        try
        {
            jObj = JObject.Parse(rawPayload);
        }
        catch
        {
            // Non-JSON payload — every mapping fails to resolve against it.
            foreach (string field in fieldMap.Keys)
                errors[field] = "The payload was not valid JSON.";
            return (result, errors);
        }

        foreach (KeyValuePair<string, string> mapping in fieldMap)
        {
            try
            {
                JToken? token = jObj.SelectToken(mapping.Value);
                if (token is not null)
                    result[mapping.Key] = token.ToString();
                else
                    errors[mapping.Key] =
                        $"Path '{mapping.Value}' did not match anything in the payload.";
            }
            catch (Exception ex) when (ex is JsonException or FormatException)
            {
                errors[mapping.Key] = $"Malformed JSON path '{mapping.Value}': {ex.Message}";
            }
        }

        return (result, errors);
    }
}

/// <summary>Shape persisted in the latest-value cache for a source (D4).</summary>
public sealed record CustomDataLatestValue(
    string SourceName,
    IReadOnlyDictionary<string, string> Fields,
    string RawPayload,
    DateTime ReceivedAt
);
