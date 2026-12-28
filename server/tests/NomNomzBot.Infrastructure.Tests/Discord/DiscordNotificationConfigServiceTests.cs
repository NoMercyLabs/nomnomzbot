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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Domain.Discord;
using NomNomzBot.Domain.Discord.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Discord;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Discord;

/// <summary>
/// Behavior tests for the notification-config service (discord.md §3.2). Proves the persisted rule shape
/// (including the <c>[VC:JSON]</c> embed round-trip), the <c>(GuildConnectionId, TriggerType)</c> uniqueness,
/// milestone-field validation, and the template preview rendering.
/// </summary>
public sealed class DiscordNotificationConfigServiceTests
{
    [Fact]
    public async Task CreateConfigAsync_PersistsFullRule_WithEmbedJsonRoundTrip()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await DiscordTestHarness.SeedChannelAsync(database);
        Guid connectionId = await DiscordTestHarness.SeedActiveConnectionAsync(database, channel);

        DiscordEmbedDto embed = new(
            "Live now",
            "Come watch",
            "#9146FF",
            "https://img/thumb.png",
            null,
            "footer text",
            [new("Game", "Just Chatting", true)]
        );

        DiscordNotificationConfigDto created;
        await using (DiscordTestDbContext db = database.NewContext())
        {
            DiscordNotificationConfigService service = NewService(db);
            Result<DiscordNotificationConfigDto> result = await service.CreateConfigAsync(
                channel,
                connectionId,
                new("go_live", "chan-123", null, "{broadcaster} live", embed, null, null)
            );
            result.IsSuccess.Should().BeTrue(result.ErrorMessage);
            created = result.Value;
        }

