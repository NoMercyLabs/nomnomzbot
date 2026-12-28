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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Economy.Events;
using NomNomzBot.Infrastructure.Economy;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// A move between a wallet and a jar changes the points, the jar and the history together or not at all.
/// </summary>
public sealed class JarMovesInOneStepTests : IDisposable
{
    private readonly MoneyHistoryFixture _money;
    private readonly Guid _viewer;

    public JarMovesInOneStepTests()
    {
        _money = new(services => services.AddScoped<ISavingsJarService, SavingsJarService>());
        _money.EnableCurrency(startingBalance: 100);
        _viewer = _money.AddViewer("9001");
    }

    public void Dispose() => _money.Dispose();

    [Fact]
    public async Task A_contribution_that_cannot_be_written_leaves_the_points_and_the_jar()
    {
        Guid jar = await AddJarAsync(balance: 50);
        await OpenWalletAsync();
        await RefuseMovementsAsync();
        _money.Bus.Published.Clear();

        Func<Task> put = () => PutAsync(jar, 30);
        await put.Should().ThrowAsync<DbUpdateException>();

        await ShouldHaveMovedNothingAsync();
    }

    [Fact]
    public async Task A_contribution_the_viewer_cannot_pay_leaves_the_jar()
    {
        Guid jar = await AddJarAsync(balance: 50);
        await OpenWalletAsync();
        _money.Bus.Published.Clear();

        Result<JarMovementDto> refused = await PutAsync(jar, 500);

        refused.ErrorCode.Should().Be("INSUFFICIENT_FUNDS");
        await ShouldHaveMovedNothingAsync();
    }

