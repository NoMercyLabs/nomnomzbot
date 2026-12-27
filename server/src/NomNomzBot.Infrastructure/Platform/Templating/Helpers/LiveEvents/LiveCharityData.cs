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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.EventStore;

namespace NomNomzBot.Infrastructure.Platform.Templating.Helpers.LiveEvents;

/// <summary>The render's one charity campaign read and its one donations page; every <c>charity.*</c> token shares them.</summary>
internal sealed class LiveCharityData : ILiveEventData
{
    private const string ItemKey = "charity.data";

    private readonly IServiceScopeFactory _scopes;
    private readonly Guid _broadcasterId;
    private readonly Lazy<Task<TwitchCharityCampaign?>> _campaign;
    private readonly Lazy<Task<TwitchPage<TwitchCharityDonation>?>> _donations;
    private readonly Lazy<Task<CharityDonationEvent?>> _latest;

    private LiveCharityData(IServiceScopeFactory scopes, Guid broadcasterId)
    {
        _scopes = scopes;
        _broadcasterId = broadcasterId;
        _campaign = new Lazy<Task<TwitchCharityCampaign?>>(LoadCampaignAsync);
        _donations = new Lazy<Task<TwitchPage<TwitchCharityDonation>?>>(LoadDonationsAsync);
        _latest = new Lazy<Task<CharityDonationEvent?>>(LoadLatestDonationAsync);
    }

    /// <summary>The render's one data object; null when the render has no channel.</summary>
    public static LiveCharityData? For(TemplateRenderScope scope, IServiceScopeFactory scopes)
    {
        if (scope.MainBroadcasterId is not { } broadcasterId)
            return null;

        if (scope.Items.TryGetValue(ItemKey, out object? kept) && kept is LiveCharityData data)
            return data;

        LiveCharityData created = new(scopes, broadcasterId);
        scope.Items[ItemKey] = created;
        return created;
    }

    /// <summary>The active campaign; null when the channel runs none.</summary>
    public Task<TwitchCharityCampaign?> CampaignAsync() => _campaign.Value;

    /// <summary>Every donation to the campaign; null when there is no campaign.</summary>
    public Task<TwitchPage<TwitchCharityDonation>?> DonationsAsync() => _donations.Value;

    /// <summary>The newest donate event of the campaign; null when none was seen.</summary>
    public Task<CharityDonationEvent?> LatestDonationAsync() => _latest.Value;

    private async Task<TwitchCharityCampaign?> LoadCampaignAsync()
    {
        using IServiceScope scope = _scopes.CreateScope();
        ITwitchCharityApi api = scope.ServiceProvider.GetRequiredService<ITwitchCharityApi>();
        Result<TwitchCharityCampaign> campaign = await api.GetCharityCampaignAsync(_broadcasterId);
        return campaign.IsSuccess ? campaign.Value : null;
    }

    private async Task<TwitchPage<TwitchCharityDonation>?> LoadDonationsAsync()
    {
        if (await CampaignAsync() is null)
            return null;

        using IServiceScope scope = _scopes.CreateScope();
        ITwitchCharityApi api = scope.ServiceProvider.GetRequiredService<ITwitchCharityApi>();
        List<TwitchCharityDonation> all = [];
        string? cursor = null;
        int total = 0;
        do
        {
            Result<TwitchPage<TwitchCharityDonation>> page =
                await api.GetCharityCampaignDonationsAsync(
                    _broadcasterId,
                    new TwitchPageRequest(cursor)
                );
            // A failed later page gives no number at all, never a number that is too low.
            if (page.IsFailure)
                return null;

            all.AddRange(page.Value.Items);
            total = Math.Max(total, page.Value.Total);
            cursor = page.Value.NextCursor;
        } while (!string.IsNullOrEmpty(cursor));

        return new TwitchPage<TwitchCharityDonation>(all, null, total);
    }

    /// <summary>
    /// The newest donation this bot saw arrive for the campaign. Twitch documents no order for its donation
    /// list, so the journaled donate event is the only proof of which donation came last.
    /// </summary>
    private async Task<CharityDonationEvent?> LoadLatestDonationAsync()
    {
        if (await CampaignAsync() is not { } campaign)
            return null;

        using IServiceScope scope = _scopes.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        EventJournal? row = await db
            .EventJournals.AsNoTracking()
            .Where(e =>
                e.BroadcasterId == _broadcasterId && e.EventType == nameof(CharityDonationEvent)
            )
            .OrderByDescending(e => e.StreamPosition)
            .FirstOrDefaultAsync();
        if (row is null)
            return null;

        JournaledDomainEventReader reader =
            scope.ServiceProvider.GetRequiredService<JournaledDomainEventReader>();
        Result<IDomainEvent> read = await reader.ReadAsync(row, CancellationToken.None);
        if (read.IsFailure || read.Value is not CharityDonationEvent donation)
            return null;

        return donation.CampaignId == campaign.Id ? donation : null;
    }
}
