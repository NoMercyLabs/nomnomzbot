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

using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Domain.Billing.Enums;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Notifications.Sources;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>The purge of a deleted channel on the schema the migrations make, with foreign keys enforced.</summary>
public sealed partial class ChannelPurgeTests : IClassFixture<MigratedSqlite>, IDisposable
{
    private const string Gone = "gone";
    private const string Sibling = "sibling";
    private const string Stranger = "stranger";
    private const string NoChannel = "none";
    private static readonly DateTime DeletedAt = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly SqliteConnection _connection;
    private readonly FakeTimeProvider _clock = new(new(DeletedAt));
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"nnz-purge-{Guid.NewGuid():N}"
    );
    private readonly ChannelFiles _files;

    public ChannelPurgeTests(MigratedSqlite migrated)
    {
        _connection = migrated.OpenCopy();
        _files = new([_root]);
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [GeneratedRegex("Broadcaster|Channel|Tenant", RegexOptions.None, 1000)]
    private static partial Regex ChannelWords();

    private AppDbContext NewDb(params IInterceptor[] interceptors) =>
        new(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_connection)
                .AddInterceptors(interceptors)
                .Options
        );

    private Task<int> PurgeAsync(AppDbContext db, int day = 31)
    {
        _clock.SetUtcNow(new(DeletedAt.AddDays(day)));
        return new ChannelPurgeService(
            db,
            _files,
            _clock,
            NullLogger<ChannelPurgeService>.Instance
        ).PurgeDueAsync(CancellationToken.None);
    }

    private static Guid IdOf(string table, string owner) =>
        new(MD5.HashData(Encoding.UTF8.GetBytes($"{table}:{owner}")));

    private static Guid ChannelIdOf(string owner) => IdOf(ChannelPurgeTables.Channels, owner);

    [Fact]
    public void Every_table_that_names_a_channel_is_purged_or_kept_with_a_reason()
    {
        using AppDbContext db = NewDb();
        Dictionary<string, ChannelPurgeTable> purged = ChannelPurgeTables
            .InDeleteOrder(db.Model)
            .ToDictionary(step => step.Table.Table, step => step.Table);

        List<string> undecided =
        [
            .. from entity in db.Model.GetEntityTypes()
            let table = entity.GetTableName()!
            where !ChannelPurgeTables.Kept.ContainsKey(table) && table != "Channels"
            from column in entity.GetProperties()
            where
                (
                    column.ClrType == typeof(string)
                    || column.ClrType == typeof(Guid)
                    || column.ClrType == typeof(Guid?)
                )
                && (
                    ChannelWords().IsMatch(column.Name)
                    || column
                        .GetContainingForeignKeys()
                        .Any(key => key.PrincipalEntityType.ClrType == typeof(Channel))
                )
                && column.Name != "BroadcasterType"
                && !ChannelPurgeTables.OtherChannelColumns.ContainsKey($"{table}.{column.Name}")
                && !(
                    purged.TryGetValue(table, out ChannelPurgeTable? entry)
                    && (entry.Columns.Contains(column.Name) || entry.TwitchIdColumn == column.Name)
                )
            select $"{table}.{column.Name}",
        ];

        undecided.Should().BeEmpty();
        purged.Keys.Should().NotIntersectWith(ChannelPurgeTables.Kept.Keys);
        ChannelPurgeTables
            .KeptTypes.Select(type => db.Model.FindEntityType(type)!.GetTableName())
            .Should()
            .BeEquivalentTo(
                ChannelBlastRadiusSources
                    .All.Select(source =>
                        db.Model.FindEntityType(source.EntityType)!.GetTableName()
                    )
                    .Where(table => ChannelPurgeTables.Kept.ContainsKey(table!)),
                "the delete dialog counts only what the purge removes"
            );
    }

    [Fact]
    public async Task Only_the_deleted_channel_loses_its_rows_in_every_table()
    {
        await SeedAsync(Sibling, Stranger, NoChannel);
        Dictionary<string, List<string>> others = await DumpAsync();
        await SeedAsync(Gone);
        await DeleteChannelAsync();
        await using AppDbContext db = NewDb();

        int purged = await PurgeAsync(db);

        ComplianceAuditLog audit = await db.ComplianceAuditLogs.SingleAsync(row =>
            row.RequestType == "channel_purge"
        );
        purged.Should().Be(1, string.Join(", ", audit.TablesAffected));
        Dictionary<string, List<string>> after = await DumpAsync();
        IReadOnlyList<ChannelPurgeStep> steps = ChannelPurgeTables.InDeleteOrder(db.Model);
        foreach (string table in steps.Select(step => step.Table.Table))
            after[table].Should().BeEquivalentTo(others[table], table);
        foreach (string table in others.Keys)
            others[table].Except(after[table]).Should().BeEmpty(table);
        foreach (string table in ChannelPurgeTables.Kept.Keys)
            after[table].Count.Should().BeGreaterThan(others[table].Count, $"{table} is kept");
        audit.BroadcasterId.Should().Be(ChannelIdOf(Gone));
        audit.Outcome.Should().Be("completed");
        audit
            .TablesAffected.Should()
            .BeEquivalentTo(steps.Select(step => $"{step.Table.Table}: 1"));
        audit.RowsAffected.Should().Be(steps.Count);
    }

    [Theory]
    [InlineData(29, false)]
    [InlineData(31, true)]
    public async Task A_channel_goes_only_after_the_window(int days, bool isGone)
    {
        await SeedAsync(Gone);
        await DeleteChannelAsync();
        await using AppDbContext db = NewDb();

        await PurgeAsync(db, days);

        (await HasChannelAsync(db)).Should().Be(!isGone);
        (await db.Timers.IgnoreQueryFilters().AnyAsync()).Should().Be(!isGone);
    }

    [Fact]
    public async Task A_channel_restored_after_the_check_loses_nothing()
    {
        await SeedAsync(Gone);
        await DeleteChannelAsync();
        Dictionary<string, List<string>> before = await DumpAsync();
        await using AppDbContext db = NewDb(
            new BeforeCommand("UPDATE \"Channels\"", "UPDATE \"Channels\" SET \"DeletedAt\" = NULL")
        );

        int purged = await PurgeAsync(db);

        purged.Should().Be(0);
        Dictionary<string, List<string>> after = await DumpAsync();
        foreach (string table in before.Keys.Where(table => table != "Channels"))
            after[table].Should().BeEquivalentTo(before[table], table);
        (await db.Channels.AnyAsync(channel => channel.Id == ChannelIdOf(Gone))).Should().BeTrue();
    }

    [Fact]
    public async Task Two_jobs_at_once_purge_the_channel_one_time()
    {
        await SeedAsync(Gone);
        await DeleteChannelAsync();
        Directory.CreateDirectory(_root);
        string shared = $"DataSource={Path.Combine(_root, "shared.db")};Pooling=False";
        await using (SqliteConnection file = new(shared))
        {
            await file.OpenAsync();
            _connection.BackupDatabase(file);
        }
        // Both jobs have the channel on their list before either of them deletes.
        using Barrier bothHaveTheList = new(participantCount: 2);

        int[] purged = await Task.WhenAll(
            Task.Run(() => PurgeSharedAsync(shared, bothHaveTheList)),
            Task.Run(() => PurgeSharedAsync(shared, bothHaveTheList))
        );

        purged.Should().BeEquivalentTo([1, 0]);
        await using AppDbContext db = SharedDb(shared);
        ComplianceAuditLog audit = await db.ComplianceAuditLogs.SingleAsync(row =>
            row.RequestType == "channel_purge"
        );
        audit.Outcome.Should().Be("completed");
        (await HasChannelAsync(db)).Should().BeFalse();
    }

    private async Task<int> PurgeSharedAsync(string shared, Barrier bothHaveTheList)
    {
        await using AppDbContext db = SharedDb(shared, new MeetBeforeTransaction(bothHaveTheList));
        return await PurgeAsync(db);
    }

    private static AppDbContext SharedDb(string shared, params IInterceptor[] interceptors) =>
        new(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(shared)
                .AddInterceptors(interceptors)
                .Options
        );

    [Theory]
    [InlineData(SubscriptionStatus.Active)]
    [InlineData(SubscriptionStatus.PastDue)]
    [InlineData(SubscriptionStatus.Incomplete)]
    public async Task A_channel_with_a_running_paid_plan_stays_until_the_plan_ends(
        SubscriptionStatus status
    )
    {
        await SeedAsync(Sibling, Gone);
        await DeleteChannelAsync();
        await SetPlanAsync(status);
        await ExecuteAsync("UPDATE \"Users\" SET \"IsPlatformPrincipal\" = 1");
        Dictionary<string, List<string>> before = await DumpAsync();
        await using AppDbContext db = NewDb();

        (await PurgeAsync(db)).Should().Be(0);

        Dictionary<string, List<string>> after = await DumpAsync();
        foreach (string table in before.Keys.Where(table => table != "ComplianceAuditLogs"))
            after[table].Should().BeEquivalentTo(before[table], table);
        ComplianceAuditLog refused = await db.ComplianceAuditLogs.SingleAsync(row =>
            row.RequestType == "channel_purge"
        );
        refused.Outcome.Should().Be("paid_plan_running");
        refused.RowsAffected.Should().Be(0);
        ActionRequiredItemDto item = (await OperatorItemsAsync(db)).Should().ContainSingle().Which;
        item.TitleKey.Should().Be("attention_channel_purge_paid_plan_title");
        item.MessageKey.Should().Be("attention_channel_purge_paid_plan_message");
        item.Parameters.Should().Contain("plan", "gone-StripeSubscriptionId");

        await SetPlanAsync(SubscriptionStatus.Canceled);
        (await PurgeAsync(db)).Should().Be(1);
        (await OperatorItemsAsync(db)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_granted_plan_that_nobody_pays_does_not_stop_the_purge()
    {
        await SeedAsync(Gone);
        await DeleteChannelAsync();
        await SetPlanAsync(SubscriptionStatus.Active, stripeSubscriptionId: null);
        await using AppDbContext db = NewDb();

        (await PurgeAsync(db)).Should().Be(1);
    }

    [Fact]
    public async Task Old_events_of_a_freed_twitch_id_go_and_events_of_the_fresh_channel_stay()
    {
        await SeedAsync(Stranger, Gone);
        await DeleteChannelAsync();
        await using AppDbContext db = NewDb();

        await ExpiredChannels.ReleaseTwitchIdAsync(
            db,
            "twitch-gone",
            DeletedAt.AddDays(31),
            CancellationToken.None
        );

        (await InboxOwnersAsync(db)).Should().Equal("twitch-stranger");
        db.Add(
            new EventSubInboxMessage
            {
                MessageId = "fresh",
                SubscriptionType = "channel.follow",
                SubscriptionVersion = "2",
                SubscriptionId = "fresh",
                TwitchBroadcasterUserId = "twitch-gone",
                EventJson = "{}",
            }
        );
        await db.SaveChangesAsync();
        (await PurgeAsync(db)).Should().Be(1);
        (await InboxOwnersAsync(db)).Should().BeEquivalentTo("twitch-stranger", "twitch-gone");
    }

    [Fact]
    public async Task A_twitch_id_freed_during_the_run_keeps_its_new_events()
    {
        await SeedAsync(Gone);
        await DeleteChannelAsync();
        await using AppDbContext db = NewDb(
            new BeforeCommand(
                "UPDATE \"Channels\"",
                "UPDATE \"Channels\" SET \"TwitchChannelId\" = NULL"
            )
        );

        (await PurgeAsync(db)).Should().Be(1);

        (await InboxOwnersAsync(db)).Should().Equal("twitch-gone");
    }

    private static Task<List<string>> InboxOwnersAsync(AppDbContext db) =>
        db.Set<EventSubInboxMessage>()
            .Select(message => message.TwitchBroadcasterUserId)
            .ToListAsync();

    [Theory]
    [InlineData(AuthEnums.Platform.YouTube)]
    [InlineData(AuthEnums.Platform.Kick)]
    public async Task A_purged_platform_channel_comes_back_only_after_its_owner_connects_again(
        string platform
    )
    {
        const string accountId = "platform-account";
        await SeedAsync(Sibling, Gone);
        await ExecuteAsync(
            $"UPDATE \"Channels\" SET \"Provider\" = '{platform}', \"ExternalChannelId\" = '{accountId}' WHERE \"TwitchChannelId\" = 'twitch-gone'"
        );
        await using AppDbContext db = NewDb();
        await ConnectAsync(db, platform, accountId);
        await DeleteChannelAsync();
        await PurgeAsync(db);
        PlatformChannelProvisioner provisioner = new(db);

        Guid? beforeConnect = await provisioner.GetOrCreateAsync(
            IdOf("Users", Gone),
            platform,
            accountId,
            "Fresh"
        );
        _clock.Advance(TimeSpan.FromHours(1));
        await ConnectAsync(db, platform, accountId);
        Guid? afterConnect = await provisioner.GetOrCreateAsync(
            IdOf("Users", Gone),
            platform,
            accountId,
            "Fresh"
        );

        beforeConnect.Should().BeNull();
        Channel fresh = await db
            .Channels.AsNoTracking()
            .SingleAsync(channel => channel.Provider == platform);
        fresh.Id.Should().Be(afterConnect!.Value).And.NotBe(ChannelIdOf(Gone));
        fresh.OwnerUserId.Should().Be(IdOf("Users", Gone));
    }

    // The owner's other channel holds the connection, as the connect flow does.
    private async Task ConnectAsync(AppDbContext db, string platform, string accountId)
    {
        IntegrationTokenVault vault = AuthTestBuilder.RealVault(db, _clock);
        Result<IntegrationConnectionDto> connection = await vault.UpsertConnectionAsync(
            new(
                ChannelIdOf(Sibling),
                platform,
                accountId,
                "Fresh",
                [],
                ClientId: null,
                IsByok: false,
                ConnectedByUserId: null,
                SettingsJson: null
            )
        );
        Result stored = await vault.StoreTokensAsync(
            connection.Value.Id,
            new("access", "refresh", AppToken: null, AccessExpiresAt: null)
        );
        stored.IsSuccess.Should().BeTrue(stored.ErrorMessage);
    }

    [Fact]
    public async Task A_failure_in_the_middle_keeps_the_channel_whole_and_the_operator_sees_it()
    {
        await SeedAsync(Sibling, Gone);
        await DeleteChannelAsync();
        await ExecuteAsync(
            "UPDATE \"Users\" SET \"IsPlatformPrincipal\" = 1",
            "CREATE TRIGGER block_purge BEFORE DELETE ON \"Pipelines\" BEGIN SELECT RAISE(ABORT, 'blocked'); END"
        );
        Dictionary<string, List<string>> before = await DumpAsync();
        await using AppDbContext db = NewDb();

        (await PurgeAsync(db)).Should().Be(0);

        Dictionary<string, List<string>> after = await DumpAsync();
        foreach (string table in before.Keys.Where(table => table != "ComplianceAuditLogs"))
            after[table].Should().BeEquivalentTo(before[table], table);
        ComplianceAuditLog failed = await db.ComplianceAuditLogs.SingleAsync(row =>
            row.RequestType == "channel_purge"
        );
        failed.Outcome.Should().Be("failed");
        failed.TablesAffected.Should().Equal("Pipelines: 0");
        ActionRequiredItemDto item = (await OperatorItemsAsync(db)).Should().ContainSingle().Which;
        item.TitleKey.Should().Be("attention_channel_purge_failed_title");
        item.Count.Should().Be(1);

        await ExecuteAsync("DROP TRIGGER block_purge");
        (await PurgeAsync(db)).Should().Be(1);
        (await OperatorItemsAsync(db)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_row_of_another_channel_that_would_go_along_stops_the_purge()
    {
        await SeedAsync(Stranger, Gone);
        await DeleteChannelAsync();
        await ExecuteAsync(
            $"UPDATE \"PipelineSteps\" SET \"PipelineId\" = '{IdOf("Pipelines", Gone).ToString().ToUpperInvariant()}'"
        );
        await using AppDbContext db = NewDb();

        (await PurgeAsync(db)).Should().Be(0);

        (await db.PipelineSteps.IgnoreQueryFilters().CountAsync()).Should().Be(2);
        (await HasChannelAsync(db)).Should().BeTrue();
    }

    [Fact]
    public async Task The_files_of_only_that_channel_go()
    {
        await SeedAsync(Gone);
        await DeleteChannelAsync();
        string gone = NewFolder(ChannelIdOf(Gone));
        string stranger = NewFolder(ChannelIdOf(Stranger));
        await using AppDbContext db = NewDb();

        await PurgeAsync(db);

        Directory.Exists(gone).Should().BeFalse();
        File.Exists(Path.Combine(stranger, "clip.mp3")).Should().BeTrue();
    }

    private string NewFolder(Guid channelId)
    {
        string folder = Path.Combine(_root, channelId.ToString("N"));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "clip.mp3"), "sound");
        return folder;
    }

    private async Task<List<ActionRequiredItemDto>> OperatorItemsAsync(AppDbContext db)
    {
        Result<List<ActionRequiredItemDto>> items = await new ChannelPurgeFailedSource(
            db,
            _files
        ).GetItemsAsync(ChannelIdOf(Sibling), new HashSet<string>());
        return items.Value;
    }

    private static Task<bool> HasChannelAsync(AppDbContext db) =>
        db.Channels.IgnoreQueryFilters().AnyAsync(channel => channel.Id == ChannelIdOf(Gone));

    private async Task DeleteChannelAsync()
    {
        await using AppDbContext db = NewDb();
        await db
            .Channels.Where(channel => channel.Id == ChannelIdOf(Gone))
            .ExecuteUpdateAsync(row =>
                row.SetProperty(channel => channel.DeletedAt, (DateTime?)DeletedAt)
            );
        await SetPlanAsync(SubscriptionStatus.Canceled);
    }

    private async Task SetPlanAsync(
        SubscriptionStatus status,
        string? stripeSubscriptionId = "gone-StripeSubscriptionId"
    )
    {
        await using AppDbContext db = NewDb();
        await db
            .Subscriptions.Where(plan => plan.BroadcasterId == ChannelIdOf(Gone))
            .ExecuteUpdateAsync(row =>
                row.SetProperty(plan => plan.Status, status)
                    .SetProperty(plan => plan.StripeSubscriptionId, stripeSubscriptionId)
            );
    }

    private async Task ExecuteAsync(params string[] statements)
    {
        foreach (string statement in statements)
        {
            await using SqliteCommand command = _connection.CreateCommand();
            command.CommandText = statement;
            await command.ExecuteNonQueryAsync();
        }
    }

    private async Task<Dictionary<string, List<string>>> DumpAsync()
    {
        await using AppDbContext db = NewDb();
        Dictionary<string, List<string>> dump = [];
        foreach (string table in db.Model.GetEntityTypes().Select(type => type.GetTableName()!))
        {
            await using SqliteCommand command = _connection.CreateCommand();
            command.CommandText = $"SELECT * FROM \"{table}\"";
            await using SqliteDataReader reader = await command.ExecuteReaderAsync();
            List<string> rows = [];
            while (await reader.ReadAsync())
            {
                object[] values = new object[reader.FieldCount];
                reader.GetValues(values);
                rows.Add(string.Join('|', values));
            }
            dump[table] = rows;
        }
        return dump;
    }

    // One row per table and owner. Every link points to a row of the same owner, so the keys hold.
    private async Task SeedAsync(params string[] owners)
    {
        await ExecuteAsync("PRAGMA foreign_keys = OFF");
        await using AppDbContext db = NewDb();
        IReadOnlyList<ChannelPurgeStep> steps = ChannelPurgeTables.InDeleteOrder(db.Model);
        List<IEntityType> tables =
        [
            .. steps.Select(step => step.Entity),
            .. db
                .Model.GetEntityTypes()
                .Where(type => ChannelPurgeTables.Kept.ContainsKey(type.GetTableName()!)),
            db.Model.FindEntityType(typeof(User))!,
        ];
        foreach (string owner in owners)
        foreach (IEntityType table in tables)
        {
            ChannelPurgeTable? entry = steps.FirstOrDefault(step => step.Entity == table)?.Table;
            if (owner == NoChannel && !CanHaveNoChannel(table, entry))
                continue;
            db.Add(NewRow(table, entry, owner));
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
        await ExecuteAsync("PRAGMA foreign_keys = ON");
    }

    private static bool CanHaveNoChannel(IEntityType table, ChannelPurgeTable? entry) =>
        entry is { Parents.Count: 0, TwitchIdColumn: null }
        && entry.Columns.All(column => table.GetProperty(column).IsNullable);

    private static object NewRow(IEntityType table, ChannelPurgeTable? entry, string owner)
    {
        object row = Activator.CreateInstance(table.ClrType)!;
        foreach (IProperty column in table.GetProperties())
        {
            if (column.PropertyInfo is not { CanWrite: true } info)
                continue;
            if (ValueOf(table, entry, column, owner) is { } value)
                info.SetValue(row, value);
            else if (column.IsForeignKey() && column.IsNullable)
                info.SetValue(row, null);
        }
        return row;
    }

    private static object? ValueOf(
        IEntityType table,
        ChannelPurgeTable? entry,
        IProperty column,
        string owner
    )
    {
        Type type = Nullable.GetUnderlyingType(column.ClrType) ?? column.ClrType;
        bool namesChannel =
            entry?.Columns.Contains(column.Name) == true
            || (entry is null && column.Name is "BroadcasterId" or "TargetBroadcasterId");
        if (namesChannel && table.GetTableName() != ChannelPurgeTables.Channels)
            return owner == NoChannel ? null : AsKey(type, ChannelIdOf(owner));
        if (entry?.TwitchIdColumn == column.Name || column.Name == "TwitchChannelId")
            return $"twitch-{owner}";
        if (entry?.Parents.FirstOrDefault(parent => parent.Column == column.Name) is { } link)
            return IdOf(link.Table, owner);
        if (column.GetContainingForeignKeys().FirstOrDefault() is { } key)
            return LinkOf(key, type, owner);
        if (column.IsPrimaryKey() && (type == typeof(Guid) || type == typeof(string)))
            return AsKey(type, IdOf(table.GetTableName()!, owner));
        if (type == typeof(Guid) && !column.IsNullable)
            return IdOf($"{table.GetTableName()}.{column.Name}", owner);
        return type == typeof(string) ? $"{owner}-{column.Name}" : null;
    }

    // The owner of the deleted channel owns the sibling too.
    private static object? LinkOf(IForeignKey key, Type type, string owner) =>
        key.PrincipalEntityType.GetTableName() switch
        {
            "Users" => IdOf("Users", owner == Sibling ? Gone : owner),
            "Channels" when owner == NoChannel => null,
            "BotAccounts" or "Pronouns" => type == typeof(Guid) ? IdOf("BotAccounts", owner) : null,
            { } parent => AsKey(type, IdOf(parent, owner)),
            null => null,
        };

    private static object AsKey(Type type, Guid id) => type == typeof(string) ? id.ToString() : id;

    /// <summary>Runs one statement right before the first command that holds the given text.</summary>
    private sealed class BeforeCommand(string text, string statement) : DbCommandInterceptor
    {
        private bool _done;

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (!_done && command.CommandText.Contains(text, StringComparison.Ordinal))
            {
                _done = true;
                await using DbCommand restore = command.Connection!.CreateCommand();
                restore.Transaction = command.Transaction;
                restore.CommandText = statement;
                await restore.ExecuteNonQueryAsync(cancellationToken);
            }
            return result;
        }
    }

    /// <summary>Holds the first transaction of a job until the other job is at the same point.</summary>
    private sealed class MeetBeforeTransaction(Barrier meeting) : DbTransactionInterceptor
    {
        private bool _done;

        public override ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
            DbConnection connection,
            TransactionStartingEventData eventData,
            InterceptionResult<DbTransaction> result,
            CancellationToken cancellationToken = default
        )
        {
            if (!_done && !meeting.SignalAndWait(TimeSpan.FromMinutes(1), cancellationToken))
                throw new TimeoutException("The other job never reached its first transaction.");
            _done = true;
            return ValueTask.FromResult(result);
        }
    }
}
