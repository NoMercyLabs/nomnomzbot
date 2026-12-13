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
using NomNomzBot.Application.Assets.Services;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Domain.Assets.Entities;
using NomNomzBot.Infrastructure.Assets.Media;

namespace NomNomzBot.Infrastructure.Assets;

internal sealed partial class ChannelAssetService : IChannelAssetService
{
    internal const long MaxAssetBytes = 8 * 1024 * 1024; // 8 MB per asset — safety baseline, never tier-scaled
    internal const long MaxVideoBytes = 25 * 1024 * 1024; // a short clip is bigger than a picture; still a fixed ceiling

    private readonly IApplicationDbContext _db;
    private readonly IChannelAssetStore _store;
    private readonly IResourceQuotaService _quota;
    private readonly IPipelineStepReferenceScanner _stepReferences;

    public ChannelAssetService(
        IApplicationDbContext db,
        IChannelAssetStore store,
        IResourceQuotaService quota,
        IPipelineStepReferenceScanner stepReferences
    )
    {
        _db = db;
        _store = store;
        _quota = quota;
        _stepReferences = stepReferences;
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{1,50}$")]
    private static partial Regex NameSlug();

    public async Task<Result<PagedList<ChannelAssetDto>>> ListAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        List<ChannelAssetDto> items = await _db
            .ChannelAssets.Where(a => a.BroadcasterId == broadcasterId)
            .OrderBy(a => a.Name)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .Select(a => ToDto(a))
            .ToListAsync(ct);

        int total = await _db.ChannelAssets.CountAsync(a => a.BroadcasterId == broadcasterId, ct);

        return Result<PagedList<ChannelAssetDto>>.Success(
            new(items, pagination.Page, pagination.PageSize, total)
        );
    }

    public async Task<Result<ChannelAssetDto>> GetAsync(
        Guid broadcasterId,
        Guid id,
        CancellationToken ct = default
    )
    {
        ChannelAsset? asset = await _db.ChannelAssets.FirstOrDefaultAsync(
            a => a.BroadcasterId == broadcasterId && a.Id == id,
            ct
        );

        return (asset is null) switch
        {
            true => Result<ChannelAssetDto>.Failure("Asset not found.", "NOT_FOUND"),
            false => Result<ChannelAssetDto>.Success(ToDto(asset)),
        };
    }

