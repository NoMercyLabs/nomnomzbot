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
using Microsoft.EntityFrameworkCore.Metadata;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Platform.Persistence;
using Record = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>Makes a filled row of a person for any table on <see cref="PersonDataTables"/>.</summary>
internal static class PersonTableRows
{
    public static readonly Guid SubjectUser = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    public static readonly Guid OtherUser = Guid.Parse("00000000-0000-0000-0000-0000000000b2");

    // Short enough for every text column that Postgres limits.
    public const string SubjectMarker = "subject";
    public const string OtherMarker = "another";

    public static string PlatformIdOf(Guid person) => $"tw-{MarkerOf(person)}";

    private static string MarkerOf(Guid person) =>
        person == SubjectUser ? SubjectMarker : OtherMarker;

    // The generic row of UserIdentities is the person's YouTube account, with the marker as its id.
    public static string AccountIdOf(PersonTable entry, Guid person) =>
        entry.OnlyPlatform switch
        {
            AuthEnums.Platform.YouTube => MarkerOf(person),
            _ => PlatformIdOf(person),
        };

    public static User NewUser(Guid person) =>
        new()
        {
            Id = person,
            TwitchUserId = PlatformIdOf(person),
            Username = MarkerOf(person),
            UsernameNormalized = MarkerOf(person),
            DisplayName = MarkerOf(person),
        };

    public static object NewRow(IEntityType table, Guid person)
    {
        PersonTable entry = PersonDataTables.Of(table);
        object row = Activator.CreateInstance(table.ClrType)!;
        foreach (IProperty column in table.GetProperties())
        {
            if (
                column.PropertyInfo is { CanWrite: true } info
                && ValueOf(entry, column, person) is { } value
            )
                info.SetValue(row, value);
        }
        // A platform id belongs to a person together with its platform, so that must be a real one.
        if (entry is { Platform: { } platform, PlatformParent: null })
            table.GetProperty(platform).PropertyInfo!.SetValue(row, AuthEnums.Platform.Twitch);
        GiveMeaning(row);
        return row;
    }

    /// <summary>Adds the rows that the foreign keys of this row point at, so the database accepts it.</summary>
    public static async Task AddParentsAsync(AppDbContext db, object row)
    {
        foreach (IForeignKey key in db.Entry(row).Metadata.GetForeignKeys())
        {
            IEntityType table = key.PrincipalEntityType;
            if (
                db.Entry(row).Property(key.Properties[0]).CurrentValue is not { } id
                || await db.FindAsync(table.ClrType, id) is not null
            )
                continue;
            object parent =
                key.DependentToPrincipal?.PropertyInfo?.GetValue(row) ?? NewParent(table, id);
            await AddParentsAsync(db, parent);
            db.Add(parent);
        }
    }

    /// <summary>What makes a removed chat line a strike: the record that a moderator removed it.</summary>
    public static Record RemovalOf(ChatMessage line) =>
        new()
        {
            BroadcasterId = line.BroadcasterId,
            RecordType = ChatAuditActionData.RecordType,
            UserId = "moderator",
            Data = ChatAuditActionData.Deletion(line.Id),
        };

    private static object? ValueOf(PersonTable entry, IProperty column, Guid person)
    {
        Type type = Nullable.GetUnderlyingType(column.ClrType) ?? column.ClrType;
        bool isPersonKey = entry.Keys.Contains(column.Name);
        if (type == typeof(Guid))
            return isPersonKey ? person : Guid.CreateVersion7();
        if (type == typeof(string))
            return isPersonKey ? AccountIdOf(entry, person) : TextOf(column, MarkerOf(person));
        if (column.IsPrimaryKey())
            return null;
        if (type == typeof(int))
            return person == SubjectUser ? 1 : 2;
        if (type == typeof(long))
            return person == SubjectUser ? 1L : 2L;
        return null;
    }

    // Postgres checks the length of a text and the shape of JSON; SQLite does not.
    private static string TextOf(IProperty column, string text) =>
        column.GetColumnType() switch
        {
            "jsonb" => $"\"{text}\"",
            _ => text[..Math.Min(text.Length, column.GetMaxLength() ?? text.Length)],
        };

    private static void GiveMeaning(object row)
    {
        switch (row)
        {
            case UserIdentity identity:
                identity.Provider = AuthEnums.Platform.YouTube;
                break;
            case ConsentRecord consent:
                consent.Status = "granted";
                break;
            case RaidWaveMember member:
                member.Wave = new()
                {
                    Id = member.WaveId,
                    BroadcasterId = Guid.CreateVersion7(),
                    Provider = AuthEnums.Platform.Twitch,
                    Trigger = RaidWaveTriggers.Burst,
                };
                break;
            // Only a row that still protects a channel stays, so these three must.
            case ChatMessage line:
                line.Id = Guid.CreateVersion7().ToString();
                line.DeletedAt = DateTime.UtcNow;
                break;
            case SpamDetection detection:
                detection.Outcome = SpamOutcome.DeleteAndQueue;
                break;
            case ViewerReport report:
                report.Status = "open";
                break;
        }
    }

    // A parent belongs to nobody in the test and has only the columns that must be filled.
    private static object NewParent(IEntityType table, object id)
    {
        object parent = Activator.CreateInstance(table.ClrType)!;
        foreach (IProperty column in table.GetProperties())
        {
            if (column.PropertyInfo is not { CanWrite: true } info)
                continue;
            if (column.IsPrimaryKey())
                info.SetValue(parent, id);
            else if (column.IsNullable)
                info.SetValue(parent, null);
            else if (column.ClrType == typeof(string))
                info.SetValue(parent, TextOf(column, Guid.NewGuid().ToString("N")));
            else if (column.ClrType == typeof(Guid))
                info.SetValue(parent, Guid.CreateVersion7());
        }
        return parent;
    }
}
