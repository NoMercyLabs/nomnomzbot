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

using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Common.Picking;
using NomNomzBot.Application.PickLists.Dtos;
using NomNomzBot.Application.PickLists.Services;
using NomNomzBot.Domain.PickLists.Entities;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.PickLists;

/// <summary>
/// The generic named pick-list service. Writes are single-table (no sequence, no transaction) so they save
/// directly through the DbContext; every query goes through <c>IgnoreQueryFilters</c>
/// with an explicit <c>BroadcasterId</c> + <c>DeletedAt == null</c> predicate, so an operator acting on a channel
/// they moderate is never blinded by the global tenant filter (unique-index-audit) — the scoping is explicit.
/// </summary>
public sealed partial class PickListService : IPickListService
{
    /// <summary>The <see cref="ChannelConfigChangedEvent.Domain"/> tag for this config surface (dashboard live-sync).</summary>
    private const string ConfigDomain = "picklists";

    private const int MaxNameLength = 100;
    private const int MaxDescriptionLength = 500;
    private const int MaxItems = 500;
    private const int MaxItemLength = 500;
    private const int MaxSampleNames = 5;

    // One change of a list's entries at a time, across every scope, so no change overwrites another.
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> EntryGates = new();

    private readonly IApplicationDbContext _db;
    private readonly IEventBus _eventBus;
    private readonly IPipelineStepReferenceScanner _stepReferences;

    public PickListService(
        IApplicationDbContext db,
        IEventBus eventBus,
        IPipelineStepReferenceScanner stepReferences
    )
    {
        _db = db;
        _eventBus = eventBus;
        _stepReferences = stepReferences;
    }

    public async Task<Result<PagedList<PickListDto>>> ListAsync(
        Guid broadcasterId,
        PickListSearch search,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<PickList> query = _db
            .PickLists.IgnoreQueryFilters()
            .Where(p => p.BroadcasterId == broadcasterId && p.DeletedAt == null);

        if (!string.IsNullOrWhiteSpace(search.Term))
        {
            string term = search.Term.Trim();
            query = query.Where(p =>
                EF.Functions.Like(p.Name, $"%{term}%")
                || (p.Description != null && EF.Functions.Like(p.Description, $"%{term}%"))
            );
        }

        IOrderedQueryable<PickList>? ordered = pagination.SortBy?.ToLowerInvariant() switch
        {
            null or "" or "name" => query.OrderBy(
                p => p.Name.ToLower(),
                pagination.IsDescending(natural: false)
            ),
            "updated" => query.OrderBy(p => p.UpdatedAt, pagination.IsDescending(natural: true)),
            "created" => query.OrderBy(p => p.CreatedAt, pagination.IsDescending(natural: true)),
            _ => null,
        };
        if (ordered is null)
            return Errors.UnknownSort<PagedList<PickListDto>>(
                pagination.SortBy,
                "name",
                "updated",
                "created"
            );

        int total = await query.CountAsync(ct);

        // Materialise the page before mapping: Items is a JSON collection, so the DTO projection runs in memory.
        List<PickList> rows = await ordered
            .ThenBy(p => p.Id)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);

