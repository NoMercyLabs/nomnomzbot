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
using NomNomzBot.Application.Abstractions.Platform;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Platform.Dtos;
using NomNomzBot.Application.Platform.Services;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Platform;

public class FeatureService : IFeatureService
{
    private readonly IApplicationDbContext _db;
    private readonly TimeProvider _timeProvider;
    private readonly IEventBus _eventBus;
    private readonly IFeatureFlagService _featureFlags;

    public FeatureService(
        IApplicationDbContext db,
        TimeProvider timeProvider,
        IEventBus eventBus,
        IFeatureFlagService featureFlags
    )
    {
        _db = db;
        _timeProvider = timeProvider;
        _eventBus = eventBus;
        _featureFlags = featureFlags;
    }

    // The static catalogue of all opt-in channel features.
    // key → (label, description, required Twitch scopes, default state when no ChannelFeature row exists yet)
    private static readonly IReadOnlyDictionary<
        string,
        (string Label, string Description, string[] Scopes, bool DefaultOn)
    > Catalogue = new Dictionary<string, (string, string, string[], bool)>(StringComparer.Ordinal)
    {
        ["custom_code"] = (
            "Custom Code",
            "Author JavaScript scripts to use as pipeline actions for advanced automation.",
            [],
            false
        ),
        // The four chat-decoration toggles (chat-decoration spec §5/§9·9). Third-party emote rendering is ON by
        // default — the near-universal want, matching every emote extension — and a channel opts OUT with an
        // explicit toggle. Link preview makes an outbound fetch per shared link, so it is opt-in (off by default).
        ["use_7tv"] = (
            "7TV Emotes",
            "Render 7TV third-party emotes — including animated and zero-width overlay emotes — in chat.",
            [],
            true
        ),
        ["use_bttv"] = (
            "BetterTTV Emotes",
            "Render BetterTTV (BTTV) third-party emotes in chat.",
            [],
            true
        ),
        ["use_ffz"] = (
            "FrankerFaceZ Emotes",
            "Render FrankerFaceZ (FFZ) third-party emotes in chat.",
            [],
            true
        ),
        ["use_link_preview"] = (
            "Link Previews",
            "Show an OpenGraph preview (title, description, image) for links shared by subscribers and above. "
                + "Off by default because it makes an outbound fetch for every shared link.",
            [],
            false
        ),
        ["use_chat_html"] = (
            "Chat HTML Fragments",
            "Allow subscribers and above to post sanitized HTML fragments in chat, rendered in the overlay. "
                + "Off by default.",
            [],
            false
        ),
        ["use_viewer_templates"] = (
            "Viewer Templates",
            "Let viewers who hold the template permission use text and info helpers such as {text.repeat:3|ha} "
                + "or {stream.game} in the text they type after a command or in a reward input, spoken by text to "
                + "speech or passed on to the command or the reward. Subscribers and above hold it by default. "
                + "On by default; turn it off here, or change who holds the permission.",
            [],
            true
        ),
    };

    /// <summary>The key's resting state when no <see cref="ChannelFeature"/> row exists yet — false for an unrecognized key.</summary>
    private static bool DefaultOnFor(string featureKey) =>
        Catalogue.TryGetValue(
            featureKey,
            out (string Label, string Description, string[] Scopes, bool DefaultOn) meta
        ) && meta.DefaultOn;

    /// <summary>
    /// Maps a flag evaluation to the feature's entitlement axis. An ungated key (no <c>FeatureFlag</c> defined) is
    /// always entitled — the catalogue's default is "allowed unless a platform flag restricts it", the opposite of
    /// the flag system's fail-closed default for an unknown rollout key.
    /// </summary>
    private static (bool Entitled, string? Reason, string? RequiredTier) ToEntitlement(
        FeatureFlagEvaluation eval
    ) =>
        !eval.Exists || eval.Enabled ? (true, null, null) : (false, eval.Reason, eval.RequiredTier);