    [Fact]
    public async Task A_contribution_moves_the_points_into_the_jar_once()
    {
        Guid jar = await AddJarAsync(balance: 50);
        await OpenWalletAsync();
        _money.Bus.Published.Clear();

        Result<JarMovementDto> put = await PutAsync(jar, 30);

        put.Value.JarBalanceAfter.Should().Be(80);
        _money.WalletOf(_viewer)!.Balance.Should().Be(70);
        (await JarBalanceAsync()).Should().Be(80);
        JarContribution movement = await _money.Db.JarContributions.AsNoTracking().SingleAsync();
        movement.MovementType.Should().Be(JarMovementType.Contribute);
        movement.Amount.Should().Be(30);
        movement.JarBalanceAfter.Should().Be(80);
        _money.Bus.Published.OfType<CurrencyDebitedEvent>().Should().ContainSingle();
        _money.Bus.Published.OfType<JarContributedEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task A_withdrawal_that_cannot_be_written_leaves_the_points_and_the_jar()
    {
        Guid jar = await AddJarAsync(balance: 50);
        await OpenWalletAsync();
        await RefuseMovementsAsync();
        _money.Bus.Published.Clear();

        Func<Task> take = () => TakeOnceAsync(jar, 20, Guid.CreateVersion7());
        await take.Should().ThrowAsync<DbUpdateException>();

        await ShouldHaveMovedNothingAsync();
    }

    [Fact]
    public async Task A_withdrawal_the_jar_cannot_cover_leaves_the_points_and_can_be_paid_later()
    {
        Guid jar = await AddJarAsync(balance: 50);
        await OpenWalletAsync();
        _money.Bus.Published.Clear();
        Guid eventId = Guid.CreateVersion7();

        Result<JarMovementDto> refused = await TakeOnceAsync(jar, 60, eventId);

        refused.ErrorCode.Should().Be("VALIDATION_FAILED");
        await ShouldHaveMovedNothingAsync();

        await PutAsync(jar, 10);
        Result<JarMovementDto> paid = await TakeOnceAsync(jar, 60, eventId);

        paid.IsSuccess.Should().BeTrue(paid.ErrorMessage);
        _money.WalletOf(_viewer)!.Balance.Should().Be(150, "100 - 10 + 60");
        (await JarBalanceAsync()).Should().Be(0);
    }

    [Fact]
    public async Task The_same_withdrawal_sent_twice_is_paid_once()
    {
        Guid jar = await AddJarAsync(balance: 50);
        await OpenWalletAsync();
        _money.Bus.Published.Clear();
        Guid eventId = Guid.CreateVersion7();

        Result<JarMovementDto> first = await TakeOnceAsync(jar, 20, eventId);
        Result<JarMovementDto> again = await TakeOnceAsync(jar, 20, eventId);

        first.Value.JarBalanceAfter.Should().Be(30);
        again.ErrorCode.Should().Be("ALREADY_RECORDED");
        _money.WalletOf(_viewer)!.Balance.Should().Be(120);
        (await JarBalanceAsync()).Should().Be(30);
        JarContribution movement = await _money.Db.JarContributions.AsNoTracking().SingleAsync();
        movement.MovementType.Should().Be(JarMovementType.Withdraw);
        movement.Amount.Should().Be(20);
        _money.Bus.Published.OfType<CurrencyCreditedEvent>().Should().ContainSingle();
        _money.Bus.Published.OfType<JarWithdrawnEvent>().Should().ContainSingle();
    }

    private async Task<Result<JarMovementDto>> TakeOnceAsync(Guid jar, long amount, Guid eventId)
    {
        using IServiceScope scope = _money.Services.CreateScope();
        return await scope
            .ServiceProvider.GetRequiredService<ISavingsJarService>()
            .WithdrawOnceAsync(
                MoneyHistoryFixture.Channel,
                new(jar, _viewer, amount, _viewer),
                eventId
            );
    }

    private async Task ShouldHaveMovedNothingAsync()
    {
        _money.WalletOf(_viewer)!.Balance.Should().Be(100);
        (await JarBalanceAsync()).Should().Be(50);
        (
            await _money.Db.CurrencyLedgerEntries.CountAsync(entry =>
                entry.SourceType == CurrencyLedgerSourceType.SavingsJar
            )
        )
            .Should()
            .Be(0);
        (await _money.Db.JarContributions.CountAsync()).Should().Be(0);
        _money.Bus.Published.Should().BeEmpty();
    }

    private Task<long> JarBalanceAsync() =>
        _money.Db.SavingsJars.AsNoTracking().Select(jar => jar.Balance).SingleAsync();

    private Task RefuseMovementsAsync() =>
        _money.Db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER refuse BEFORE INSERT ON JarContributions BEGIN SELECT RAISE(ABORT, 'stopped'); END;"
        );

    private async Task<Result<JarMovementDto>> PutAsync(Guid jar, long amount)
    {
        using IServiceScope scope = _money.Services.CreateScope();
        return await scope
            .ServiceProvider.GetRequiredService<ISavingsJarService>()
            .ContributeAsync(MoneyHistoryFixture.Channel, new(jar, _viewer, amount));
    }

    private async Task OpenWalletAsync()
    {
        using IServiceScope scope = _money.Services.CreateScope();
        await scope
            .ServiceProvider.GetRequiredService<ICurrencyAccountService>()
            .GetOrCreateAccountAsync(MoneyHistoryFixture.Channel, _viewer);
    }

    private async Task<Guid> AddJarAsync(long balance)
    {
        SavingsJar jar = new()
        {
            OwnerBroadcasterId = MoneyHistoryFixture.Channel,
            Name = "Charity pot",
            Balance = balance,
            IsOpen = true,
        };
        _money.Db.SavingsJars.Add(jar);
        _money.Db.SavingsJarMemberships.Add(
            new()
            {
                JarId = jar.Id,
                MemberBroadcasterId = MoneyHistoryFixture.Channel,
                Role = JarRole.Owner,
                Status = JarMembershipStatus.Accepted,
            }
        );
        await _money.Db.SaveChangesAsync();
        return jar.Id;
    }
}