    public async Task<Result<ChannelAssetDto>> UploadAsync(
        Guid broadcasterId,
        Guid actorUserId,
        UploadChannelAssetRequest request,
        CancellationToken ct = default
    )
    {
        if (!NameSlug().IsMatch(request.Name))
            return Result<ChannelAssetDto>.Failure(
                "Asset name must be 1-50 characters of letters, digits, '-' or '_' (it becomes part of the URL).",
                "INVALID_NAME"
            );

        // Buffer the upload (the controller caps the request envelope) so we can sniff, size-check, and store.
        using MemoryStream ms = new();
        await request.Content.CopyToAsync(ms, ct);

        // The hard ceiling comes first; the kind's own cap follows once the content is sniffed.
        if (ms.Length > MaxVideoBytes)
            return Result<ChannelAssetDto>.Failure(
                $"Asset exceeds the {MaxVideoBytes / 1024 / 1024} MB size limit.",
                "SIZE_EXCEEDED"
            );

        // Sniff the leading bytes — the declared content type is never trusted.
        byte[] buffer = ms.GetBuffer();
        int sampleLength = (int)Math.Min(ms.Length, MediaSniffer.SampleLength);
        byte[] sample = new byte[sampleLength];
        Array.Copy(buffer, sample, sampleLength);

        string? sniffedMime = MediaSniffer.Sniff(sample, sampleLength);
        if (sniffedMime is null)
            return Result<ChannelAssetDto>.Failure(
                "File content is not a supported asset format (png, jpeg, gif, webp, svg, mp4, webm, mp3, ogg, wav, woff2, woff, ttf, otf).",
                "INVALID_FORMAT"
            );

        long kindCap = sniffedMime.StartsWith("video/", StringComparison.Ordinal) switch
        {
            true => MaxVideoBytes,
            false => MaxAssetBytes,
        };
        if (ms.Length > kindCap)
            return Result<ChannelAssetDto>.Failure(
                $"Asset exceeds the {kindCap / 1024 / 1024} MB size limit.",
                "SIZE_EXCEEDED"
            );

        ChannelAsset? existing = await _db.ChannelAssets.FirstOrDefaultAsync(
            a => a.BroadcasterId == broadcasterId && a.Name == request.Name,
            ct
        );

        // Per-channel budget — tier-scaled, resolved through the SAME seam (IResourceQuotaService →
        // LimitedResourceRegistry) that GET billing/usage reports from, so the ceiling shown to the
        // user is the ceiling that refuses them. Everything live except the row being replaced, plus
        // the new payload.
        Guid? replacedId = existing?.Id;
        long usedBytes = await _db
            .ChannelAssets.Where(a =>
                a.BroadcasterId == broadcasterId && (replacedId == null || a.Id != replacedId)
            )
            .SumAsync(a => a.SizeBytes, ct);
        Result<QuotaCheckDto> budgetCheck = await _quota.CheckAsync(
            broadcasterId,
            "channel_asset_storage_bytes",
            usedBytes + ms.Length,
            ct
        );
        if (!budgetCheck.IsSuccess)
            return Result<ChannelAssetDto>.Failure(budgetCheck.ErrorMessage, budgetCheck.ErrorCode);
        if (!budgetCheck.Value.Allowed)
            return Result<ChannelAssetDto>.Failure(
                string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "This upload would use {0:F1} MB of your {1:F0} MB channel asset storage limit.",
                    (usedBytes + ms.Length) / 1024.0 / 1024.0,
                    budgetCheck.Value.Limit / 1024.0 / 1024.0
                ),
                "CHANNEL_BUDGET_EXCEEDED"
            );

        ms.Position = 0;
        Result<string> storeResult = await _store.PutAsync(
            broadcasterId,
            request.FileName,
            ms,
            sniffedMime,
            ct
        );
        if (!storeResult.IsSuccess)
            return Result<ChannelAssetDto>.Failure(storeResult.ErrorMessage, storeResult.ErrorCode);

        if (existing is not null)
        {
            // Replace in place: one live row per name, the serving URL never moves.
            string oldStorageKey = existing.StorageKey;
            existing.DisplayName = request.DisplayName;
            existing.Kind = MediaSniffer.KindOf(sniffedMime);
            existing.MimeType = sniffedMime;
            existing.StorageKey = storeResult.Value;
            existing.SizeBytes = ms.Length;
            existing.CreatedByUserId = actorUserId;
            await _db.SaveChangesAsync(ct);
            await _store.DeleteAsync(oldStorageKey, ct);
            return Result<ChannelAssetDto>.Success(ToDto(existing));
        }

