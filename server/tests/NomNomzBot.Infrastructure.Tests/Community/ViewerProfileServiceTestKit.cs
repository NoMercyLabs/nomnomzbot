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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Analytics;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Quotes.Dtos;
using NomNomzBot.Application.Quotes.Services;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Community;
using NomNomzBot.Infrastructure.Stream.RaidSuggestions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Community;

/// <summary>
/// The real <see cref="ViewerProfileService"/> over any database, with neighbor services that know nothing
/// about the viewer until a test tells them otherwise.
/// </summary>
internal static class ViewerProfileServiceTestKit
{
    public static (
        ViewerProfileService Sut,
        IViewerAnalyticsService Analytics,
        IPermitService Permits,
        IQuoteService Quotes,
        ITtsConfigService Tts
    ) Create(
        IApplicationDbContext db,
        IFollowStateService? follows = null,
        ISpamDefenseService? spam = null,
        ITwitchUsersApi? users = null
    )
    {
        spam ??= Substitute.For<ISpamDefenseService>();
        users ??= Substitute.For<ITwitchUsersApi>();
        if (follows is null)
        {
            follows = Substitute.For<IFollowStateService>();
            follows
                .ResolveAsync(
                    Arg.Any<Guid>(),
                    Arg.Any<string>(),
                    Arg.Any<string>(),
                    Arg.Any<CancellationToken>()
                )
                .Returns(FollowLookup.Unknown);
        }

        IViewerAnalyticsService analytics = Substitute.For<IViewerAnalyticsService>();
        IPermitService permits = Substitute.For<IPermitService>();
        IQuoteService quotes = Substitute.For<IQuoteService>();
        ITtsConfigService tts = Substitute.For<ITtsConfigService>();

        analytics
            .GetProfileAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Errors.NotFound<ViewerProfileDto>("Viewer profile", ""));
        analytics
            .GetStreakAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Errors.NotFound<WatchStreakDto>("Watch streak", ""));
        permits
            .ListActiveGrantsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<PermitGrantDto>>([]));
        quotes
            .ListByUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<PaginationParams>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new PagedList<QuoteDto>([], 1, 10, 0)));
        tts.GetUserVoiceAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Errors.NotFound<Application.Tts.Dtos.UserTtsVoiceDto>("TTS voice assignment", "")
            );

        ViewerProfileService sut = new(
            db,
            analytics,
            permits,
            quotes,
            tts,
            follows,
            spam,
            new RaidHistoryReader(db),
            users
        );
        return (sut, analytics, permits, quotes, tts);
    }
}
