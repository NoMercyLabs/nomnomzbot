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
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using ChannelConfiguration = NomNomzBot.Domain.Platform.Entities.Configuration;

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>Keeps the saved sound delays of a channel as one JSON configuration row.</summary>
internal sealed class ObsSceneSoundDelayStore(IApplicationDbContext db, IEventBus eventBus)
    : IObsSceneSoundDelayStore
{
    internal const string ConfigKey = "obs:scene-sound-delays";

    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    public async Task<IReadOnlyList<ObsSceneSoundDelayDto>> GetAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    ) => Parse((await FindRowAsync(broadcasterId, ct))?.Value);

    public async Task<Result> SaveAsync(
        Guid broadcasterId,
        ObsSceneSoundDelayDto delay,
        CancellationToken ct = default
    )
    {
        if (
            string.IsNullOrWhiteSpace(delay.SceneName) || string.IsNullOrWhiteSpace(delay.InputName)
        )
            return Errors.ValidationFailed("Name the scene and the source.");
        if (delay.SyncOffsetMs is < ObsSyncOffsetLimits.MinMs or > ObsSyncOffsetLimits.MaxMs)
            return Errors.ValidationFailed(
                $"The delay must be between {ObsSyncOffsetLimits.MinMs} and {ObsSyncOffsetLimits.MaxMs} ms."
            );

        ChannelConfiguration? row = await FindRowAsync(broadcasterId, ct);
        if (row is null)
        {
            row = new() { BroadcasterId = broadcasterId, Key = ConfigKey };
            db.Configurations.Add(row);
        }

        List<ObsSceneSoundDelayDto> delays = Without(row, delay.SceneName, delay.InputName);
        delays.Add(delay);
        await WriteAsync(broadcasterId, row, delays, ct);
        return Result.Success();
    }

    public async Task<Result> ForgetAsync(
        Guid broadcasterId,
        string sceneName,
        string inputName,
        CancellationToken ct = default
    )
    {
        ChannelConfiguration? row = await FindRowAsync(broadcasterId, ct);
        if (row is not null)
            await WriteAsync(broadcasterId, row, Without(row, sceneName, inputName), ct);
        return Result.Success();
    }

    private async Task WriteAsync(
        Guid broadcasterId,
        ChannelConfiguration row,
        List<ObsSceneSoundDelayDto> delays,
        CancellationToken ct
    )
    {
        row.Value = JsonSerializer.Serialize(delays, Json);
        await db.SaveChangesAsync(ct);
        await eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "obs-scene-sound-delays",
                Action = "updated",
            },
            ct
        );
    }

    private static List<ObsSceneSoundDelayDto> Without(
        ChannelConfiguration row,
        string sceneName,
        string inputName
    ) =>
        [
            .. Parse(row.Value)
                .Where(saved => saved.SceneName != sceneName || saved.InputName != inputName),
        ];

    private Task<ChannelConfiguration?> FindRowAsync(Guid broadcasterId, CancellationToken ct) =>
        db.Configurations.FirstOrDefaultAsync(
            row => row.BroadcasterId == broadcasterId && row.Key == ConfigKey,
            ct
        );

    // A damaged row reads as nothing saved, so a scene change then leaves OBS alone.
    private static List<ObsSceneSoundDelayDto> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];

        try
        {
            return JsonSerializer.Deserialize<List<ObsSceneSoundDelayDto>>(json, Json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
