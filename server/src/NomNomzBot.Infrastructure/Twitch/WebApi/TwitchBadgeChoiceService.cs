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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch.WebApi;

namespace NomNomzBot.Infrastructure.Twitch.WebApi;

/// <inheritdoc />
public sealed class TwitchBadgeChoiceService(ITwitchWebApiGateway gateway)
    : ITwitchBadgeChoiceService
{
    public async Task<Result<TwitchBadgeChoiceDto>> GetAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        Result<JsonElement> answer = await gateway.CallAsync(
            broadcasterId,
            TwitchWebOperation.ReadBadgeChoice,
            new Dictionary<string, string>(),
            cancellationToken
        );
        if (answer.IsFailure)
            return answer.WithValue<TwitchBadgeChoiceDto>(default!);

        return Result.Success(ToChoice(answer.Value));
    }

    public async Task<Result<TwitchBadgeChoiceDto>> SelectAsync(
        Guid broadcasterId,
        SelectTwitchBadgeDto choice,
        CancellationToken cancellationToken = default
    )
    {
        Result<JsonElement> answer = await gateway.CallAsync(
            broadcasterId,
            TwitchWebOperation.SelectBadge,
            new Dictionary<string, string>
            {
                ["badgeSetID"] = choice.SetId,
                ["badgeSetVersion"] = choice.Version,
            },
            cancellationToken
        );
        if (answer.IsFailure)
            return answer.WithValue<TwitchBadgeChoiceDto>(default!);

        return await GetAsync(broadcasterId, cancellationToken);
    }

    // The gateway already checked every field read here against the catalogue's expected shape.
    private static TwitchBadgeChoiceDto ToChoice(JsonElement data)
    {
        JsonElement self = data.GetProperty("user").GetProperty("self");
        List<TwitchWearableBadgeDto> badges =
        [
            .. self.GetProperty("availableBadges").EnumerateArray().Select(ToBadge),
        ];
        JsonElement selected = self.GetProperty("selectedBadge");
        if (selected.ValueKind != JsonValueKind.Object)
            return new(badges, SelectedSetId: null, SelectedVersion: null);

        return new(badges, TextOf(selected, "setID"), TextOf(selected, "version"));
    }

    private static TwitchWearableBadgeDto ToBadge(JsonElement badge) =>
        new(
            TextOf(badge, "setID"),
            TextOf(badge, "version"),
            TextOf(badge, "title"),
            TextOf(badge, "imageURL")
        );

    private static string TextOf(JsonElement node, string name)
    {
        if (
            !node.TryGetProperty(name, out JsonElement value)
            || value.ValueKind != JsonValueKind.String
        )
            return string.Empty;

        return value.GetString() ?? string.Empty;
    }
}