        List<PickListDto> items = [.. rows.Select(ToDto)];
        return Result.Success(
            new PagedList<PickListDto>(items, pagination.Page, pagination.PageSize, total)
        );
    }

    public async Task<Result<PickListDto>> GetAsync(
        Guid broadcasterId,
        Guid id,
        CancellationToken ct = default
    )
    {
        PickList? list = await _db
            .PickLists.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                p => p.BroadcasterId == broadcasterId && p.Id == id && p.DeletedAt == null,
                ct
            );

        if (list is null)
            return Errors.NotFound<PickListDto>("Random response", id.ToString());

        return Result.Success(ToDto(list));
    }

    public async Task<Result<PickListDto>> GetByNameAsync(
        Guid broadcasterId,
        string name,
        CancellationToken ct = default
    )
    {
        string trimmed = name.Trim();
        if (trimmed.Length == 0)
            return Result.Failure<PickListDto>(
                "A random response name is required.",
                "VALIDATION_FAILED"
            );

        PickList? list = await _db
            .PickLists.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                p => p.BroadcasterId == broadcasterId && p.Name == trimmed && p.DeletedAt == null,
                ct
            );

        if (list is null)
            return Errors.NotFound<PickListDto>("Random response", trimmed);

        return Result.Success(ToDto(list));
    }

    public async Task<Result<PickListDto>> CreateAsync(
        Guid broadcasterId,
        CreatePickListRequest request,
        CancellationToken ct = default
    )
    {
        Result<ValidatedInput> validated = Validate(
            request.Name,
            request.Description,
            request.Items
        );
        if (validated.IsFailure)
            return Result.Failure<PickListDto>(validated.ErrorMessage, validated.ErrorCode);
        ValidatedInput input = validated.Value;

        bool channelExists = await _db.Channels.AnyAsync(c => c.Id == broadcasterId, ct);
        if (!channelExists)
            return Errors.ChannelNotFound<PickListDto>(broadcasterId.ToString());

        // Bypass the tenant filter and scope explicitly, catching a soft-deleted namesake so it is revived rather
        // than orphaned behind the DeletedAt-filtered unique index (mirrors SupporterConnectionService).
        PickList? existing = await _db
            .PickLists.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.BroadcasterId == broadcasterId && p.Name == input.Name, ct);

        if (existing is not null && existing.DeletedAt is null)
            return Result.Failure<PickListDto>(
                $"A random response named '{input.Name}' already exists.",
                "ALREADY_EXISTS"
            );

        PickList list;
        if (existing is not null)
        {
            existing.DeletedAt = null;
            existing.Description = input.Description;
            existing.Items = input.Items;
            list = existing;
        }
        else
        {
            list = new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = broadcasterId,
                Name = input.Name,
                Description = input.Description,
                Items = input.Items,
            };
            _db.PickLists.Add(list);
        }

        await _db.SaveChangesAsync(ct);
        await PublishChangedAsync(broadcasterId, list.Id, "created", ct);

        return Result.Success(ToDto(list));
    }

    public async Task<Result<PickListDto>> UpdateAsync(
        Guid broadcasterId,
        Guid id,
        UpdatePickListRequest request,
        CancellationToken ct = default
    )
    {
        Result<ValidatedInput> validated = Validate(
            request.Name,
            request.Description,
            request.Items
        );
        if (validated.IsFailure)
            return Result.Failure<PickListDto>(validated.ErrorMessage, validated.ErrorCode);
        ValidatedInput input = validated.Value;

        PickList? list = await _db
            .PickLists.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                p => p.BroadcasterId == broadcasterId && p.Id == id && p.DeletedAt == null,
                ct
            );

        if (list is null)
            return Errors.NotFound<PickListDto>("Random response", id.ToString());

        // A rename must not collide with another live list on this channel.
        if (!string.Equals(list.Name, input.Name, StringComparison.Ordinal))
        {
            bool nameTaken = await _db
                .PickLists.IgnoreQueryFilters()
                .AnyAsync(
                    p =>
                        p.BroadcasterId == broadcasterId
                        && p.Name == input.Name
                        && p.DeletedAt == null
                        && p.Id != id,
                    ct
                );
            if (nameTaken)
                return Result.Failure<PickListDto>(
                    $"A random response named '{input.Name}' already exists.",
                    "ALREADY_EXISTS"
                );
        }

        list.Name = input.Name;
        list.Description = input.Description;
        list.Items = input.Items;

        await _db.SaveChangesAsync(ct);
        await PublishChangedAsync(broadcasterId, list.Id, "updated", ct);

        return Result.Success(ToDto(list));
    }

    public async Task<Result<PickListDto>> ChangeEntryAsync(
        Guid broadcasterId,
        string name,
        string entry,
        bool add,
        CancellationToken ct = default
    )
    {
        string wanted = entry.Trim();
        if (wanted.Length == 0)
            return Result.Failure<PickListDto>("There is no entry text.", "VALIDATION_FAILED");

        string listName = name.Trim();
        Guid? id = await _db
            .PickLists.IgnoreQueryFilters()
            .Where(p =>
                p.BroadcasterId == broadcasterId && p.Name == listName && p.DeletedAt == null
            )
            .Select(p => (Guid?)p.Id)
            .FirstOrDefaultAsync(ct);
        if (id is null)
            return Errors.NotFound<PickListDto>("Random response", listName);

        SemaphoreSlim gate = EntryGates.GetOrAdd(id.Value, _ => new(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            return await ChangeGatedAsync(broadcasterId, id.Value, wanted, add, ct);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<Result<PickListDto>> ChangeGatedAsync(
        Guid broadcasterId,
        Guid id,
        string entry,
        bool add,
        CancellationToken ct
    )
    {
        PickList list = await _db.PickLists.IgnoreQueryFilters().FirstAsync(p => p.Id == id, ct);
        // A copy read before the gate would miss what another change just saved.
        await _db.PickLists.Entry(list).ReloadAsync(ct);

        bool Same(string item) => string.Equals(item, entry, StringComparison.OrdinalIgnoreCase);
        if (list.Items.Any(Same) == add)
            return Result.Success(ToDto(list));

        List<string> items = add switch
        {
            true => [.. list.Items, entry],
            false => [.. list.Items.Where(item => !Same(item))],
        };
        Result<ValidatedInput> validated = Validate(list.Name, list.Description, items);
        if (validated.IsFailure)
            return Result.Failure<PickListDto>(validated.ErrorMessage, validated.ErrorCode);

        list.Items = validated.Value.Items;
        await _db.SaveChangesAsync(ct);
        await PublishChangedAsync(broadcasterId, list.Id, "updated", ct);
        return Result.Success(ToDto(list));
    }

    public async Task<Result> DeleteAsync(
        Guid broadcasterId,
        Guid id,
        CancellationToken ct = default
    )
    {
        PickList? list = await _db
            .PickLists.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                p => p.BroadcasterId == broadcasterId && p.Id == id && p.DeletedAt == null,
                ct
            );

        if (list is null)
            return Errors.NotFound<PickListDto>("Random response", id.ToString());

        // Soft-delete via the SoftDeleteInterceptor; the row survives with DeletedAt stamped and its name freed.
        _db.PickLists.Remove(list);
        await _db.SaveChangesAsync(ct);
        await PublishChangedAsync(broadcasterId, list.Id, "deleted", ct);

        return Result.Success();
    }

    public async Task<Result<string>> PickRandomAsync(
        Guid broadcasterId,
        string name,
        CancellationToken ct = default
    )
    {
        string trimmed = name.Trim();
        if (trimmed.Length == 0)
            return Result.Failure<string>(
                "A random response name is required.",
                "VALIDATION_FAILED"
            );

        PickList? list = await _db
            .PickLists.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                p => p.BroadcasterId == broadcasterId && p.Name == trimmed && p.DeletedAt == null,
                ct
            );

        if (list is null)
            return Errors.NotFound<string>("Random response", trimmed);

        if (list.Items.Count == 0)
            return Result.Failure<string>(
                $"Random response '{trimmed}' is empty.",
                "PICKLIST_EMPTY"
            );

        return Result.Success(NoImmediateRepeatPicker.Pick(list.Items, $"picklist:{list.Id}"));
    }

    private Task PublishChangedAsync(
        Guid broadcasterId,
        Guid id,
        string action,
        CancellationToken ct
    ) =>
        _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = ConfigDomain,
                EntityId = id.ToString(),
                Action = action,
            },
            ct
        );

    private static PickListDto ToDto(PickList p) =>
        new(p.Id, p.Name, p.Description, [.. p.Items], p.CreatedAt, p.UpdatedAt);

    /// <summary>Normalises and range-checks a create/update payload before it touches the database.</summary>
    private static Result<ValidatedInput> Validate(
        string? name,
        string? description,
        List<string>? items
    )
    {
        string trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Length == 0)
            return Result.Failure<ValidatedInput>(
                "A random response name is required.",
                "VALIDATION_FAILED"
            );
        if (trimmedName.Length > MaxNameLength)
            return Result.Failure<ValidatedInput>(
                $"Random response name cannot exceed {MaxNameLength} characters.",
                "VALIDATION_FAILED"
            );
        // The name is used verbatim as the {list.pick.<name>} template key, so it is restricted to a clean slug
        // (no braces/spaces that would make the placeholder ambiguous).
        if (!NamePattern().IsMatch(trimmedName))
            return Result.Failure<ValidatedInput>(
                "A random response name may contain only letters, numbers, underscores, and hyphens.",
                "VALIDATION_FAILED"
            );

        string? trimmedDescription = string.IsNullOrWhiteSpace(description) switch
        {
            true => null,
            false => description.Trim(),
        };
        if (trimmedDescription is { Length: > MaxDescriptionLength })
            return Result.Failure<ValidatedInput>(
                $"Random response description cannot exceed {MaxDescriptionLength} characters.",
                "VALIDATION_FAILED"
            );

        List<string> cleaned =
            items?.Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => i.Trim()).ToList() ?? [];
        if (cleaned.Count > MaxItems)
            return Result.Failure<ValidatedInput>(
                $"A random response cannot hold more than {MaxItems} entries.",
                "VALIDATION_FAILED"
            );
        if (cleaned.Any(i => i.Length > MaxItemLength))
            return Result.Failure<ValidatedInput>(
                $"A random response entry cannot exceed {MaxItemLength} characters.",
                "VALIDATION_FAILED"
            );

        return Result.Success(new ValidatedInput(trimmedName, trimmedDescription, cleaned));
    }

    private readonly record struct ValidatedInput(
        string Name,
        string? Description,
        List<string> Items
    );

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex NamePattern();

    /// <summary>
    /// Counts what uses this list: the <c>pick_from_list</c> steps (the action stores the list's id OR its name
    /// in config), and the step text and command replies that hold any token form of the list.
    /// </summary>
    public Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        Guid broadcasterId,
        Guid id,
        CancellationToken ct = default
    ) => ScanUsersAsync(broadcasterId, id, includeId: true, ct);

    /// <summary>
    /// Counts what a rename breaks: only the uses that hold the NAME. A step that holds the id survives it.
    /// </summary>
    public Task<Result<BlastRadiusDto>> GetRenameBlastRadiusAsync(
        Guid broadcasterId,
        Guid id,
        CancellationToken ct = default
    ) => ScanUsersAsync(broadcasterId, id, includeId: false, ct);

    private async Task<Result<BlastRadiusDto>> ScanUsersAsync(
        Guid broadcasterId,
        Guid id,
        bool includeId,
        CancellationToken ct
    )
    {
        PickList? list = await _db.PickLists.FirstOrDefaultAsync(
            row => row.BroadcasterId == broadcasterId && row.Id == id,
            ct
        );
        if (list is null)
            return Errors.NotFound<BlastRadiusDto>("Random response", id.ToString());

        TextReference Read(string text) => PickListReferences.Read(text, list.Name);
        List<string> listTokens = includeId ? [list.Id.ToString(), list.Name] : [list.Name];

        Result<PipelineStepReferenceScan> listField = await _stepReferences.ScanAsync(
            broadcasterId,
            ["list"],
            listTokens,
            ct: ct
        );
        Result<PipelineStepReferenceScan> stepText = await _stepReferences.ScanStepTextAsync(
            broadcasterId,
            Read,
            ct
        );
        Result<CommandReplyReferenceScan> replies = await _stepReferences.ScanCommandRepliesAsync(
            broadcasterId,
            Read,
            ct
        );

        if (listField.IsFailure)
            return ScanFailure(listField.ErrorMessage, listField.ErrorCode);
        if (stepText.IsFailure)
            return ScanFailure(stepText.ErrorMessage, stepText.ErrorCode);
        if (replies.IsFailure)
            return ScanFailure(replies.ErrorMessage, replies.ErrorCode);

        int stepCount = listField.Value.MatchCount + stepText.Value.MatchCount;
        List<string> pipelineNames =
        [
            .. listField
                .Value.PipelineNames.Union(stepText.Value.PipelineNames)
                .Order(StringComparer.OrdinalIgnoreCase)
                .Take(MaxSampleNames),
        ];

        List<BlastRadiusCategoryDto> categories = [];
        if (stepCount > 0)
            categories.Add(
                new BlastRadiusCategoryDto(
                    BlastRadiusCategoryKeys.PipelineSteps,
                    stepCount,
                    pipelineNames
                )
            );
        if (replies.Value.MatchCount > 0)
            categories.Add(
                new BlastRadiusCategoryDto(
                    BlastRadiusCategoryKeys.Commands,
                    replies.Value.MatchCount,
                    replies.Value.CommandNames
                )
            );

        bool isMinimum =
            listField.Value.IsMinimum || stepText.Value.IsMinimum || replies.Value.IsMinimum;

        return Result<BlastRadiusDto>.Success(new BlastRadiusDto(categories, isMinimum));
    }

    private static Result<BlastRadiusDto> ScanFailure(string? message, string? code) =>
        Result<BlastRadiusDto>.Failure(
            message ?? "The reference scan failed.",
            code ?? "SCAN_FAILED"
        );
}
