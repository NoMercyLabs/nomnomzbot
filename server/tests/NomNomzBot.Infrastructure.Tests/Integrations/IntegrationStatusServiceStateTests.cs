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
using Microsoft.Extensions.Configuration;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Integrations;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Integrations;

/// <summary>A streamer reads the true state of every service in the integrations list.</summary>
public sealed class IntegrationStatusServiceStateTests
{
    private static readonly Guid Channel = Guid.Parse("0199f000-0000-7000-8000-0000000000d1");

    [Theory]
    [InlineData("twitch", AuthEnums.IntegrationStatus.NeedsReauth, false, true)]
    [InlineData("twitch", AuthEnums.IntegrationStatus.Expired, false, true)]
    [InlineData("twitch", AuthEnums.IntegrationStatus.Revoked, false, false)]
    [InlineData("twitch", AuthEnums.IntegrationStatus.Connected, true, false)]
    [InlineData("youtube", AuthEnums.IntegrationStatus.NeedsReauth, false, true)]
    [InlineData("patreon", AuthEnums.IntegrationStatus.Connected, true, false)]
    [InlineData("shopify", AuthEnums.IntegrationStatus.Connected, true, false)]
    [InlineData("treatstream", AuthEnums.IntegrationStatus.DecryptFailed, false, true)]
    public async Task List_TellsAWorkingSignInFromADeadOne(
        string provider,
        string storedStatus,
        bool connected,
        bool needsReauth
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.IntegrationConnections.Add(
            new()
            {
                BroadcasterId = Channel,
                Provider = provider,
                ProviderAccountId = "account-1",
                Status = storedStatus,
            }
        );
        await db.SaveChangesAsync();

        ChannelIntegrationDto row = await RowAsync(db, provider);

        row.Connected.Should().Be(connected);
        row.NeedsReauth.Should().Be(needsReauth);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task List_ReadsObsConnected_OnlyWhileTheLinkIsSwitchedOn(bool enabled)
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.ObsConnections.Add(new() { BroadcasterId = Channel, IsEnabled = enabled });
        await db.SaveChangesAsync();

        ChannelIntegrationDto row = await RowAsync(db, "obs");

        row.Connected.Should().Be(enabled);
    }

    private static async Task<ChannelIntegrationDto> RowAsync(AuthDbContext db, string id)
    {
        IntegrationStatusService sut = new(
            db,
            Substitute.For<IMusicService>(),
            new ConnectionStateService(
                db,
                new OAuthProviderRegistry(new ConfigurationBuilder().Build())
            )
        );
        Result<List<ChannelIntegrationDto>> result = await sut.GetStatusesAsync(Channel);
        return result.Value.Single(row => row.Id == id);
    }
}