        ChannelAsset asset = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = broadcasterId,
            Name = request.Name,
            DisplayName = request.DisplayName,
            Kind = MediaSniffer.KindOf(sniffedMime),
            MimeType = sniffedMime,
            StorageKey = storeResult.Value,
            SizeBytes = ms.Length,
            CreatedByUserId = actorUserId,
        };

        _db.ChannelAssets.Add(asset);
        await _db.SaveChangesAsync(ct);

        return Result<ChannelAssetDto>.Success(ToDto(asset));
    }

    public async Task<Result> DeleteAsync(
        Guid broadcasterId,
        Guid id,
        Guid actorUserId,
        CancellationToken ct = default
    )
    {
        ChannelAsset? asset = await _db.ChannelAssets.FirstOrDefaultAsync(
            a => a.BroadcasterId == broadcasterId && a.Id == id,
            ct
        );

        if (asset is null)
            return Result.Failure("Asset not found.", "NOT_FOUND");

        string storageKey = asset.StorageKey;

        // Soft-delete the row first; then remove the blob.
        asset.DeletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _store.DeleteAsync(storageKey, ct);
        return Result.Success();
    }

    public async Task<Result<ChannelAssetContent>> OpenForServingAsync(
        Guid broadcasterId,
        string name,
        CancellationToken ct = default
    )
    {
        // Anonymous route — no ambient tenant, so bypass the tenant query filter and re-apply
        // both the tenant predicate and the soft-delete predicate explicitly.
        ChannelAsset? asset = await _db
            .ChannelAssets.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                a => a.BroadcasterId == broadcasterId && a.Name == name && a.DeletedAt == null,
                ct
            );

        if (asset is null)
            return Result<ChannelAssetContent>.Failure("Asset not found.", "NOT_FOUND");

        Result<System.IO.Stream> open = await _store.OpenAsync(asset.StorageKey, ct);
        if (!open.IsSuccess)
            return Result<ChannelAssetContent>.Failure(open.ErrorMessage, open.ErrorCode);

        return Result<ChannelAssetContent>.Success(
            new(open.Value, asset.MimeType, asset.Kind, asset.SizeBytes)
        );
    }

    private static ChannelAssetDto ToDto(ChannelAsset a) =>
        new(
            a.Id,
            a.Name,
            a.DisplayName,
            a.Kind,
            a.MimeType,
            a.SizeBytes,
            a.CreatedAt,
            // Stable public serving URL (anonymous, immutable-cached); `v` busts caches on replace.
            $"/api/v1/assets/file/{a.BroadcasterId}/{a.Name}?v={a.UpdatedAt.Ticks}"
        );

    /// <summary>
    /// Counts what stops rendering if this asset goes. The reference is the asset's stable serving path
    /// (<c>assets/file/{channel}/{name}</c>), which is pasted into widget source code and into pipeline step
    /// config; matching on that path rather than on the bare name is what keeps a short name like "logo" from
    /// producing invented hits. The total is a floor, never a completeness claim.
    /// </summary>
    public async Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        Guid broadcasterId,
        Guid id,
        CancellationToken ct = default
    )
    {
        ChannelAsset? asset = await _db.ChannelAssets.FirstOrDefaultAsync(
            row => row.BroadcasterId == broadcasterId && row.Id == id,
            ct
        );
        if (asset is null)
            return Result<BlastRadiusDto>.Failure($"Asset '{id}' was not found.", "NOT_FOUND");

        string servingPath = $"assets/file/{broadcasterId}/{asset.Name}";

        Result<PipelineStepReferenceScan> scan = await _stepReferences.ScanAsync(
            broadcasterId,
            [],
            [servingPath],
            ReferenceMatchMode.ContainsAnyField,
            ct
        );
        if (scan.IsFailure)
            return Result<BlastRadiusDto>.Failure(
                scan.ErrorMessage ?? "The reference scan failed.",
                scan.ErrorCode ?? "SCAN_FAILED"
            );

        List<string> widgetNames = await _db
            .WidgetVersions.Where(version =>
                version.BroadcasterId == broadcasterId
                && (
                    (version.SourceCode != null && version.SourceCode.Contains(servingPath))
                    || (version.FilesJson != null && version.FilesJson.Contains(servingPath))
                )
            )
            .Join(
                _db.Widgets.Where(widget => widget.BroadcasterId == broadcasterId),
                version => version.WidgetId,
                widget => widget.Id,
                (version, widget) => widget.Name
            )
            .Distinct()
            .OrderBy(name => name)
            .ToListAsync(ct);

        List<BlastRadiusCategoryDto> categories = [];
        if (scan.Value.MatchCount > 0)
            categories.Add(
                new BlastRadiusCategoryDto(
                    BlastRadiusCategoryKeys.PipelineSteps,
                    scan.Value.MatchCount,
                    scan.Value.PipelineNames
                )
            );
        if (widgetNames.Count > 0)
            categories.Add(
                new BlastRadiusCategoryDto(
                    BlastRadiusCategoryKeys.Widgets,
                    widgetNames.Count,
                    [.. widgetNames.Take(5)]
                )
            );

        // A URL can also be assembled at run time (a template, a code script), so this is always a FLOOR.
        return Result<BlastRadiusDto>.Success(new BlastRadiusDto(categories, IsMinimum: true));
    }
}
