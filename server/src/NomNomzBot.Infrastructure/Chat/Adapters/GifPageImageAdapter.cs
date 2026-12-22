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

using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Application.Chat.Services;

namespace NomNomzBot.Infrastructure.Chat.Adapters;

public sealed class GifPageImageAdapter(ILinkPreviewService previews) : IChatDecorationAdapter
{
    public int Order => 95;

    public bool AppliesTo(ChatDecorationContext context) => previews is null;

    public Task DecorateAsync(ChatDecorationContext context, CancellationToken ct = default) =>
        Task.CompletedTask;
}
