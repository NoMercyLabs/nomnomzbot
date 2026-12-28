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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Moderation;

/// <inheritdoc cref="IPipelineReportService"/>
public sealed class PipelineReportService(IApplicationDbContext db, IViewerReportService reports)
    : IPipelineReportService
{
    public async Task<Result> FileAsync(
        PipelineExecutionContext run,
        PipelinePerson person,
        string reason,
        CancellationToken ct = default
    )
    {
        // Twitch always gives the login; without it the report would store a display name as the login.
        if (person.Provider != AuthEnums.Platform.Twitch || person.Login is null)
            return Result.Failure("viewer reports work on Twitch only", "NOT_SUPPORTED");

        Guid? reporter = await ReporterAsync(run, ct);
        return await reports.FileReportAsync(
            run.BroadcasterId.ToString(),
            new()
            {
                ReportedTwitchUserId = person.UserId,
                ReportedUsername = person.Login,
                ReportedDisplayName = person.DisplayName,
                Reason = reason,
            },
            reporter?.ToString(),
            ct
        );
    }

    // A chat message carries the platform's id; a redemption already carries ours. A timer has no person.
    private async Task<Guid?> ReporterAsync(PipelineExecutionContext run, CancellationToken ct)
    {
        IQueryable<Guid> matches = Guid.TryParse(run.TriggeredByUserId, out Guid known) switch
        {
            true => db.Users.Where(user => user.Id == known).Select(user => user.Id),
            false => db.UsersOnPlatform(run.PlatformOfTriggeringUser(), run.TriggeredByUserId)
                .Select(user => user.Id),
        };
        return await matches.Select(id => (Guid?)id).FirstOrDefaultAsync(ct);
    }
}
