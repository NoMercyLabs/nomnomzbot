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
using NomNomzBot.Infrastructure.Platform.Persistence.DataFixes;

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

// Stoney, 2026-12-04, with a chat shot: the bot said "DukaSoft gifted {amount} sub(s)! How generous!". The first
// event-response defaults used {amount}; the gift event names it {count} and the cheer event {bits}, and the
// channels' saved copies of the old defaults were never moved over (3 channels, 5 rows on the live box).
public sealed class RetiredEventResponseKeySqlTests
{
    private static List<string> Rewrite(params (string EventType, string Message)[] rows)
    {
        using SqliteConnection connection = new("Data Source=:memory:");
        connection.Open();
        Execute(
            connection,
            "CREATE TABLE \"EventResponses\" (\"Id\" INTEGER, \"EventType\" TEXT, \"Message\" TEXT)"
        );
        for (int index = 0; index < rows.Length; index++)
        {
            using SqliteCommand insert = connection.CreateCommand();
            insert.CommandText = "INSERT INTO \"EventResponses\" VALUES ($id, $type, $message)";
            insert.Parameters.AddWithValue("$id", index);
            insert.Parameters.AddWithValue("$type", rows[index].EventType);
            insert.Parameters.AddWithValue("$message", rows[index].Message);
            insert.ExecuteNonQuery();
        }

        foreach (string statement in RetiredEventResponseKeySql.Statements())
            Execute(connection, statement);

        using SqliteCommand read = connection.CreateCommand();
        read.CommandText = "SELECT \"Message\" FROM \"EventResponses\" ORDER BY \"Id\"";
        using SqliteDataReader reader = read.ExecuteReader();
        List<string> messages = [];
        while (reader.Read())
            messages.Add(reader.GetString(0));

        return messages;
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    [Fact]
    public void A_gift_response_names_the_count_and_a_cheer_response_the_bits()
    {
        List<string> messages = Rewrite(
            ("channel.subscription.gift", "{user} gifted {amount} sub(s)! How generous!"),
            ("channel.subscription.gift.anonymous", "Someone gave {Amount} sub(s)!"),
            ("channel.cheer", "{user} cheered {amount} bits! Thank you!")
        );

        messages
            .Should()
            .Equal(
                "{user} gifted {count} sub(s)! How generous!",
                "Someone gave {count} sub(s)!",
                "{user} cheered {bits} bits! Thank you!"
            );
    }

    [Fact]
    public void Other_events_escaped_braces_and_longer_keys_stay_as_they_are()
    {
        List<string> messages = Rewrite(
            ("channel.raid", "{user} raids with {amount}"),
            ("channel.subscription.gift", "\\{amount} {amounts} {count}")
        );

        messages.Should().Equal("{user} raids with {amount}", "\\{amount} {amounts} {count}");
    }
}