        // The persisted row carries the full shape, and the embed JSON survives a DB round-trip via Newtonsoft.
        await using (DiscordTestDbContext db = database.NewContext())
        {
            DiscordNotificationConfig stored = await db.DiscordNotificationConfigs.SingleAsync();
            stored.Id.Should().Be(created.Id);
            stored.TriggerType.Should().Be("go_live");
            stored.TargetChannelId.Should().Be("chan-123");
            stored.MessageTemplate.Should().Be("{broadcaster} live");
            stored.ConfigSchemaVersion.Should().Be(1);
            stored.EmbedConfig.Should().NotBeNull();
            stored.EmbedConfig!.Title.Should().Be("Live now");
            stored.EmbedConfig!.Color.Should().Be("#9146FF");
            stored.EmbedConfig!.Fields.Should().ContainSingle();
            stored.EmbedConfig!.Fields![0].Name.Should().Be("Game");
        }
    }

    [Fact]
    public async Task CreateConfigAsync_DuplicateTrigger_IsAlreadyExists()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await DiscordTestHarness.SeedChannelAsync(database);
        Guid connectionId = await DiscordTestHarness.SeedActiveConnectionAsync(database, channel);

        CreateDiscordNotificationConfigRequest request = new(
            "go_live",
            "chan-1",
            null,
            "msg",
            null,
            null,
            null
        );

        await using (DiscordTestDbContext db = database.NewContext())
            (await NewService(db).CreateConfigAsync(channel, connectionId, request))
                .IsSuccess.Should()
                .BeTrue();

        await using (DiscordTestDbContext db = database.NewContext())
        {
            Result<DiscordNotificationConfigDto> second = await NewService(db)
                .CreateConfigAsync(channel, connectionId, request);
            second.IsFailure.Should().BeTrue();
            second.ErrorCode.Should().Be("ALREADY_EXISTS");
        }
    }

    [Fact]
    public async Task A_removed_rule_can_be_added_again()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await DiscordTestHarness.SeedChannelAsync(database);
        Guid connectionId = await DiscordTestHarness.SeedActiveConnectionAsync(database, channel);
        Guid firstId;
        await using (DiscordTestDbContext db = database.NewContext())
            firstId = (
                await NewService(db)
                    .CreateConfigAsync(
                        channel,
                        connectionId,
                        new("go_live", "chan-1", null, "old", null, null, null)
                    )
            )
                .Value
                .Id;
        await using (DiscordTestDbContext db = database.NewContext())
            (await NewService(db).DeleteConfigAsync(channel, firstId)).IsSuccess.Should().BeTrue();

        await using (DiscordTestDbContext db = database.NewContext())
        {
            Result<DiscordNotificationConfigDto> again = await NewService(db)
                .CreateConfigAsync(
                    channel,
                    connectionId,
                    new("go_live", "chan-2", null, "new", null, null, null)
                );
            again.IsSuccess.Should().BeTrue(again.ErrorMessage);
        }

        await using (DiscordTestDbContext db = database.NewContext())
        {
            DiscordNotificationConfig stored = await db.DiscordNotificationConfigs.SingleAsync();
            stored.TargetChannelId.Should().Be("chan-2");
            stored.MessageTemplate.Should().Be("new");
        }
    }

    [Fact]
    public async Task CreateConfigAsync_MilestoneTriggerWithoutFields_FailsValidation()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await DiscordTestHarness.SeedChannelAsync(database);
        Guid connectionId = await DiscordTestHarness.SeedActiveConnectionAsync(database, channel);

        await using DiscordTestDbContext db = database.NewContext();
        Result<DiscordNotificationConfigDto> result = await NewService(db)
            .CreateConfigAsync(
                channel,
                connectionId,
                new(
                    "milestone",
                    "chan-1",
                    null,
                    "msg",
                    null,
                    MilestoneType: null, // missing — required for milestone
                    MilestoneThreshold: null,
                    Enabled: true
                )
            );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task PreviewAsync_RendersTemplateAgainstSampleData_WithoutPosting()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await DiscordTestHarness.SeedChannelAsync(database);
        Guid connectionId = await DiscordTestHarness.SeedActiveConnectionAsync(database, channel);

        Guid configId;
        await using (DiscordTestDbContext db = database.NewContext())
        {
            Result<DiscordNotificationConfigDto> created = await NewService(db)
                .CreateConfigAsync(
                    channel,
                    connectionId,
                    new(
                        "go_live",
                        "chan-1",
                        null,
                        "{channel.name} playing {channel.game}",
                        null,
                        null,
                        null
                    )
                );
            configId = created.Value.Id;
        }

        await using (DiscordTestDbContext db = database.NewContext())
        {
            Result<DiscordNotificationPreviewDto> preview = await NewService(db)
                .PreviewAsync(channel, configId);
            preview.IsSuccess.Should().BeTrue(preview.ErrorMessage);
            // The sample data filled the placeholders — no {{...}} left.
            preview.Value.RenderedContent.Should().Be("SampleStreamer playing Just Chatting");
        }
    }

    [Fact]
    public async Task PreviewAsync_FillsEveryPlaceholderEveryTriggerOffers()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await DiscordTestHarness.SeedChannelAsync(database);
        Guid connectionId = await DiscordTestHarness.SeedActiveConnectionAsync(database, channel);

        foreach (
            DiscordNotificationTrigger trigger in DiscordConfigDefaults.NotificationTriggerCatalog
        )
        {
            string template = string.Join(
                " ",
                trigger.Placeholders.Select(placeholder => "{" + placeholder + "}")
            );
            Guid configId;
            await using (DiscordTestDbContext db = database.NewContext())
            {
                Result<DiscordNotificationConfigDto> created = await NewService(db)
                    .CreateConfigAsync(
                        channel,
                        connectionId,
                        new(trigger.Name, "chan-1", null, template, null, null, null)
                    );
                created.IsSuccess.Should().BeTrue(created.ErrorMessage);
                configId = created.Value.Id;
            }

            await using (DiscordTestDbContext db = database.NewContext())
            {
                Result<DiscordNotificationPreviewDto> preview = await NewService(db)
                    .PreviewAsync(channel, configId);
                preview.IsSuccess.Should().BeTrue(preview.ErrorMessage);
                // A placeholder nothing fills prints as written, so a brace left over is a missing sample.
                preview.Value.RenderedContent.Should().NotContain("{", trigger.Name);
            }
        }
    }

    [Fact]
    public async Task A_new_rule_cannot_post_to_a_channel_on_another_server()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await DiscordTestHarness.SeedChannelAsync(database);
        Guid connectionId = await DiscordTestHarness.SeedActiveConnectionAsync(database, channel);

        await using DiscordTestDbContext db = database.NewContext();
        Result<DiscordNotificationConfigDto> created = await NewService(db)
            .CreateConfigAsync(
                channel,
                connectionId,
                new("go_live", "foreign-chan", null, "live", null, null, null)
            );

        created.ErrorCode.Should().Be("VALIDATION_FAILED");
        created.ErrorMessage.Should().Contain("not on your connected server");
        (await db.DiscordNotificationConfigs.AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task A_saved_rule_cannot_be_moved_to_a_channel_on_another_server()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await DiscordTestHarness.SeedChannelAsync(database);
        Guid connectionId = await DiscordTestHarness.SeedActiveConnectionAsync(database, channel);
        Guid configId = await DiscordTestHarness.SeedConfigAsync(
            database,
            channel,
            connectionId,
            "live",
            "chan-1"
        );

        await using (DiscordTestDbContext db = database.NewContext())
        {
            Result<DiscordNotificationConfigDto> updated = await NewService(db)
                .UpdateConfigAsync(
                    channel,
                    configId,
                    new(true, "foreign-chan", null, "moved", null, null, null)
                );
            updated.ErrorCode.Should().Be("VALIDATION_FAILED");
            updated.ErrorMessage.Should().Contain("not on your connected server");
        }

        await using (DiscordTestDbContext db = database.NewContext())
        {
            DiscordNotificationConfig stored = await db.DiscordNotificationConfigs.SingleAsync();
            stored.TargetChannelId.Should().Be("chan-1");
            stored.MessageTemplate.Should().Be("live");
        }
    }

    // ─── Helpers ─────────────────────────────────────────────────────────────

    private static DiscordNotificationConfigService NewService(DiscordTestDbContext db) =>
        new(
            db,
            new DiscordTestUnitOfWork(db),
            DiscordTemplateTestSupport.CreateResolver(),
            DiscordTemplateTestSupport.CreateValidator(),
            Substitute.For<IEventBus>(),
            new RecordingGateway()
        );
}
