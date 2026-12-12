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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Application.Contracts.Pipeline;
using NomNomzBot.Domain.Discord.Entities;

namespace NomNomzBot.Infrastructure.Discord.Pipeline;

/// <summary>
/// Supplies the channels a message can go to for the <c>discord_channel</c> resource-picker kind
/// (S-RICH-PICKERS). The list comes from the server picked in the <c>server</c> field beside it, or the
/// channel's first active link. A channel the bot cannot post in stays listed, unavailable, with Discord's
/// reason. <see cref="PipelineOption.SecondaryText"/> is the channel type plus its parent category.
/// </summary>
internal sealed class DiscordChannelOptionProvider
    : DiscordGuildOptionProviderBase,
        IPipelineOptionProvider
{
    private const string ServerField = "server";
    private const int CategoryType = 4;
    private const int ForumType = 15;

    private readonly IDiscordGuildDirectoryService _directory;

    public DiscordChannelOptionProvider(
        IApplicationDbContext db,
        IDiscordGuildDirectoryService directory
    )
        : base(db)
    {
        _directory = directory;
    }

    public PipelineActionFieldKind Kind => PipelineActionFieldKind.DiscordChannel;

    public async Task<Result<PipelineOptionListResult>> GetOptionsAsync(
        Guid broadcasterId,
        PipelineOptionQuery request,
        CancellationToken ct = default
    )
    {
        Result<DiscordGuildConnection> connectionResult = await ResolveActiveConnectionAsync(
            broadcasterId,
            request.ContextValue(ServerField),
            ct
        );
        if (connectionResult.IsFailure)
            return Result.Success(
                PipelineOptionListResult.Unavailable(connectionResult.ErrorMessage!)
            );

        Result<IReadOnlyList<DiscordPostableChannelDto>> channels =
            await _directory.GetPostableGuildChannelsAsync(
                broadcasterId,
                connectionResult.Value.Id,
                ct
            );
        if (channels.IsFailure)
            return Result.Success(
                PipelineOptionListResult.Unavailable(
                    channels.ErrorMessage ?? "Could not read the guild's channels from Discord."
                )
            );

        Dictionary<string, string?> namesById = channels.Value.ToDictionary(c => c.Id, c => c.Name);

        IEnumerable<DiscordPostableChannelDto> filtered = channels.Value.Where(c =>
            c.Type is not CategoryType and not ForumType
        );
        if (request.IsValueLookup)
            filtered = filtered.Where(c =>
                string.Equals(c.Id, request.Value, StringComparison.Ordinal)
            );
        else if (!string.IsNullOrWhiteSpace(request.Search))
            filtered = filtered.Where(c =>
                c.Name is not null
                && c.Name.Contains(request.Search, StringComparison.OrdinalIgnoreCase)
            );

        List<DiscordPostableChannelDto> ordered = [.. filtered.OrderBy(c => c.Position)];
        int total = ordered.Count;
        List<PipelineOption> page =
        [
            .. ordered
                .Skip((request.Pagination.Page - 1) * request.Pagination.PageSize)
                .Take(request.Pagination.PageSize)
                .Select(c => ToOption(c, namesById)),
        ];

        return Result.Success(PipelineOptionListResult.Of(page, total));
    }

    private static PipelineOption ToOption(
        DiscordPostableChannelDto channel,
        IReadOnlyDictionary<string, string?> namesById
    )
    {
        string typeName = ChannelTypeName(channel.Type);
        string? parentName =
            channel.ParentId is not null
            && namesById.TryGetValue(channel.ParentId, out string? name)
                ? name
                : null;
        string secondaryText = parentName is null ? typeName : $"{typeName} · {parentName}";

        return channel.CanPost switch
        {
            true => new PipelineOption(
                channel.Id,
                channel.Name ?? channel.Id,
                secondaryText,
                ImageUrl: null,
                PipelineOptionState.Selectable
            ),
            false => new PipelineOption(
                channel.Id,
                channel.Name ?? channel.Id,
                secondaryText,
                ImageUrl: null,
                PipelineOptionState.Unavailable,
                channel.UnavailableReason
            ),
        };
    }

    // Discord channel type ids (discord.md §3.5) — 0 text, 2 voice, 4 category, 5 announcement, 13 stage, 15 forum.
    private static string ChannelTypeName(int type) =>
        type switch
        {
            0 => "Text",
            2 => "Voice",
            4 => "Category",
            5 => "Announcement",
            13 => "Stage",
            15 => "Forum",
            _ => "Channel",
        };
}
