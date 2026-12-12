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
using NomNomzBot.Application.Abstractions.Content;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.PlatformContent.Entities;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Content.PlatformContent;
using NomNomzBot.Infrastructure.Content.PlatformContent.Templates;

namespace NomNomzBot.Infrastructure.Content.Widgets;

/// <summary>
/// Seeds the first-party overlay widgets into the GLOBAL gallery catalogue (schema §P.8, Order 10 — global
/// reference data, no FK dependencies). Each is a <c>vue</c> SFC that ships in-repo (its source embedded as
/// <c>Content/Widgets/Assets/{key}.vue</c>) and is copied verbatim into
/// <see cref="WidgetGalleryItem.SourceCode"/> so a channel can install or clone-to-edit it. The per-widget
/// metadata + default settings come from the shared <see cref="FirstPartyWidgetCatalogue"/> (also read by the
/// settings-schema provider, so a key can never drift between the two). Idempotent: upserts by
/// <see cref="WidgetGalleryItem.NaturalKey"/> (the widget key), so a re-run refreshes each item's source + metadata
/// while preserving its <see cref="WidgetGalleryItem.Id"/> and <see cref="WidgetGalleryItem.InstallCount"/> — never
/// a duplicate, never an error. An admin-owned row (a platform admin published it) is never overwritten: the
/// shipped file is offered as a draft version on the admin's definition instead. Does not call <c>SaveChanges</c> (the seed runner owns the single transaction).
/// </summary>
public sealed class FirstPartyWidgetCatalogueSeeder : ISeeder
{
    private readonly IApplicationDbContext _db;

    public FirstPartyWidgetCatalogueSeeder(IApplicationDbContext db) => _db = db;

    public int Order => 10;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        // Ignore the soft-delete filter so a previously-deleted first-party row is refreshed + resurrected rather
        // than colliding with the unique NaturalKey index on a fresh insert.
        List<WidgetGalleryItem> existing = await _db
            .WidgetGalleryItems.IgnoreQueryFilters()
            .Where(item => item.NaturalKey != null)
            .ToListAsync(ct);

        Dictionary<string, WidgetGalleryItem> byKey = existing
            .Where(item => item.NaturalKey is not null)
            .GroupBy(item => item.NaturalKey!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        // A renamed widget keeps its gallery row: the old-key row becomes the canonical-key row in place (same
        // Id, same InstallCount, installed widgets stay linked) instead of being retired next to a fresh copy.
        foreach (KeyValuePair<string, string> alias in WidgetKeyAliases.RetiredToCanonical)
        {
            if (
                byKey.TryGetValue(alias.Key, out WidgetGalleryItem? legacy)
                && !byKey.ContainsKey(alias.Value)
            )
            {
                legacy.NaturalKey = alias.Value;
                byKey.Remove(alias.Key);
                byKey[alias.Value] = legacy;
            }
        }

        HashSet<string> currentKeys = FirstPartyWidgetCatalogue
            .All.Select(widget => widget.Key)
            .ToHashSet(StringComparer.Ordinal);

        foreach (FirstPartyWidgetDefinition widget in FirstPartyWidgetCatalogue.All)
        {
            string source = FirstPartyWidgetSettings.SourceOf(widget.Key);

            if (byKey.TryGetValue(widget.Key, out WidgetGalleryItem? row) && row.AdminOwned)
            {
                await OfferShippedSourceAsDraftAsync(widget, source, row, ct);
            }
            else if (row is not null)
            {
                // Re-seed: refresh source + metadata in place, preserving Id and InstallCount.
                string? oldDescription = row.Description;
                Apply(row, widget, source);
                await RefreshInstalledDescriptionsAsync(row, oldDescription, ct);
            }
            else
            {
                WidgetGalleryItem created = new() { NaturalKey = widget.Key };
                Apply(created, widget, source);
                _db.WidgetGalleryItems.Add(created);
            }
        }

        // Hard cut: a first-party row whose key was retired from the catalogue (e.g. merged into another
        // widget) is soft-deleted so it no longer appears in the gallery — no deprecated rows linger as a
        // pickable item. Never touches community-submitted items (trust_tier != first_party).
        foreach (
            WidgetGalleryItem row in existing.Where(item =>
                item is { TrustTier: "first_party", DeletedAt: null }
            )
        )
        {
            if (!currentKeys.Contains(row.NaturalKey!))
                row.DeletedAt = DateTime.UtcNow;
        }
    }

