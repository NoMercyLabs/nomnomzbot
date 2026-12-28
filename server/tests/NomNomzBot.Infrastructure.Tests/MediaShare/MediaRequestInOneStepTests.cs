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
using NomNomzBot.Application.MediaShare.Dtos;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Domain.Economy.Events;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Infrastructure.MediaShare;
using NomNomzBot.Infrastructure.Tests.Economy;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.MediaShare;

/// <summary>A paid media request moves the points and saves the request together, also when it is paid back.</summary>
public sealed class MediaRequestInOneStepTests : IDisposable
{
    private readonly MoneyHistoryFixture _money;
    private readonly Guid _viewer;

    public MediaRequestInOneStepTests()
    {
        IMediaSourceResolver sources = Substitute.For<IMediaSourceResolver>();
        sources
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new ResolvedMedia(
                        MediaShareSourceType.TwitchClip,
                        "CleverClipSlug",
                        "A funny moment",
                        30,
                        ThumbnailUrl: null
                    )
                )
            );
        _money = new(services =>
        {
            services.AddSingleton(sources);
            services.AddScoped<MediaShareService>();
        });
        _money.EnableCurrency(startingBalance: 100);
        _viewer = _money.AddViewer("9001");
        _money.Db.MediaShareConfigs.Add(
            new()
            {
                BroadcasterId = MoneyHistoryFixture.Channel,
                IsEnabled = true,
                RequireApproval = false,
                MaxDurationSeconds = 180,
                EntryCost = 40,
                MaxQueueLength = 1,
                PerUserCooldownSeconds = 0,
            }
        );
        _money.Db.SaveChanges();
    }

    public void Dispose() => _money.Dispose();

    [Fact]
    public async Task A_request_that_cannot_be_written_leaves_the_points()
    {
        await RefuseAsync("INSERT");

        Func<Task> submit = SubmitAsync;
        await submit.Should().ThrowAsync<DbUpdateException>();

        (await _money.Db.CurrencyLedgerEntries.AsNoTracking().AnyAsync(entry => entry.Amount < 0))
            .Should()
            .BeFalse();
        _money.Bus.Published.OfType<CurrencyDebitedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task The_last_place_in_the_queue_is_paid_once()
    {
        Result<MediaShareRequestDto> queued = await SubmitAsync();
        Result<MediaShareRequestDto> refused = await SubmitAsync();

        queued.Value.QueuePosition.Should().Be(1);
        refused.ErrorCode.Should().Be("QUEUE_FULL");
        _money.WalletOf(_viewer)!.Balance.Should().Be(60);
        (await _money.Db.MediaShareRequests.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task A_skip_that_cannot_be_saved_pays_nothing_back_and_a_later_skip_does()
    {
        Guid request = (await SubmitAsync()).Value.Id;
        await RefuseAsync("UPDATE");

        Func<Task> skip = () => SkipAsync(request);
        await skip.Should().ThrowAsync<DbUpdateException>();

        _money.WalletOf(_viewer)!.Balance.Should().Be(60);
        (await StoredAsync()).Status.Should().Be(MediaShareStatus.Approved);

        await _money.Db.Database.ExecuteSqlRawAsync("DROP TRIGGER refuse;");
        (await SkipAsync(request)).IsSuccess.Should().BeTrue();

        _money.WalletOf(_viewer)!.Balance.Should().Be(100);
        MediaShareRequest skipped = await StoredAsync();
        skipped.Status.Should().Be(MediaShareStatus.Skipped);
        skipped.EntryCostLedgerEntryId.Should().BeNull();
    }

    private async Task<Result<MediaShareRequestDto>> SubmitAsync()
    {
        using IServiceScope scope = _money.Services.CreateScope();
        return await scope
            .ServiceProvider.GetRequiredService<MediaShareService>()
            .SubmitAsync(
                MoneyHistoryFixture.Channel,
                _viewer,
                new("https://clips.twitch.tv/CleverClipSlug")
            );
    }

    private async Task<Result<MediaShareRequestDto>> SkipAsync(Guid request)
    {
        using IServiceScope scope = _money.Services.CreateScope();
        return await scope
            .ServiceProvider.GetRequiredService<MediaShareService>()
            .SkipAsync(MoneyHistoryFixture.Channel, request);
    }

    private Task<MediaShareRequest> StoredAsync() =>
        _money.Db.MediaShareRequests.AsNoTracking().SingleAsync();

    private Task<int> RefuseAsync(string write) =>
        _money.Db.Database.ExecuteSqlRawAsync(
            write switch
            {
                "INSERT" =>
                    "CREATE TRIGGER refuse BEFORE INSERT ON MediaShareRequests BEGIN SELECT RAISE(ABORT, 'stopped'); END;",
                _ =>
                    "CREATE TRIGGER refuse BEFORE UPDATE ON MediaShareRequests BEGIN SELECT RAISE(ABORT, 'stopped'); END;",
            }
        );
}
