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

using System.Globalization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Pipeline;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Economy.Pipeline;

/// <summary>
/// Supplies the store items of the asking channel for the <c>store_item</c> picker kind. The saved value is the item
/// id; the secondary text is the cost. A list that cannot be read is unavailable, with the reason.
/// </summary>
internal sealed class StoreItemOptionProvider(ICatalogService catalog) : IPipelineOptionProvider
{
    public PipelineActionFieldKind Kind => PipelineActionFieldKind.StoreItem;

    public async Task<Result<PipelineOptionListResult>> GetOptionsAsync(
        Guid broadcasterId,
        PipelineOptionQuery request,
        CancellationToken ct = default
    )
    {
        Result<IReadOnlyList<CatalogItemDto>> items = await PipelineOptionPage.ReadAllAsync(page =>
            catalog.ListItemsAsync(broadcasterId, page, ct)
        );
        if (items.IsFailure)
            return PipelineOptionPage.Unavailable(items.ErrorMessage!);

        return PipelineOptionPage.Of(
            items.Value.Select(ToOption),
            PipelineOptionPage.WithOwnedIdValue(request)
        );
    }

    private static PipelineOption ToOption(CatalogItemDto item) =>
        PipelineOptionPage.Option(
            item.Id.ToString(),
            item.Name,
            item.Cost.ToString(CultureInfo.InvariantCulture)
        );
}