    // An admin-owned row keeps the admin's published source. A shipped file that differs from it waits as a
    // draft version on the admin's widget definition, once per distinct file, for the admin to publish or ignore.
    private async Task OfferShippedSourceAsDraftAsync(
        FirstPartyWidgetDefinition widget,
        string source,
        WidgetGalleryItem row,
        CancellationToken ct
    )
    {
        if (string.Equals(row.SourceCode, source, StringComparison.Ordinal))
            return;

        PlatformContentDefinition? definition =
            await _db.PlatformContentDefinitions.FirstOrDefaultAsync(
                d =>
                    d.Kind == PlatformContentKinds.Widget
                    && d.Key == widget.Key
                    && d.RetiredAt == null,
                ct
            );
        if (definition is null)
            return;

        string payloadJson = PlatformTemplateJson.Serialize(
            new WidgetContentPayload(
                source,
                new(widget.DefaultSettings),
                [.. widget.DefaultEventSubscriptions]
            )
        );
        string contentHash = PlatformContentHash.ComputeHash(payloadJson);
        List<PlatformContentVersion> versions = await _db
            .PlatformContentVersions.Where(v => v.DefinitionId == definition.Id)
            .ToListAsync(ct);
        if (versions.Any(v => v.ContentHash == contentHash))
            return;

        PlatformContentVersion draft = new()
        {
            DefinitionId = definition.Id,
            Version = versions.Max(v => v.Version) + 1,
            ContentHash = contentHash,
            PayloadJson = payloadJson,
            DraftedAt = DateTime.UtcNow,
            DraftedByPrincipalId = Guid.Empty,
        };
        _db.PlatformContentVersions.Add(draft);
        definition.LatestDraftVersionId = draft.Id;
    }

    // An installed copy still showing the old catalogue text gets the new text. A copy the streamer
    // wrote themselves differs from the old text and stays as it is.
    private async Task RefreshInstalledDescriptionsAsync(
        WidgetGalleryItem row,
        string? oldDescription,
        CancellationToken ct
    )
    {
        if (
            oldDescription is null
            || string.Equals(oldDescription, row.Description, StringComparison.Ordinal)
        )
            return;

        List<Widget> stale = await _db
            .Widgets.IgnoreQueryFilters()
            .Where(widget => widget.GalleryItemId == row.Id && widget.Description == oldDescription)
            .ToListAsync(ct);

        foreach (Widget widget in stale)
            widget.Description = row.Description;
    }

    // Copies the first-party metadata + source onto the row. Never touches Id or InstallCount; clears any prior
    // soft-delete so a resurrected first-party item is live again. The default settings + subscriptions are copied
    // (a fresh dictionary/list per row) so the shared static catalogue is never captured by an EF-tracked entity.
    // SourceRevision bumps only when the source itself actually changed — a reseed that touches metadata alone
    // (name, description) never falsely tells an already-installed widget it has fallen behind.
    private static void Apply(
        WidgetGalleryItem row,
        FirstPartyWidgetDefinition widget,
        string source
    )
    {
        if (
            row.SourceCode is not null
            && !string.Equals(row.SourceCode, source, StringComparison.Ordinal)
        )
            row.SourceRevision++;

        row.Name = widget.Name;
        row.Description = widget.Description;
        row.Framework = "vue";
        row.SourceKind = "in_repo";
        row.TrustTier = "first_party";
        row.ReviewStatus = "verified";
        row.AvailableInSaaS = true;
        row.SubmitterUserId = null;
        row.SourceCode = source;
        row.DefaultSettings = new(widget.DefaultSettings);
        row.DefaultEventSubscriptions = [.. widget.DefaultEventSubscriptions];
        row.DeletedAt = null;
    }
}