    public async Task<Result<List<FeatureStatusDto>>> GetFeaturesAsync(
        string channelId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return Result.Success(new List<FeatureStatusDto>());

        // Index existing opt-in rows so we can left-join the catalogue.
        Guid mainId = await ConfigOwner.ResolveAsync(_db, broadcasterId, cancellationToken);
        Dictionary<string, ChannelFeature> existing = (
            await SwitchesOf(mainId).ToListAsync(cancellationToken)
        ).ToDictionary(f => f.FeatureKey, StringComparer.Ordinal);

        // Compose the two axes for every catalogue entry: the streamer's opt-in state (the main channel's row, else
        // the key's own default) AND the platform entitlement gate (tier / deployment / staged-rollout flag). "Visible" is
        // never "entitled" — a not-entitled key still reports its opt-in state so the client can show "Upgrade to
        // unlock" instead of a live toggle. Evaluated sequentially: the shared DbContext forbids concurrent EF
        // queries, and the catalogue is tiny.
        List<FeatureStatusDto> features = new(Catalogue.Count);
        foreach (
            KeyValuePair<
                string,
                (string Label, string Description, string[] Scopes, bool DefaultOn)
            > entry in Catalogue
        )
        {
            existing.TryGetValue(entry.Key, out ChannelFeature? row);
            (bool entitled, string? reason, string? requiredTier) = ToEntitlement(
                await _featureFlags.EvaluateAsync(entry.Key, broadcasterId, cancellationToken)
            );
            features.Add(
                new(
                    entry.Key,
                    entry.Value.Label,
                    entry.Value.Description,
                    row?.IsEnabled ?? entry.Value.DefaultOn,
                    row?.EnabledAt,
                    row?.RequiredScopes ?? entry.Value.Scopes,
                    entitled,
                    reason,
                    requiredTier
                )
            );
        }

        return Result.Success(features);
    }

    public async Task<bool> IsFeatureEnabledAsync(
        string channelId,
        string featureKey,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return false;

        Guid mainId = await ConfigOwner.ResolveAsync(_db, broadcasterId, cancellationToken);
        ChannelFeature? row = await SwitchesOf(mainId)
            .FirstOrDefaultAsync(f => f.FeatureKey == featureKey, cancellationToken);
        return row?.IsEnabled ?? DefaultOnFor(featureKey);
    }

    // A streamer has one set of switches (D1). Past the tenant filter: the request of a linked channel hides the
    // main channel's rows.
    private IQueryable<ChannelFeature> SwitchesOf(Guid mainId) =>
        _db.ChannelFeatures.IgnoreQueryFilters().Where(f => f.BroadcasterId == mainId);

    public async Task<Result<FeatureStatusDto>> ToggleFeatureAsync(
        string channelId,
        string featureKey,
        CancellationToken cancellationToken = default
    )
    {
        bool enabled = await IsFeatureEnabledAsync(channelId, featureKey, cancellationToken);
        return await SetFeatureAsync(channelId, featureKey, !enabled, cancellationToken);
    }

    public async Task<Result<FeatureStatusDto>> SetFeatureAsync(
        string channelId,
        string featureKey,
        bool enabled,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return Result.Failure<FeatureStatusDto>(
                $"Invalid channel id '{channelId}'.",
                "INVALID_CHANNEL_ID"
            );

        Guid mainId = await ConfigOwner.ResolveAsync(_db, broadcasterId, cancellationToken);
        ChannelFeature? feature = await SwitchesOf(mainId)
            .FirstOrDefaultAsync(f => f.FeatureKey == featureKey, cancellationToken);

        // The entitlement gate is authoritative over opt-in: you cannot turn ON a feature the channel's tier /
        // deployment / platform flag does not include. Turning OFF is always allowed (an over-privileged row can
        // always be revoked — e.g. after a downgrade).
        (bool entitled, string? reason, string? requiredTier) = ToEntitlement(
            await _featureFlags.EvaluateAsync(featureKey, broadcasterId, cancellationToken)
        );
        if (enabled && !entitled)
            return Result.Failure<FeatureStatusDto>(
                $"Feature '{featureKey}' is not available on the channel's current plan.",
                "NOT_ENTITLED"
            );

        if (feature is null)
        {
            feature = new() { BroadcasterId = mainId, FeatureKey = featureKey };
            _db.ChannelFeatures.Add(feature);
        }

        feature.IsEnabled = enabled;
        feature.EnabledAt = feature.IsEnabled ? _timeProvider.GetUtcNow().UtcDateTime : null;

        await _db.SaveChangesAsync(cancellationToken);
        await _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = mainId,
                Domain = "features",
                EntityId = feature.FeatureKey,
                Action = "toggled",
            },
            cancellationToken
        );
        await _eventBus.PublishAsync(
            new FeatureToggledEvent
            {
                BroadcasterId = mainId,
                FeatureKey = feature.FeatureKey,
                Enabled = feature.IsEnabled,
            },
            cancellationToken
        );

        Catalogue.TryGetValue(
            feature.FeatureKey,
            out (string Label, string Description, string[] Scopes, bool DefaultOn) meta
        );
        return Result.Success(
            new FeatureStatusDto(
                feature.FeatureKey,
                meta.Label ?? feature.FeatureKey,
                meta.Description ?? string.Empty,
                feature.IsEnabled,
                feature.EnabledAt,
                feature.RequiredScopes,
                entitled,
                reason,
                requiredTier
            )
        );
    }
}
