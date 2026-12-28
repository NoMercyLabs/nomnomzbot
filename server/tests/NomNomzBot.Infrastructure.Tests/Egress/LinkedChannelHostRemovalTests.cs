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

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Infrastructure.Egress;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform;

namespace NomNomzBot.Infrastructure.Tests.Egress;

/// <summary>
/// The list of approved hosts belongs to the main channel. Removing a host there also counts and switches off the
/// webhooks of a linked channel, and leaves those of another streamer alone.
/// </summary>
public sealed class LinkedChannelHostRemovalTests : IDisposable
{
    private const string Host = "hooks.example.com";

    private readonly LinkedChannelsDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Removing_a_host_names_and_switches_off_the_webhook_of_a_linked_channel()
    {
        HttpEgressAllowlist approved = ApprovedHosts.Row(LinkedChannelsDatabase.Twitch, Host);
        await using (AppDbContext seed = _database.NewContext())
        {
            seed.HttpEgressAllowlists.Add(approved);
            seed.OutboundWebhookEndpoints.AddRange(
                Webhook(LinkedChannelsDatabase.YouTube, "on youtube"),
                Webhook(LinkedChannelsDatabase.UnlinkedYouTube, "of a stranger")
            );
            await seed.SaveChangesAsync();
        }
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.Twitch);
        HttpEgressAllowlistService hosts = new(db, TimeProvider.System);

        Result<BlastRadiusDto> preview = await hosts.GetDeleteBlastRadiusAsync(
            LinkedChannelsDatabase.Twitch,
            approved.Id
        );
        Result removed = await hosts.DeleteAsync(LinkedChannelsDatabase.Twitch, approved.Id);

        preview.Value.Categories.Single().Sample.Should().Equal("on youtube");
        removed.IsSuccess.Should().BeTrue(removed.ErrorMessage);
        await using AppDbContext read = _database.NewContext();
        List<OutboundWebhookEndpoint> saved = await read
            .OutboundWebhookEndpoints.OrderBy(endpoint => endpoint.Name)
            .ToListAsync();
        saved.Select(endpoint => endpoint.IsEnabled).Should().Equal(true, false);
        saved[0].DisabledReason.Should().BeNull();
        saved[1]
            .DisabledReason.Should()
            .Be("The host hooks.example.com was removed from the approved hosts.");
    }

    private static OutboundWebhookEndpoint Webhook(Guid channel, string name) =>
        new()
        {
            BroadcasterId = channel,
            Name = name,
            Fqdn = Host,
            SigningSecretEnvelope = "sealed",
            IsEnabled = true,
        };
}
