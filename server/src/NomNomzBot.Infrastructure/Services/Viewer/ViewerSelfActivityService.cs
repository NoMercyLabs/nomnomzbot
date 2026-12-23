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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Viewer;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Services.Viewer;

/// <summary>
/// The signed-in viewer's own chat lines and runnable commands. Every query is keyed on the caller: messages
/// by the caller's platform id under the channel's provider, last use by the caller's user id.
/// </summary>
public sealed class ViewerSelfActivityService(
    IApplicationDbContext db,
    IRoleResolver roles,
    IBuiltinCommandService builtins,
    ICommandArgumentService arguments
) : IViewerSelfActivityService
{
    public async Task<Result<PagedList<ViewerMessageDto>>> ListMessagesAsync(
        Guid channelId,
        Guid callerUserId,
        int page,
        int pageSize,
        CancellationToken ct = default
    )
    {
        Channel? channel = await db.Channels.FirstOrDefaultAsync(c => c.Id == channelId, ct);
        if (channel is null)
            return Errors.ChannelNotFound<PagedList<ViewerMessageDto>>(channelId.ToString());

        string? platformId = await ResolvePlatformIdAsync(callerUserId, channel.Provider, ct);
        if (platformId is null)
            return Result.Success(new PagedList<ViewerMessageDto>([], page, pageSize, 0));

        // A moderator deletion is a soft delete, so the global filter is lifted and the channel pinned by hand.
        IQueryable<NomNomzBot.Domain.Chat.Entities.ChatMessage> own = db
            .ChatMessages.IgnoreQueryFilters()
            .WrittenByPeople()
            .Where(m =>
                m.BroadcasterId == channelId
                && m.Provider == channel.Provider
                && m.UserId == platformId
            );
        int total = await own.CountAsync(ct);
        List<ViewerMessageDto> rows = await own.OrderByDescending(m => m.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(m => new ViewerMessageDto(m.Id, m.CreatedAt, m.Message, m.DeletedAt != null))
            .ToListAsync(ct);
        return Result.Success(new PagedList<ViewerMessageDto>(rows, page, pageSize, total));
    }

    public async Task<Result<IReadOnlyList<ViewerCommandDto>>> ListCommandsAsync(
        Guid channelId,
        Guid callerUserId,
        CancellationToken ct = default
    )
    {
        Result<int> level = await roles.ResolveEffectiveLevelAsync(callerUserId, channelId, ct);
        if (level.IsFailure)
            return level.WithValue<IReadOnlyList<ViewerCommandDto>>([]);

        IReadOnlyList<BuiltinCommandDto> enabledBuiltins = await ListEnabledBuiltinsAsync(
            channelId,
            ct
        );
        List<AuthoredCommand> authored = await ListEnabledAuthoredAsync(
            channelId,
            AlwaysOnWords(enabledBuiltins),
            ct
        );
        List<ViewerCommandDto> custom = await ListRunnableCustomAsync(
            channelId,
            authored,
            level.Value,
            ct
        );
        List<ViewerCommandDto> builtIn = ListRunnableBuiltins(
            enabledBuiltins,
            WordsOf(authored),
            level.Value
        );
        Dictionary<string, DateTime> lastUsed = await LastUsedByNameAsync(
            channelId,
            callerUserId,
            ct
        );

        IReadOnlyList<ViewerCommandDto> ordered = custom
            .Concat(builtIn)
            .Select(c =>
                c with
                {
                    LastUsedAt = lastUsed.TryGetValue(Normalize(c.Name), out DateTime at) switch
                    {
                        true => at,
                        false => null,
                    },
                }
            )
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Result.Success(ordered);
    }

    /// <summary>
    /// The channel's own enabled commands. One whose word is an always-on built-in's never runs
    /// (ChatMessageHandler), so it is left out.
    /// </summary>
    private async Task<List<AuthoredCommand>> ListEnabledAuthoredAsync(
        Guid channelId,
        HashSet<string> alwaysOn,
        CancellationToken ct
    )
    {
        List<AuthoredCommand> enabled = await db
            .Commands.Where(c => c.BroadcasterId == channelId && c.IsEnabled)
            .Select(c => new AuthoredCommand(
                c.Id,
                c.Name,
                c.Description,
                c.CooldownSeconds,
                c.UserCooldownSeconds,
                c.MinPermissionLevel,
                c.PrefixMode == "Default" && c.MatchMode != "Regex",
                c.Aliases
            ))
            .ToListAsync(ct);

        return [.. enabled.Where(c => !c.TypedWithPrefix || !alwaysOn.Contains(Normalize(c.Name)))];
    }

    private async Task<List<ViewerCommandDto>> ListRunnableCustomAsync(
        Guid channelId,
        List<AuthoredCommand> authored,
        int callerLevel,
        CancellationToken ct
    )
    {
        IReadOnlyDictionary<Guid, IReadOnlyList<CommandArgument>> taken =
            await arguments.ListForChannelAsync(channelId, ct);

        return
        [
            .. authored
                .Where(c => c.MinPermissionLevel <= callerLevel)
                .Select(c => new ViewerCommandDto(
                    c.Name,
                    c.Description,
                    ShownCooldown(c.CooldownSeconds, c.UserCooldownSeconds),
                    null,
                    c.Aliases,
                    taken.GetValueOrDefault(c.Id, [])
                )),
        ];
    }

    private async Task<IReadOnlyList<BuiltinCommandDto>> ListEnabledBuiltinsAsync(
        Guid channelId,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<BuiltinCommandDto>> listed = await builtins.ListAsync(
            channelId.ToString(),
            ct
        );
        return listed.IsSuccess ? [.. listed.Value.Where(b => b.IsEnabled)] : [];
    }

    private static bool AlwaysRuns(BuiltinCommandDto builtin) =>
        builtin.IsReserved || builtin.IsAlwaysOn;

    private static HashSet<string> AlwaysOnWords(IReadOnlyList<BuiltinCommandDto> enabled) =>
        [.. enabled.Where(AlwaysRuns).Select(b => Normalize(b.Name))];

    /// <summary>Every word a channel command answers to in place of a built-in, also above the caller's level.</summary>
    private static HashSet<string> WordsOf(List<AuthoredCommand> authored) =>
        [
            .. authored
                .Where(c => c.TypedWithPrefix)
                .SelectMany(c => c.Aliases.Prepend(c.Name))
                .Select(Normalize),
        ];

    private List<ViewerCommandDto> ListRunnableBuiltins(
        IReadOnlyList<BuiltinCommandDto> enabled,
        HashSet<string> authoredWords,
        int callerLevel
    )
    {
        return
        [
            .. enabled
                .Where(b => MinLevel(b) <= callerLevel)
                .Where(b => AlwaysRuns(b) || !authoredWords.Contains(Normalize(b.Name)))
                .Select(b => new ViewerCommandDto(
                    b.Name,
                    null,
                    ShownCooldown(
                        b.CooldownSecondsOverride ?? b.DefaultCooldownSeconds,
                        b.UserCooldownSecondsOverride ?? b.DefaultUserCooldownSeconds
                    ),
                    null,
                    [],
                    arguments.ListForBuiltin(b.BuiltinKey)
                )),
        ];
    }

    /// <summary>The window a viewer waits: the channel-wide one when set, else their own.</summary>
    private static int? ShownCooldown(int globalSeconds, int userSeconds)
    {
        if (globalSeconds > 0)
            return globalSeconds;

        return userSeconds > 0 ? userSeconds : null;
    }

    private static int MinLevel(BuiltinCommandDto builtin) =>
        PermissionLevelNames.ToLevelValue(
            builtin.MinPermissionLevelOverride ?? builtin.DefaultMinPermissionLevel
        ) ?? int.MaxValue;

    private async Task<Dictionary<string, DateTime>> LastUsedByNameAsync(
        Guid channelId,
        Guid callerUserId,
        CancellationToken ct
    )
    {
        List<(string Name, DateTime At)> runs = (
            await db
                .CommandUsages.Where(u =>
                    u.BroadcasterId == channelId && u.ViewerUserId == callerUserId
                )
                .Select(u => new { u.CommandNameSnapshot, u.CreatedAt })
                .ToListAsync(ct)
        )
            .Select(u => (u.CommandNameSnapshot, u.CreatedAt))
            .ToList();

        return runs.GroupBy(r => Normalize(r.Name)).ToDictionary(g => g.Key, g => g.Max(r => r.At));
    }

    private static string Normalize(string name) => name.TrimStart('!').ToLowerInvariant();

    private async Task<string?> ResolvePlatformIdAsync(
        Guid userId,
        string provider,
        CancellationToken ct
    )
    {
        string? linked = await db
            .UserIdentities.Where(i => i.UserId == userId && i.Provider == provider)
            .Select(i => i.ProviderUserId)
            .FirstOrDefaultAsync(ct);
        if (linked is not null || provider != AuthEnums.Platform.Twitch)
            return linked;

        return await db
            .Users.Where(u => u.Id == userId)
            .Select(u => u.TwitchUserId)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>TypedWithPrefix: chat runs it on the channel's own prefix and its name, like a built-in.</summary>
    private sealed record AuthoredCommand(
        Guid Id,
        string Name,
        string? Description,
        int CooldownSeconds,
        int UserCooldownSeconds,
        int MinPermissionLevel,
        bool TypedWithPrefix,
        List<string> Aliases
    );
}
