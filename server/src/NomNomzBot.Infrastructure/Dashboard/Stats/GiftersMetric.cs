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

using NomNomzBot.Application.Dashboard.Dtos;
using NomNomzBot.Application.Dashboard.Stats;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Dashboard.Stats;

public sealed class GiftersMetric(StreamFactReader facts)
    : StreamMetric<List<StreamStatsNamedCountDto>>
{
    private const string Batch = "channel.subscription.gift";
    private const string Notice = "channel.subscription.gift.received";

    public override string Key => "gifters";

    protected override async Task<List<StreamStatsNamedCountDto>> ComputeAsync(
        StreamWindow window,
        CancellationToken ct
    )
    {
        List<StreamFact> gifts =
        [
            .. await facts.OfTypeAsync(window, Batch, ct),
            .. await facts.OfTypeAsync(window, Notice, ct),
        ];
        HiddenPeople hidden = await facts.HiddenAsync(window, ct);
        StreamPeople people = await facts.PeopleAsync(gifts, ct);

        return StreamRanking.All(
            gifts
                .Where(gift => !hidden.HasAccount(gift.Platform(), gift.Text("gifterUserId")))
                .GroupBy(gift => people.KeyOf(gift, "gifterDisplayName"))
                .Select(gifter =>
                    (
                        gifter.First().NameOf("gifterDisplayName"),
                        gifter
                            .GroupBy(gift => gift.Platform())
                            .Sum(onPlatform => GiftedOnPlatform(onPlatform))
                    )
                )
        );
    }

    // A gift batch event and its per-recipient notices describe the same gifts, so a gifter counts the larger
    // of the two. A single gift may arrive as a notice only, and a notice may be missing from a batch.
    private static int GiftedOnPlatform(IEnumerable<StreamFact> gifts)
    {
        ILookup<string, StreamFact> byType = gifts.ToLookup(gift => gift.Type);
        return Math.Max(byType[Batch].Sum(gift => gift.Int("giftCount")), byType[Notice].Count());
    }

    protected override void Assign(StreamStatsDto stats, List<StreamStatsNamedCountDto> result) =>
        stats.Gifters = result;
}
