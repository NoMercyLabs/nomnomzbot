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

using System.Linq.Expressions;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Moderation;
using Record = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The moderation rows about a person, and the ones that name them as a moderator. A row that still protects a
/// channel or the platform stays without name and words; a row that protects nobody any more goes. Run it before
/// the profile and the accounts are erased: some staff columns can only be matched by name.
/// </summary>
internal sealed class PersonModerationRows(
    DbContext db,
    Guid userId,
    IReadOnlyList<PersonAccount> accounts,
    PersonTableEraser eraser
)
{
    private const string NoteRecordType = "user_note";

    // The actor of these records is a moderator, and what they did to others stays.
    private static readonly string[] StaffRecordTypes =
    [
        ChatAuditActionData.RecordType,
        ModerationActionRecord.RecordType,
        "moderation_rule",
        "moderation_rule_action",
        "command_action",
        NoteRecordType,
    ];

    /// <summary>How many rows of each table <see cref="EraseAsync"/> would delete or empty.</summary>
    public Task<IReadOnlyDictionary<string, int>> CountAsync(CancellationToken cancellationToken) =>
        RunAsync(step => step.CountAsync, cancellationToken);

    public Task<IReadOnlyDictionary<string, int>> EraseAsync(CancellationToken cancellationToken) =>
        RunAsync(step => step.EraseAsync, cancellationToken);

    private async Task<IReadOnlyDictionary<string, int>> RunAsync(
        Func<Step, Func<CancellationToken, Task<int>>> act,
        CancellationToken cancellationToken
    )
    {
        List<Step> steps =
        [
            .. SpentAndKept(),
            .. await ChatLinesAsync(cancellationToken),
            .. await RecordsAsync(cancellationToken),
            .. await StaffColumnsAsync(cancellationToken),
        ];
        Dictionary<string, int> rows = [];
        foreach (Step step in steps)
            rows[step.Table] =
                rows.GetValueOrDefault(step.Table) + await act(step)(cancellationToken);
        return rows;
    }

    private IEnumerable<Step> SpentAndKept() =>
        [
            // The rows that UpheldStrikes counts.
            .. Split<SpamDetection>(detection =>
                !detection.WasDryRun
                && detection.Outcome >= SpamOutcome.DeleteAndQueue
                && detection.OverturnedAt == null
                && detection.DeletedAt == null
                && !detection.Signals.Contains(nameof(ContentSignal.AccountAgeGate))
            ),
            .. Split<FollowBotBlock>(block => block.RestoredAt == null && !block.WasDryRun),
            .. Split<NetworkBlock>(block =>
                block.Status != NetworkBlockStatus.Lifted || block.LiftFailedChannelIds != ""
            ),
            .. Split<NetworkNukeBatch>(batch => batch.Status != NetworkNukeStatus.Reverted),
            .. Split<RaidWaveMember>(member => member.ReleasedAt == null),
            .. Split<YouTubeLiveChatBan>(ban => ban.DeletedAt == null),
            .. Split<MassBanBatchTarget>(target => target.ProcessedAt == null || target.Banned),
            .. Split(
                All<ViewerReport>().Where(report => report.ReportedUserId == userId),
                report => report.Status == "open" && report.DeletedAt == null
            ),
            Emptied(eraser.RowsOf<ModerationHistoryEntry>()),
        ];

    private async Task<IEnumerable<Step>> ChatLinesAsync(CancellationToken cancellationToken)
    {
        List<string> removed = await eraser
            .RowsOf<ChatMessage>()
            .Where(line => line.DeletedAt != null)
            .Select(line => line.Id)
            .ToListAsync(cancellationToken);
        Dictionary<string, string> lineOf = removed.ToDictionary(ChatAuditActionData.Deletion);
        List<string> removals = [.. lineOf.Keys];
        List<string> recorded = await All<Record>()
            .Where(record =>
                record.RecordType == ChatAuditActionData.RecordType
                && record.DeletedAt == null
                && removals.Contains(record.Data)
            )
            .Select(record => record.Data)
            .ToListAsync(cancellationToken);
        List<string> strikes = [.. recorded.Select(data => lineOf[data])];

        IQueryable<ChatMessage> kept = eraser
            .RowsOf<ChatMessage>()
            .Where(line => strikes.Contains(line.Id));
        Step emptied = Emptied(kept);
        return
        [
            Gone(eraser.RowsOf<ChatMessage>().Where(line => !strikes.Contains(line.Id))),
            emptied with
            {
                EraseAsync = async token =>
                {
                    await kept.ExecuteUpdateAsync(
                        update =>
                            update
                                .SetProperty(line => line.Fragments, [])
                                .SetProperty(line => line.Badges, [])
                                .SetProperty(line => line.SourceBadges, (List<ChatBadge>?)null),
                        token
                    );
                    return await emptied.EraseAsync(token);
                },
            },
        ];
    }

    private async Task<IEnumerable<Step>> RecordsAsync(CancellationToken cancellationToken)
    {
        string actor = userId.ToString();
        IQueryable<int> own = eraser
            .RowsOf<Record>()
            .Where(record => !StaffRecordTypes.Contains(record.RecordType))
            .Select(record => record.Id);
        IQueryable<int> asStaff = eraser.RowsOf<Record>().Select(record => record.Id);
        IReadOnlyList<Record> about = await RecordsAboutAsync(cancellationToken);
        List<int> notes =
        [
            .. about.Where(record => record.RecordType == NoteRecordType).Select(note => note.Id),
        ];
        Dictionary<int, string> nameless = about
            .Where(record => record.RecordType == ModerationActionRecord.RecordType)
            .Select(record => (record.Id, record.Data, Nameless: WithoutNameAndWords(record.Data)))
            .Where(record => record.Data != record.Nameless)
            .ToDictionary(record => record.Id, record => record.Nameless);

        return
        [
            Gone(
                All<Record>().Where(record => own.Contains(record.Id) || notes.Contains(record.Id))
            ),
            Named(
                (
                    All<Record>()
                        .Where(record =>
                            StaffRecordTypes.Contains(record.RecordType)
                            && !notes.Contains(record.Id)
                            && (record.UserId == actor || asStaff.Contains(record.Id))
                        ),
                    record => record.UserId
                )
            ),
            new(
                TableOf<Record>(),
                _ => Task.FromResult(nameless.Count),
                async token =>
                {
                    foreach ((int id, string data) in nameless)
                        await All<Record>()
                            .Where(record => record.Id == id)
                            .ExecuteUpdateAsync(
                                update => update.SetProperty(record => record.Data, data),
                                token
                            );
                    return nameless.Count;
                }
            ),
        ];
    }

    private async Task<IReadOnlyList<Record>> RecordsAboutAsync(CancellationToken cancellationToken)
    {
        List<Record> about = [];
        foreach (string id in accounts.Select(account => account.Id).Distinct())
        {
            var candidates = await All<Record>()
                .AsNoTracking()
                .Where(record =>
                    (
                        record.RecordType == ModerationActionRecord.RecordType
                        || record.RecordType == NoteRecordType
                    ) && record.Data.Contains(id)
                )
                .Select(record => new
                {
                    Record = record,
                    ChannelPlatform = All<Channel>()
                        .Where(channel => channel.Id == record.BroadcasterId)
                        .Select(channel => channel.Provider)
                        .FirstOrDefault(),
                })
                .ToListAsync(cancellationToken);
            about.AddRange(
                candidates
                    .Where(row => IsAbout(row.Record, id, row.ChannelPlatform))
                    .Select(row => row.Record)
            );
        }
        return about;
    }

    // An old note does not say its platform; the channel it was written in does.
    private bool IsAbout(Record record, string id, string? channelPlatform)
    {
        if (ReadObject(record.Data) is not { } data)
            return false;
        (string? subject, string? platform) = record.RecordType switch
        {
            NoteRecordType => (
                (string?)data["SubjectTwitchUserId"],
                (string?)data["SubjectPlatform"] ?? channelPlatform
            ),
            _ => ((string?)data["TargetUserId"], (string?)data["Provider"]),
        };
        return subject == id && IsTheirs(platform, id, record.CreatedAt);
    }

    private bool IsTheirs(string? platform, string id, DateTime moment) =>
        accounts.Any(account =>
            account.Provider == (platform ?? AuthEnums.Platform.Twitch)
            && account.Id == id
            && account.HeldAt(moment)
        );

    private static string WithoutNameAndWords(string json)
    {
        JsonObject data = ReadObject(json)!;
        foreach (string field in new[] { "TargetUsername", "Reason" })
            if (data[field] is not null)
                data[field] = null;
        return data.ToJsonString();
    }

    private static JsonObject? ReadObject(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            return null; // An imported row can hold plain text; it names no target.
        }
    }

    private async Task<IEnumerable<Step>> StaffColumnsAsync(CancellationToken cancellationToken)
    {
        List<string> names = await NamesAsync(cancellationToken);
        IQueryable<ModerationHistoryEntry> judged = await JudgedAsync(cancellationToken);
        // The owner's id marks the timeouts of the channel's own games, which are no strikes.
        IQueryable<ModerationHistoryEntry> judgedForOthers = judged.Where(entry =>
            !All<Channel>()
                .Any(channel =>
                    channel.Id == entry.BroadcasterId
                    && channel.TwitchChannelId == entry.ModeratorTwitchUserId
                )
        );
        return
        [
            Named(
                (judged, entry => entry.ModeratorDisplayName),
                (judgedForOthers, entry => entry.ModeratorTwitchUserId)
            ),
            Named(
                (
                    All<MassBanBatch>().Where(batch => batch.OperatorUserId == userId),
                    batch => batch.OperatorDisplayName
                ),
                (
                    All<MassBanBatch>().Where(batch => names.Contains(batch.DecidedByDisplayName!)),
                    batch => batch.DecidedByDisplayName
                )
            ),
            Named(
                (
                    All<RaidWave>().Where(wave => names.Contains(wave.DecidedBy!)),
                    wave => wave.DecidedBy
                )
            ),
            Named(
                (
                    All<RaidWaveMember>().Where(member => names.Contains(member.ReleasedBy!)),
                    member => member.ReleasedBy
                )
            ),
            Reporter(All<ViewerReport>().Where(report => report.ReporterUserId == userId)),
        ];
    }

    /// <summary>The history rows the person signed; one from before the bot knew them has only the account.</summary>
    private async Task<IQueryable<ModerationHistoryEntry>> JudgedAsync(
        CancellationToken cancellationToken
    )
    {
        List<string> ids = [.. accounts.Select(account => account.Id).Distinct()];
        var unknown = await All<ModerationHistoryEntry>()
            .Where(entry =>
                entry.ModeratorUserId == null && ids.Contains(entry.ModeratorTwitchUserId!)
            )
            .Select(entry => new
            {
                entry.Id,
                Account = entry.ModeratorTwitchUserId!,
                entry.OccurredAt,
                Platform = All<Channel>()
                    .Where(channel => channel.Id == entry.BroadcasterId)
                    .Select(channel => channel.Provider)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        List<Guid> theirs =
        [
            .. unknown
                .Where(entry => IsTheirs(entry.Platform, entry.Account, entry.OccurredAt))
                .Select(entry => entry.Id),
        ];
        return All<ModerationHistoryEntry>()
            .Where(entry => entry.ModeratorUserId == userId || theirs.Contains(entry.Id));
    }

    private async Task<List<string>> NamesAsync(CancellationToken cancellationToken)
    {
        User user = await All<User>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == userId, cancellationToken);
        List<UserIdentity> identities = await eraser
            .RowsOf<UserIdentity>()
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return
        [
            .. identities
                .SelectMany(identity =>
                    new[] { identity.ProviderUsername, identity.ProviderDisplayName }
                )
                .Concat([user.Username, user.DisplayName])
                .OfType<string>()
                .Where(name => name.Length > 0 && name != PersonTableEraser.ErasedDisplayName)
                .Distinct(),
        ];
    }

    private IQueryable<TRow> All<TRow>()
        where TRow : class => db.Set<TRow>().IgnoreQueryFilters();

    private string TableOf<TRow>()
        where TRow : class => db.Set<TRow>().EntityType.GetTableName()!;

    private IEnumerable<Step> Split<TRow>(Expression<Func<TRow, bool>> protects)
        where TRow : class => Split(eraser.RowsOf<TRow>(), protects);

    private IEnumerable<Step> Split<TRow>(
        IQueryable<TRow> rows,
        Expression<Func<TRow, bool>> protects
    )
        where TRow : class
    {
        Expression<Func<TRow, bool>> spent = Expression.Lambda<Func<TRow, bool>>(
            Expression.Not(protects.Body),
            protects.Parameters
        );
        return [Gone(rows.Where(spent)), Emptied(rows.Where(protects))];
    }

    private Step Gone<TRow>(IQueryable<TRow> rows)
        where TRow : class => new(TableOf<TRow>(), rows.CountAsync, rows.ExecuteDeleteAsync);

    private Step Emptied<TRow>(IQueryable<TRow> rows)
        where TRow : class =>
        new(
            TableOf<TRow>(),
            token => eraser.CountFilledAsync(rows, token),
            token => eraser.ClearAsync(rows, token)
        );

    /// <summary>
    /// Writes "erased" in each column that names the person; an empty one stays empty. A row with two such columns
    /// counts once.
    /// </summary>
    private Step Named<TRow>(
        params (IQueryable<TRow> Rows, Expression<Func<TRow, string?>> Column)[] signatures
    )
        where TRow : class
    {
        IQueryable<TRow> signed = signatures
            .Select(signature => Filled(signature.Rows, signature.Column))
            .Aggregate((left, right) => left.Union(right));
        return new(
            TableOf<TRow>(),
            signed.CountAsync,
            async token =>
            {
                int rows = await signed.CountAsync(token);
                foreach (
                    (IQueryable<TRow> named, Expression<Func<TRow, string?>> column) in signatures
                )
                    await Filled(named, column)
                        .ExecuteUpdateAsync(
                            update => update.SetProperty(column, PersonTableEraser.ErasedId),
                            token
                        );
                return rows;
            }
        );
    }

    private static IQueryable<TRow> Filled<TRow>(
        IQueryable<TRow> rows,
        Expression<Func<TRow, string?>> column
    )
        where TRow : class =>
        rows.Where(
            Expression.Lambda<Func<TRow, bool>>(
                Expression.AndAlso(
                    Expression.NotEqual(column.Body, Expression.Constant(null, typeof(string))),
                    Expression.NotEqual(
                        column.Body,
                        Expression.Constant(PersonTableEraser.ErasedId)
                    )
                ),
                column.Parameters
            )
        );

    private Step Reporter(IQueryable<ViewerReport> reports) =>
        new(
            TableOf<ViewerReport>(),
            reports.CountAsync,
            token =>
                reports.ExecuteUpdateAsync(
                    update => update.SetProperty(report => report.ReporterUserId, (Guid?)null),
                    token
                )
        );

    private sealed record Step(
        string Table,
        Func<CancellationToken, Task<int>> CountAsync,
        Func<CancellationToken, Task<int>> EraseAsync
    );
}
