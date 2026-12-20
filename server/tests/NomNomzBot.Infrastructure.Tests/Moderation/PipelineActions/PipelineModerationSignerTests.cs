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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.PipelineActions;

/// <summary>
/// WP-MOD-10 (decision Arc, 2026-12-20): a pipeline ban, timeout or warn is signed by the owner of a signed-up
/// channel only. A moderator's "remove spam in my name" covers spam removal only, so on a channel that is not
/// signed up a pipeline action sends nothing and fails with <c>CHANNEL_NOT_SIGNED_UP</c>, even with an owner
/// token, an opted-in moderator reading and a moderator asking.
/// </summary>
public sealed class PipelineModerationSignerTests : IDisposable
{
    private const string ViewerId = "5005";
    private const string TwitchChannelId = "1001";
    private static readonly Guid Tenant = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e624c01");
    private static readonly Guid Owner = Guid.Parse("019f2802-5c77-7dc8-b6f6-000000000c02");
    private static readonly Guid Moderator = Guid.Parse("019f2802-5c77-7dc8-b6f6-000000000c03");

    private readonly AppDbContext _db = SqliteAppDbContext.Open();
    private readonly IModerationService _moderation = Substitute.For<IModerationService>();

    public PipelineModerationSignerTests()
    {
        _moderation
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Applied());
        _moderation
            .TimeoutAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Applied());
        _moderation
            .WarnUserAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Applied());
    }

    public void Dispose() => _db.Dispose();

    // A not-signed-up channel whose moderator turned on "remove spam in my name", reads the chat, and is the
    // signed-in user asking: every moderator path the spam flows use is open.
    private PipelineModerationService NotSignedUpChannel(bool ownerHasToken)
    {
        _db.Channels.Add(
            new()
            {
                Id = Tenant,
                TwitchChannelId = TwitchChannelId,
                OwnerUserId = Owner,
                IsOnboarded = false,
                Name = "c",
                NameNormalized = "c",
                Provider = AuthEnums.Platform.Twitch,
            }
        );
        _db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = Tenant,
                UserId = Moderator,
                ManagementRole = ManagementRole.Moderator,
                Source = MembershipSource.TwitchBadge,
                RemovesSpamInOwnName = true,
            }
        );
        if (ownerHasToken)
            OwnerTwitchTokenSeed.Add(_db, Owner, TwitchChannelId, TwitchLoginRole.Moderator);
        _db.SaveChanges();

        IModeratorChatReaders readers = Substitute.For<IModeratorChatReaders>();
        readers
            .Snapshot()
            .Returns([
                new ModeratorChatReaderStatus(
                    TwitchChannelId,
                    ModeratorChatReaderState.Reading,
                    Moderator,
                    null
                ),
            ]);
        readers.ModeratorsOf(TwitchChannelId).Returns([Moderator]);
        ICurrentUserService asking = Substitute.For<ICurrentUserService>();
        asking.UserId.Returns(Moderator.ToString());
        asking.IsAuthenticated.Returns(true);

        return new(
            _db,
            _moderation,
            Substitute.For<IChatProvider>(),
            new ActingModeratorResolverService(_db, readers, asking)
        );
    }

    private static Result<ModerationActionResult> Applied() =>
        Result.Success(new ModerationActionResult(true, null));

    private static Task<Result<ModerationActionResult>> RunAsync(
        PipelineModerationService service,
        string action
    ) =>
        action switch
        {
            "ban" => service.BanAsync(Tenant, ViewerId, "spam"),
            "timeout" => service.TimeoutAsync(Tenant, ViewerId, 600, "caps"),
            _ => service.WarnAsync(Tenant, ViewerId, "be kind"),
        };

    // Decision (Arc, 2026-12-20): the streamer never turned the bot on, so not even the owner's own token signs.
    [Theory]
    [MemberData(nameof(ActionsByOwnerToken))]
    public async Task OnANotSignedUpChannel_NothingIsSent_AndTheCodeSaysSo(
        string action,
        bool ownerHasToken
    )
    {
        PipelineModerationService service = NotSignedUpChannel(ownerHasToken);

        Result<ModerationActionResult> result = await RunAsync(service, action);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("CHANNEL_NOT_SIGNED_UP");
        _moderation
            .ReceivedCalls()
            .Should()
            .BeEmpty("a pipeline action on a channel that is not signed up sends nothing");
    }

    public static TheoryData<string, bool> ActionsByOwnerToken =>
        new()
        {
            { "ban", false },
            { "ban", true },
            { "timeout", false },
            { "timeout", true },
            { "warn", false },
            { "warn", true },
        };
}
