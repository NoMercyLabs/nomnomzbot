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
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Stream;

/// <inheritdoc />
public sealed class ShoutoutMessageService(
    IApplicationDbContext db,
    ITemplateHelperValidator templates,
    BroadcastPipelineGuard guard
) : IShoutoutMessageService
{
    // The message is free to change: only the target can lead to the stream.
    private static readonly object NoOtherFields = new();

    public async Task<Result> SaveTemplateAsync(
        Guid broadcasterId,
        string? template,
        BindingTarget? target,
        CancellationToken ct = default
    )
    {
        IQueryable<Channel> stored = db.Channels.Where(row => row.Id == broadcasterId);
        Channel? channel = await stored.FirstOrDefaultAsync(ct);
        if (channel is null)
            return Result.Failure("Channel not found.", "NOT_FOUND");

        string? message = string.IsNullOrWhiteSpace(template) switch
        {
            true => null,
            false => template.Trim(),
        };
        if (message?.Length > Channel.ShoutoutTemplateMaxLength)
            return Result.Failure(
                $"The shoutout message can be at most {Channel.ShoutoutTemplateMaxLength} characters.",
                "VALIDATION_FAILED"
            );

        Result allowed = templates.Validate(message, TemplateHelperContext.EventResponse);
        if (allowed.IsSuccess)
            allowed = await BindingTargetBinder.ValidateAsync(db, broadcasterId, target, ct);
        if (allowed.IsSuccess)
            allowed = await guard.CheckUpdateAsync(
                broadcasterId,
                stored,
                new(NoOtherFields, target, PipelineId: null),
                ct
            );
        if (allowed.IsFailure)
            return allowed;

        channel.ShoutoutTemplate = message;
        BindingTargetBinder.ApplyTo(channel, target, channel.ShoutoutPipelineId);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
