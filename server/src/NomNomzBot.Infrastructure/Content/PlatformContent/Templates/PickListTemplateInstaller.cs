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

using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.PlatformContent;
using NomNomzBot.Application.PickLists.Dtos;
using NomNomzBot.Application.PickLists.Services;
using NomNomzBot.Domain.PickLists.Entities;
using NomNomzBot.Domain.PlatformContent.Entities;

namespace NomNomzBot.Infrastructure.Content.PlatformContent.Templates;

/// <summary>
/// Installs a <c>pick_list</c> template: adds the list through <see cref="IPickListService.CreateAsync"/> (the
/// same save path as the Pick Lists page), then stamps provenance. The name is the <c>{list.pick.name}</c> key,
/// so it is never renamed: a channel that already has a list with that name gets <c>ALREADY_EXISTS</c> instead
/// of a silently different key.
/// </summary>
public sealed partial class PickListTemplateInstaller(
    IApplicationDbContext db,
    IPickListService pickLists
) : IPlatformTemplateInstaller
{
    // The limits PickListService enforces on save.
    private const int MaxNameLength = 100;
    private const int MaxDescriptionLength = 500;
    private const int MaxItems = 500;
    private const int MaxItemLength = 500;

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex NamePattern();

    public string Kind => PlatformContentKinds.PickList;

    public string WriteActionKey => "picklists:write";

    public Task<Result> ValidatePayloadAsync(string payloadJson, CancellationToken ct = default)
    {
        Result<PickListTemplatePayload> parsed =
            PlatformTemplateJson.Parse<PickListTemplatePayload>(payloadJson);
        return Task.FromResult(parsed.IsFailure ? parsed : Validate(parsed.Value));
    }

    public async Task<Result<InstalledPlatformTemplateDto>> InstallAsync(
        PlatformTemplateInstall install,
        CancellationToken ct = default
    )
    {
        Result<PickListTemplatePayload> parsed =
            PlatformTemplateJson.Parse<PickListTemplatePayload>(install.PayloadJson);
        if (parsed.IsFailure)
            return parsed.WithValue<InstalledPlatformTemplateDto>(null!);
        PickListTemplatePayload payload = parsed.Value;

        Result valid = Validate(payload);
        if (valid.IsFailure)
            return valid.WithValue<InstalledPlatformTemplateDto>(null!);

        Result<PickListDto> created = await pickLists.CreateAsync(
            install.BroadcasterId,
            new(payload.Name.Trim(), payload.Description, [.. payload.Items]),
            ct
        );
        if (created.IsFailure)
            return created.WithValue<InstalledPlatformTemplateDto>(null!);

        PickList row = await db.PickLists.FirstAsync(
            p => p.Id == created.Value.Id && p.BroadcasterId == install.BroadcasterId,
            ct
        );
        row.Stamp(
            install.Source,
            PickListTemplatePayload.FromEntity(row).ComputeHash(),
            DateTime.UtcNow
        );
        await db.SaveChangesAsync(ct);

        return Result.Success(new InstalledPlatformTemplateDto(Kind, row.Id, row.Name));
    }

    public Task<IReadOnlyList<PlatformContentCopy>> ListCopiesAsync(
        Guid definitionId,
        CancellationToken ct = default
    ) =>
        PlatformTemplateCopies.ListAsync(
            db.PickLists,
            definitionId,
            row => row.Id,
            row => PickListTemplatePayload.FromEntity(row).ComputeHash(),
            ct
        );

    public async Task<Result> UpdateCopyAsync(
        PlatformTemplateCopyUpdate update,
        CancellationToken ct = default
    )
    {
        Result<PickListTemplatePayload> parsed =
            PlatformTemplateJson.Parse<PickListTemplatePayload>(update.PayloadJson);
        if (parsed.IsFailure)
            return parsed;
        PickListTemplatePayload payload = parsed.Value;

        Result valid = Validate(payload);
        if (valid.IsFailure)
            return valid;

        PickList? row = await db
            .PickLists.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                p =>
                    p.Id == update.RowId
                    && p.BroadcasterId == update.BroadcasterId
                    && p.DeletedAt == null,
                ct
            );
        if (row is null)
            return Result.Failure("The installed random response no longer exists.", "NOT_FOUND");

        // The name is the {list.pick.name} key the channel's pipelines reference, so the copy keeps the name
        // it was installed under; only the entries and description follow the new version.
        Result<PickListDto> updated = await pickLists.UpdateAsync(
            update.BroadcasterId,
            row.Id,
            new(row.Name, payload.Description, [.. payload.Items]),
            ct
        );
        if (updated.IsFailure)
            return updated;

        row.Stamp(
            update.Source,
            PickListTemplatePayload.FromEntity(row).ComputeHash(),
            DateTime.UtcNow
        );
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    private static Result Validate(PickListTemplatePayload payload)
    {
        string name = payload.Name.Trim();
        if (name.Length == 0)
            return Failure("A random response template needs a name.");
        if (name.Length > MaxNameLength)
            return Failure($"The list name is longer than {MaxNameLength} characters.");
        if (!NamePattern().IsMatch(name))
            return Failure(
                "A list name may contain only letters, numbers, underscores and hyphens."
            );
        if (payload.Description is { Length: > MaxDescriptionLength })
            return Failure($"The description is longer than {MaxDescriptionLength} characters.");

        List<string> items = [.. payload.Items.Where(i => !string.IsNullOrWhiteSpace(i))];
        if (items.Count == 0)
            return Failure("A random response template needs at least one entry.");
        if (items.Count > MaxItems)
            return Failure($"A random response holds at most {MaxItems} entries.");
        if (items.Any(i => i.Trim().Length > MaxItemLength))
            return Failure($"An entry is longer than {MaxItemLength} characters.");
        return Result.Success();
    }

    private static Result Failure(string message) => Result.Failure(message, "VALIDATION_FAILED");
}
