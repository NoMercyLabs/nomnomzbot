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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;
using Record = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// The export of a person who has one channel selected, run against the real model and its channel filter.
/// It holds their messages and records of every channel, the same ones the erasure preview counts.
/// </summary>
public sealed class ErasureExportEveryChannelTests : IDisposable
{
    private const string SubjectTwitchId = "tw-subject";
    private const string OtherTwitchId = "tw-other";
    private const string OtherText = "text of another person";
    private const int MessageLimit = 10_000;

    private static readonly Guid SubjectUser = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid SelectedChannel = Guid.Parse(
        "00000000-0000-0000-0000-0000000000c1"
    );
    private static readonly Guid OtherChannel = Guid.Parse("00000000-0000-0000-0000-0000000000c2");
    private static readonly DateTime Start = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly ErasureService _sut;

    public ErasureExportEveryChannelTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        ICurrentTenantService tenant = Substitute.For<ICurrentTenantService>();
        tenant.BroadcasterId.Returns(SelectedChannel);
        _db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options,
            tenant
        );
        _db.Database.EnsureCreated();
        _db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
        _db.Users.Add(
            new User
            {
                Id = SubjectUser,
                TwitchUserId = SubjectTwitchId,
                Username = "subject",
                UsernameNormalized = "subject",
                DisplayName = "subject",
            }
        );

        ISubjectKeyService subjectKeys = Substitute.For<ISubjectKeyService>();
        subjectKeys
            .ResolveSubjectKeysAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success<IReadOnlyList<Guid>>([]));
        _sut = new ErasureService(
            _db,
            Substitute.For<IUnitOfWork>(),
            Substitute.For<IIntegrationTokenVault>(),
            subjectKeys,
            Substitute.For<IConsentService>(),
            Substitute.For<ISessionRevocationService>(),
            new RecordingEventBus(),
            [],
            TimeProvider.System,
            NullLogger<ErasureService>.Instance
        );
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task Export_holds_the_persons_messages_and_records_of_every_channel_and_nobody_elses()
    {
        await SeedBothChannelsAsync();

        JObject document = await ExportAsync();

        TextsOf(document, "ChatMessages", "Message")
            .Should()
            .BeEquivalentTo("message in selected", "message in other");
        TextsOf(document, "Records", "Data")
            .Should()
            .BeEquivalentTo("record in selected", "record in other");
        document.ToString().Should().NotContain(OtherText);
    }

    [Fact]
    public async Task Export_and_preview_count_the_same_messages_and_records()
    {
        await SeedBothChannelsAsync();
        ChatMessage deletedMessage = Message(OtherChannel, SubjectTwitchId, "deleted message");
        deletedMessage.DeletedAt = Start;
        Record deletedRecord = RecordOf(OtherChannel, SubjectTwitchId, "deleted record");
        deletedRecord.DeletedAt = Start;
        _db.AddRange(deletedMessage, deletedRecord);
        await _db.SaveChangesAsync();

        Result<ErasurePreviewDto> preview = await _sut.PreviewErasureAsync(
            new(SubjectUser, BroadcasterId: null)
        );
        JObject document = await ExportAsync();

        preview.IsSuccess.Should().BeTrue(preview.ErrorMessage);
        Dictionary<string, int> counted = preview.Value.Categories.ToDictionary(
            category => category.CategoryKey,
            category => category.RowCount
        );
        counted["gdpr_erasure_category_chat_messages"].Should().Be(3);
        counted["gdpr_erasure_category_records"].Should().Be(3);
        TextsOf(document, "ChatMessages", "Message").Should().HaveCount(3);
        TextsOf(document, "Records", "Data").Should().HaveCount(3);
    }

    [Fact]
    public async Task Export_that_leaves_messages_out_says_how_many_there_are()
    {
        _db.ChatMessages.AddRange(
            Enumerable
                .Range(0, MessageLimit + 2)
                .Select(index =>
                    Message(
                        SelectedChannel,
                        SubjectTwitchId,
                        $"message {index}",
                        Start.AddSeconds(index)
                    )
                )
        );
        await _db.SaveChangesAsync();

        JObject document = await ExportAsync();

        List<string> texts = TextsOf(document, "ChatMessages", "Message");
        texts.Should().HaveCount(MessageLimit).And.NotContain(["message 0", "message 1"]);
        document
            .Value<string>("ChatMessagesNote")
            .Should()
            .Be("This file holds the newest 10000 of your 10002 chat messages.");
    }

    [Fact]
    public async Task Export_that_holds_every_message_carries_no_note()
    {
        await SeedBothChannelsAsync();

        JObject document = await ExportAsync();

        document.ContainsKey("ChatMessagesNote").Should().BeFalse();
    }

    private async Task SeedBothChannelsAsync()
    {
        _db.AddRange(
            Message(SelectedChannel, SubjectTwitchId, "message in selected"),
            Message(OtherChannel, SubjectTwitchId, "message in other"),
            Message(SelectedChannel, OtherTwitchId, OtherText),
            Message(OtherChannel, OtherTwitchId, OtherText),
            RecordOf(SelectedChannel, SubjectTwitchId, "record in selected"),
            RecordOf(OtherChannel, SubjectTwitchId, "record in other"),
            RecordOf(SelectedChannel, OtherTwitchId, OtherText),
            RecordOf(OtherChannel, OtherTwitchId, OtherText)
        );
        await _db.SaveChangesAsync();
    }

    private async Task<JObject> ExportAsync()
    {
        Result<DataExportDto> export = await _sut.RequestExportAsync(
            new(SubjectUser, SelectedChannel, "self_service")
        );
        export.IsSuccess.Should().BeTrue(export.ErrorMessage);
        return JObject.Parse(export.Value.Document);
    }

    private static List<string> TextsOf(JObject document, string section, string column) =>
        document.SelectTokens($"{section}[*].{column}").Select(text => text.ToString()).ToList();

    private static ChatMessage Message(
        Guid channelId,
        string twitchId,
        string text,
        DateTime? sentAt = null
    ) =>
        new()
        {
            Id = Guid.CreateVersion7().ToString(),
            BroadcasterId = channelId,
            UserId = twitchId,
            Username = twitchId,
            DisplayName = twitchId,
            UserType = "viewer",
            Message = text,
            CreatedAt = sentAt ?? Start,
        };

    private static Record RecordOf(Guid channelId, string twitchId, string data) =>
        new()
        {
            BroadcasterId = channelId,
            RecordType = "song_request",
            Data = data,
            UserId = twitchId,
            CreatedAt = Start,
        };
}
