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
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Domain.Trust.Entities;
using NomNomzBot.Infrastructure.Tests.Economy;

namespace NomNomzBot.Infrastructure.Tests.Persistence;

/// <summary>A zero that a person chose is stored as zero, also when the column has another default.</summary>
public sealed class ChosenZeroTests : IDisposable
{
    private readonly MoneyHistoryFixture _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task A_first_save_with_a_zero_keeps_the_zero()
    {
        _data.Db.MediaShareConfigs.Add(
            new() { BroadcasterId = MoneyHistoryFixture.Channel, PerUserCooldownSeconds = 0 }
        );
        _data.Db.TrustPolicies.Add(
            new() { BroadcasterId = MoneyHistoryFixture.Channel, PartnerBoost = 0 }
        );
        await _data.Db.SaveChangesAsync();

        MediaShareConfig media = await _data.Db.MediaShareConfigs.AsNoTracking().SingleAsync();
        TrustPolicy trust = await _data.Db.TrustPolicies.AsNoTracking().SingleAsync();

        media.PerUserCooldownSeconds.Should().Be(0);
        trust.PartnerBoost.Should().Be(0);
    }

    [Fact]
    public async Task A_first_save_that_names_no_value_gets_the_default()
    {
        _data.Db.MediaShareConfigs.Add(new() { BroadcasterId = MoneyHistoryFixture.Channel });
        await _data.Db.SaveChangesAsync();

        MediaShareConfig media = await _data.Db.MediaShareConfigs.AsNoTracking().SingleAsync();

        media.PerUserCooldownSeconds.Should().Be(new MediaShareConfig().PerUserCooldownSeconds);
        media.MaxQueueLength.Should().Be(new MediaShareConfig().MaxQueueLength);
    }
}
