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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// Viewer reports + moderator triage (moderation.md J.8). Backed by the <see cref="ViewerReport"/> table: a viewer
/// files a report (the reported chatter is get-or-created as a user), moderators list the open queue and resolve
/// each. The row is a truthful record; enforcement stays with the normal ban/timeout tools once a report escalates.
/// </summary>
public sealed class ViewerReportService : IViewerReportService
{
    private const int ReasonMaxLength = 500;

    // The queue states a report can be listed by; a bad filter 400s locally instead of returning a doomed query.
    private static readonly HashSet<string> ReportStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "open",
        "dismissed",
        "escalated",
    };

    private readonly IApplicationDbContext _db;
    private readonly IUserService _users;
    private readonly IEventBus _eventBus;
    private readonly TimeProvider _timeProvider;
    private readonly IModerationProjectionService _history;

    public ViewerReportService(
        IApplicationDbContext db,
        IUserService users,
        IEventBus eventBus,
        TimeProvider timeProvider,
        IModerationProjectionService history
    )
    {
        _history = history;
        _db = db;
        _users = users;
        _eventBus = eventBus;
        _timeProvider = timeProvider;
    }

    public async Task<Result<ViewerReportDto>> FileReportAsync(
        string broadcasterId,
        FileViewerReportRequest request,
        string? reporterUserId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<ViewerReportDto>(broadcasterId);

        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result.Failure<ViewerReportDto>("A report needs a reason.", "VALIDATION_FAILED");
        string reason = request.Reason.Trim();
        if (reason.Length > ReasonMaxLength)
            return Result.Failure<ViewerReportDto>(
                $"A report reason can't exceed {ReasonMaxLength} characters.",
                "VALIDATION_FAILED"
            );
        if (string.IsNullOrWhiteSpace(request.ReportedTwitchUserId))
            return Result.Failure<ViewerReportDto>(
                "A report needs a reported user.",
                "VALIDATION_FAILED"
            );

        bool channelExists = await _db.Channels.AnyAsync(c => c.Id == tenantId, cancellationToken);
        if (!channelExists)
            return Errors.ChannelNotFound<ViewerReportDto>(broadcasterId);

        Result allowed = await EnsureReportableAsync(
            tenantId,
            request.ReportedTwitchUserId,
            cancellationToken
        );
        if (allowed.IsFailure)
            return Result.Failure<ViewerReportDto>(allowed.ErrorMessage!, allowed.ErrorCode!);

        // Resolve (get-or-create) the reported chatter — viewers ARE users, so a report ties to a real Users row.
        Result<UserDto> reported = await _users.GetOrCreateAsync(
            request.ReportedTwitchUserId,
            request.ReportedUsername,
            string.IsNullOrWhiteSpace(request.ReportedDisplayName) switch
            {
                true => request.ReportedUsername,
                false => request.ReportedDisplayName!,
            },
            cancellationToken: cancellationToken
        );
        if (reported.IsFailure)
            return Result.Failure<ViewerReportDto>(reported.ErrorMessage!, reported.ErrorCode!);
        if (!Guid.TryParse(reported.Value.Id, out Guid reportedUserId))
            return Result.Failure<ViewerReportDto>(
                "Could not resolve the reported user.",
                "INTERNAL_ERROR"
            );

        ViewerReport report = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = tenantId,
            ReportedUserId = reportedUserId,
            ReportedTwitchUserId = request.ReportedTwitchUserId,
            ReporterUserId = Guid.TryParse(reporterUserId, out Guid reporterGuid) switch
            {
                true => reporterGuid,
                false => null,
            },
            Reason = reason,
            Status = "open",
        };
        _db.ViewerReports.Add(report);
        await _db.SaveChangesAsync(cancellationToken);
        await PublishAsync(tenantId, report.Id, "created", cancellationToken);

        Dictionary<Guid, string> names = await _db.DisplayNamesAsync(
            [report.ReportedUserId, report.ReporterUserId],
            cancellationToken
        );
        return Result.Success(ToDto(report, request.ReportedUsername, names));
    }

    public async Task<Result<List<ViewerReportDto>>> ListReportsAsync(
        string broadcasterId,
        string status,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<List<ViewerReportDto>>(broadcasterId);
        if (!ReportStatuses.Contains(status))
            return Result.Failure<List<ViewerReportDto>>(
                $"Unknown report status '{status}'. Valid: {string.Join(", ", ReportStatuses)}.",
                "VALIDATION_FAILED"
            );

        List<ViewerReport> reports = await _db
            .ViewerReports.Where(r => r.BroadcasterId == tenantId && r.Status == status)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken);

        Dictionary<Guid, string> names = await _db.DisplayNamesAsync(
            reports.SelectMany(r =>
                new[] { r.ReportedUserId, r.ReporterUserId, r.ResolvedByUserId }
            ),
            cancellationToken
        );

        List<ViewerReportDto> dtos =
        [
            .. reports.Select(r => ToDto(r, names.GetValueOrDefault(r.ReportedUserId), names)),
        ];
        return Result.Success(dtos);
    }

    public async Task<Result<ViewerReportDto>> ResolveReportAsync(
        string broadcasterId,
        Guid reportId,
        string action,
        string? resolverUserId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.NotFound<ViewerReportDto>("Viewer report", reportId.ToString());

        string status = action.Trim().ToLowerInvariant() switch
        {
            "dismiss" => "dismissed",
            "escalate" => "escalated",
            _ => "",
        };
        if (status.Length == 0)
            return Result.Failure<ViewerReportDto>(
                "Unknown action. Supported: dismiss, escalate.",
                "VALIDATION_FAILED"
            );

        ViewerReport? report = await _db.ViewerReports.FirstOrDefaultAsync(
            r => r.Id == reportId && r.BroadcasterId == tenantId,
            cancellationToken
        );
        if (report is null)
            return Errors.NotFound<ViewerReportDto>("Viewer report", reportId.ToString());

        bool newlyValidated = status == "escalated" && report.Status != status;
        report.Status = status;
        report.ResolvedByUserId = Guid.TryParse(resolverUserId, out Guid resolverGuid) switch
        {
            true => resolverGuid,
            false => null,
        };
        report.ResolvedAt = _timeProvider.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(cancellationToken);
        if (newlyValidated)
            await RecordValidatedAsync(report, cancellationToken);
        await PublishAsync(tenantId, report.Id, "updated", cancellationToken);

        Dictionary<Guid, string> names = await _db.DisplayNamesAsync(
            [report.ReportedUserId, report.ReporterUserId, report.ResolvedByUserId],
            cancellationToken
        );
        return Result.Success(ToDto(report, names.GetValueOrDefault(report.ReportedUserId), names));
    }

    /// <summary>The streamer, the bot and the channel's moderators are never the target of a report.</summary>
    private async Task<Result> EnsureReportableAsync(
        Guid broadcasterId,
        string twitchUserId,
        CancellationToken ct
    )
    {
        Result unprotected = await ProtectedAccounts.EnsureNotProtectedAsync(
            _db,
            broadcasterId,
            AuthEnums.Platform.Twitch,
            twitchUserId,
            "reported",
            ct
        );
        if (unprotected.IsFailure)
            return unprotected;

        bool isModerator = await _db.IsChannelModeratorAsync(
            broadcasterId,
            AuthEnums.Platform.Twitch,
            twitchUserId,
            ct
        );
        return isModerator switch
        {
            true => Result.Failure(
                "A moderator of the channel can't be reported.",
                ChannelModeratorQueries.RefusalCode
            ),
            false => Result.Success(),
        };
    }

    /// <summary>An escalated report is a validated one: it goes on the reported viewer's history.</summary>
    private async Task RecordValidatedAsync(ViewerReport report, CancellationToken ct)
    {
        // A resolver that is not a user id reads as no user, which names nobody.
        ModeratorActor actor = await ModeratorActor.ReadAsync(
            _db,
            report.ResolvedByUserId ?? Guid.Empty,
            ct
        );
        await _history.ApplyActionAsync(
            report.BroadcasterId,
            report.ReportedTwitchUserId,
            ModerationHistoryEntryKinds.ReportValidated,
            _timeProvider.GetUtcNow().UtcDateTime,
            actor.TwitchUserId,
            actor.DisplayName,
            report.Reason,
            ct: ct
        );
    }

    private Task PublishAsync(
        Guid broadcasterId,
        Guid reportId,
        string action,
        CancellationToken ct
    ) =>
        _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "viewer-reports",
                EntityId = reportId.ToString(),
                Action = action,
            },
            ct
        );

    private static ViewerReportDto ToDto(
        ViewerReport report,
        string? reportedUsername,
        Dictionary<Guid, string> names
    ) =>
        new(
            report.Id,
            report.ReportedTwitchUserId,
            reportedUsername,
            report.Reason,
            report.Status,
            report.ReporterUserId is { } reporter ? names.GetValueOrDefault(reporter) : null,
            report.CreatedAt,
            report.ResolvedAt,
            report.ResolvedByUserId is { } resolver ? names.GetValueOrDefault(resolver) : null
        );
}
