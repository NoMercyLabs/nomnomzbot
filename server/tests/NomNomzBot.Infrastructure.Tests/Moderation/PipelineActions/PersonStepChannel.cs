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

using System.Text.Json;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.PipelineActions;

/// <summary>
/// A signed-up Twitch channel with a streamer, a bot, a moderator and a viewer, for the tests of the steps that
/// act on one named viewer. The database is real; only Twitch and the moderation services are fakes.
/// </summary>
internal sealed class PersonStepChannel : IDisposable
{
    public const string StreamerId = "1001";
    public const string BotId = "2002";
    public const string CallerId = "3003";
    public const string ModeratorId = "4004";
    public const string ViewerId = "5005";
    public static readonly Guid Tenant = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e624d01");
    public static readonly Guid Owner = Guid.Parse("019f2802-5c77-7dc8-b6f6-000000000d02");

    private static readonly IReadOnlyList<TwitchUser> KnownUsers =
    [
        Known(StreamerId, "streamer"),
        Known(BotId, "thebot"),
        Known(CallerId, "caller"),
        Known(ModeratorId, "mod"),
        Known(ViewerId, "viewer"),
    ];

    public PersonStepChannel()
    {
        Db.Channels.Add(
            new()
            {
                Id = Tenant,
                TwitchChannelId = StreamerId,
                OwnerUserId = Owner,
                IsOnboarded = true,
                Name = "streamer",
                NameNormalized = "streamer",
                Provider = AuthEnums.Platform.Twitch,
            }
        );
        Db.BotAccounts.Add(
            new()
            {
                IdentityType = "platform",
                Platform = AuthEnums.Platform.Twitch,
                BotUserId = BotId,
                BotUsername = "thebot",
                IsActive = true,
            }
        );
        Db.SaveChanges();

        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
                Lookup(user => call.Arg<IReadOnlyList<string>>().Contains(user.Login))
            );
        users
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => Lookup(user => call.Arg<IReadOnlyList<string>>().Contains(user.Id)));

        ActingModerator
            .ResolveOwnerAsync(Tenant, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new ActingModerator(Owner, StreamerId)));

        People = new(
            Db,
            Moderation,
            Substitute.For<IModerationListService>(),
            Moderators,
            users,
            new MentionTargetResolver(Db),
            ActingModerator
        );
    }

    public AppDbContext Db { get; } = SqliteAppDbContext.Open();
    public IModerationService Moderation { get; } = Substitute.For<IModerationService>();
    public ITwitchModeratorsApi Moderators { get; } = Substitute.For<ITwitchModeratorsApi>();
    public IActingModeratorResolverService ActingModerator { get; } =
        Substitute.For<IActingModeratorResolverService>();
    public PipelinePersonService People { get; }

    public void Dispose() => Db.Dispose();

    /// <summary>Runs the step as a command typed by the caller, who is never the viewer the step names.</summary>
    public static Task<ActionResult> RunAsync(
        ICommandAction step,
        PipelineExecutionContext run,
        params (string Name, string? Value)[] fields
    )
    {
        Dictionary<string, JsonElement> parameters = [];
        foreach ((string name, string? value) in fields)
            if (value is not null)
                parameters[name] = JsonSerializer.SerializeToElement(value);

        return step.ExecuteAsync(run, new() { Type = step.ActionType, Parameters = parameters });
    }

    public static PipelineExecutionContext Run()
    {
        PipelineExecutionContext run = new()
        {
            BroadcasterId = Tenant,
            TriggeredByUserId = CallerId,
            TriggeredByPlatform = AuthEnums.Platform.Twitch,
            TriggeredByDisplayName = "caller",
            MessageId = "message-1",
            RawMessage = "!step",
        };
        run.Variables["user.id"] = CallerId;
        run.Variables["target.id"] = CallerId;
        return run;
    }

    private static Result<IReadOnlyList<TwitchUser>> Lookup(Func<TwitchUser, bool> matches)
    {
        IReadOnlyList<TwitchUser> found = [.. KnownUsers.Where(matches)];
        return Result.Success(found);
    }

    private static TwitchUser Known(string id, string login) =>
        new(
            id,
            login,
            DisplayName: login,
            Type: "",
            BroadcasterType: "",
            Description: "",
            ProfileImageUrl: "",
            OfflineImageUrl: "",
            ViewCount: 0,
            CreatedAt: DateTimeOffset.UnixEpoch
        );
}
