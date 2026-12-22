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
using NomNomzBot.Application.Chat;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Common.Picking;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.Quotes.Dtos;
using NomNomzBot.Application.Quotes.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Quotes.Entities;
using NomNomzBot.Domain.Quotes.Events;

namespace NomNomzBot.Infrastructure.Quotes;

/// <summary>
/// The quote library service (quotes.md §3). Adds run under a transaction so the per-channel number
/// allocation (<see cref="ITenantSequenceAllocator"/>) commits atomically with the row insert; reads/edits
/// stay scoped to the tenant and respect the soft-delete filter.
/// </summary>
public sealed class QuoteService : IQuoteService
{
    /// <summary>The per-tenant sequence this subsystem owns; one stream of numbers per channel (D1).</summary>
    private const string QuoteNumberSequence = "quote_number";

    private readonly IApplicationDbContext _db;
    private readonly ITenantSequenceAllocator _sequences;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IEventBus _eventBus;
    private readonly TimeProvider _timeProvider;

    public QuoteService(
        IApplicationDbContext db,
        ITenantSequenceAllocator sequences,
        IUnitOfWork unitOfWork,
        IEventBus eventBus,
        TimeProvider timeProvider
    )
    {
        _db = db;
        _sequences = sequences;
        _unitOfWork = unitOfWork;
        _eventBus = eventBus;
        _timeProvider = timeProvider;
    }

    public async Task<Result<QuoteDto>> AddAsync(
        Guid broadcasterId,
        AddQuoteRequest request,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return Result.Failure<QuoteDto>("Quote text is required.", "VALIDATION_FAILED");

        string text = request.Text.Trim();
        if (text.Length > 500)
            return Result.Failure<QuoteDto>(
                "Quote text cannot exceed 500 characters.",
                "VALIDATION_FAILED"
            );

        bool channelExists = await _db.Channels.AnyAsync(c => c.Id == broadcasterId, ct);
        if (!channelExists)
            return Errors.ChannelNotFound<QuoteDto>(broadcasterId.ToString());

        // The number allocation and the row insert must land together: allocate inside the transaction so a
        // crash between the two never burns a number or hands out a duplicate (the allocator row-locks the
        // tenant's sequence; the unique (BroadcasterId, Number) index is the final backstop).
        // Retriable unit (Npgsql's retrying strategy rejects a bare Begin/Commit). The event publishes
        // stay OUTSIDE it: a retried attempt re-runs everything inside the lambda, and a duplicate
        // QuoteAddedEvent would be a real double-fire on every consumer.
        Result<QuoteDto> allocated = await _unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                Result<long> next = await _sequences.NextAsync(
                    broadcasterId,
                    QuoteNumberSequence,
                    token
                );
                if (next.IsFailure)
                    return Result.Failure<QuoteDto>(next.ErrorMessage, next.ErrorCode);

                DateTime createdAt = _timeProvider.GetUtcNow().UtcDateTime;
                string? quotedDisplayName = request.QuotedDisplayName?.Trim();
                Guid? resolvedUserId = await ResolveQuotedUserIdAsync(
                    broadcasterId,
                    quotedDisplayName,
                    token
                );
                Quote quote = new()
                {
                    Id = Guid.CreateVersion7(),
                    BroadcasterId = broadcasterId,
                    Number = (int)next.Value,
                    Text = text,
                    QuotedDisplayName = quotedDisplayName,
                    UserId = resolvedUserId,
                    ContextGame = request.ContextGame?.Trim(),
                    QuotedAt = request.QuotedAt ?? createdAt,
                    CreatedByUserId = request.CreatedByUserId,
                };

                _db.Quotes.Add(quote);
                await _unitOfWork.SaveChangesAsync(token);
                return Result.Success(ToDto(quote));
            },
            ct,
            shouldCommit: created => created.IsSuccess
        );

        if (allocated.IsFailure)
            return allocated;

        QuoteDto created = allocated.Value;
        await _eventBus.PublishAsync(
            new QuoteAddedEvent
            {
                BroadcasterId = broadcasterId,
                QuoteId = created.Id,
                Number = created.Number,
                CreatedByUserId = request.CreatedByUserId,
            },
            ct
        );
        await _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "quotes",
                EntityId = created.Id.ToString(),
                Action = "created",
            },
            ct
        );

        return allocated;
    }

    public async Task<Result<QuoteDto>> GetAsync(
        Guid broadcasterId,
        int number,
        CancellationToken ct = default
    )
    {
        Quote? quote = await _db.Quotes.FirstOrDefaultAsync(
            q => q.BroadcasterId == broadcasterId && q.Number == number,
            ct
        );

        if (quote is null)
            return Errors.NotFound<QuoteDto>("Quote", $"#{number}");

        return Result.Success(ToDto(quote));
    }

    public async Task<Result<QuoteDto>> GetRandomAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        // The soft-delete global filter already excludes deleted rows; count then pick a uniform offset so the
        // selection is uniform over the live set without materialising every quote.
        IQueryable<Quote> query = _db.Quotes.Where(q => q.BroadcasterId == broadcasterId);
        int total = await query.CountAsync(ct);
        if (total == 0)
            return Result.Failure<QuoteDto>("This channel has no quotes yet.", "QUOTES_EMPTY");

        int offset = NoImmediateRepeatPicker.NextIndex(total, $"quote:{broadcasterId}");
        Quote quote = await query.OrderBy(q => q.Number).Skip(offset).Take(1).FirstAsync(ct);

        return Result.Success(ToDto(quote));
    }

    public async Task<Result<PagedList<QuoteDto>>> ListAsync(
        Guid broadcasterId,
        QuoteSearch search,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<Quote> query = _db.Quotes.Where(q => q.BroadcasterId == broadcasterId);

        if (!string.IsNullOrWhiteSpace(search.Term))
        {
            string term = search.Term.Trim();
            // Provider-appropriate case-insensitive contains (EF maps to ILIKE on Npgsql, a collation-aware
            // LIKE elsewhere) over the body and the attribution (quotes.md §1).
            query = query.Where(q =>
                EF.Functions.Like(q.Text, $"%{term}%")
                || (
                    q.QuotedDisplayName != null
                    && EF.Functions.Like(q.QuotedDisplayName, $"%{term}%")
                )
            );
        }

        // By name, a quote nobody is credited for comes last in both directions.
        IOrderedQueryable<Quote>? ordered = pagination.SortBy?.ToLowerInvariant() switch
        {
            null or "" or "created" => query.OrderBy(
                q => q.Number,
                pagination.IsDescending(natural: true)
            ),
            "name" => query
                .OrderBy(q => q.QuotedDisplayName == null)
                .ThenBy(
                    q => q.QuotedDisplayName!.ToLower(),
                    pagination.IsDescending(natural: false)
                )
                .ThenByDescending(q => q.Number),
            _ => null,
        };
        if (ordered is null)
            return Errors.UnknownSort<PagedList<QuoteDto>>(pagination.SortBy, "created", "name");

        int total = await query.CountAsync(ct);

        List<QuoteDto> items = await ordered
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .Select(q => new QuoteDto(
                q.Id,
                q.Number,
                q.Text,
                q.QuotedDisplayName,
                q.ContextGame,
                q.QuotedAt,
                q.CreatedAt,
                q.UserId
            ))
            .ToListAsync(ct);

        return Result.Success(
            new PagedList<QuoteDto>(items, pagination.Page, pagination.PageSize, total)
        );
    }

    public async Task<Result<PagedList<QuoteDto>>> ListByUserAsync(
        Guid broadcasterId,
        Guid userId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        // A quote is credited by free-text name; UserId is only set when the resolver matched at add/edit time.
        // Older rows stay unlinked, so an unlinked quote also counts when its credited name is this viewer's.
        var viewer = await _db
            .Users.Where(u => u.Id == userId)
            .Select(u => new { u.UsernameNormalized, u.DisplayName })
            .FirstOrDefaultAsync(ct);
        List<string> names = [];
        if (viewer is not null)
        {
            foreach (
                string name in new[]
                {
                    viewer.UsernameNormalized,
                    viewer.DisplayName.ToLowerInvariant(),
                }
            )
            {
                names.Add(name);
                names.Add("@" + name);
            }
        }

        IQueryable<Quote> query = _db.Quotes.Where(q =>
            q.BroadcasterId == broadcasterId
            && (
                q.UserId == userId
                || (
                    q.UserId == null
                    && q.QuotedDisplayName != null
                    && names.Contains(q.QuotedDisplayName.ToLower())
                )
            )
        );

        int total = await query.CountAsync(ct);

        List<QuoteDto> items = await query
            .OrderByDescending(q => q.Number)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .Select(q => new QuoteDto(
                q.Id,
                q.Number,
                q.Text,
                q.QuotedDisplayName,
                q.ContextGame,
                q.QuotedAt,
                q.CreatedAt,
                q.UserId
            ))
            .ToListAsync(ct);

        return Result.Success(
            new PagedList<QuoteDto>(items, pagination.Page, pagination.PageSize, total)
        );
    }

    public async Task<Result<QuoteDto>> EditAsync(
        Guid broadcasterId,
        int number,
        EditQuoteRequest request,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return Result.Failure<QuoteDto>("Quote text is required.", "VALIDATION_FAILED");

        string text = request.Text.Trim();
        if (text.Length > 500)
            return Result.Failure<QuoteDto>(
                "Quote text cannot exceed 500 characters.",
                "VALIDATION_FAILED"
            );

        Quote? quote = await _db.Quotes.FirstOrDefaultAsync(
            q => q.BroadcasterId == broadcasterId && q.Number == number,
            ct
        );

        if (quote is null)
            return Errors.NotFound<QuoteDto>("Quote", $"#{number}");

        // Number is immutable (quotes.md §3) — only the body and attribution change.
        quote.Text = text;
        quote.QuotedDisplayName = request.QuotedDisplayName?.Trim();
        quote.UserId = await ResolveQuotedUserIdAsync(broadcasterId, quote.QuotedDisplayName, ct);
        quote.ContextGame = request.ContextGame?.Trim();
        quote.QuotedAt = request.QuotedAt ?? quote.QuotedAt;

        await _db.SaveChangesAsync(ct);
        await _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "quotes",
                EntityId = quote.Id.ToString(),
                Action = "updated",
            },
            ct
        );

        return Result.Success(ToDto(quote));
    }

    public async Task<Result> DeleteAsync(
        Guid broadcasterId,
        int number,
        CancellationToken ct = default
    )
    {
        Quote? quote = await _db.Quotes.FirstOrDefaultAsync(
            q => q.BroadcasterId == broadcasterId && q.Number == number,
            ct
        );

        if (quote is null)
            return Errors.NotFound<QuoteDto>("Quote", $"#{number}");

        // Soft-delete via the SoftDeleteInterceptor; the row (and its number) is retained so the number is
        // never reused (D1).
        _db.Quotes.Remove(quote);
        await _db.SaveChangesAsync(ct);
        await _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "quotes",
                EntityId = quote.Id.ToString(),
                Action = "deleted",
            },
            ct
        );

        return Result.Success();
    }

    /// <summary>
    /// Best-effort attribution (owner punch list 2026-09-08 §3): matches <paramref name="displayName"/>
    /// case-insensitively against a known chatter of THIS channel (username or display name), never a
    /// same-named user from an unrelated channel. Ambiguous (matches &gt; 1) or unresolved → null; a quote is
    /// never mis-attributed to a guess.
    /// </summary>
    private async Task<Guid?> ResolveQuotedUserIdAsync(
        Guid broadcasterId,
        string? displayName,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return null;

        string term = displayName.Trim().TrimStart('@').ToLowerInvariant();
        IQueryable<ChatMessage> peopleLines = _db.ChatMessages.WrittenByPeople();
        List<Guid> matches = await _db
            .Users.Where(u =>
                (u.UsernameNormalized == term || u.DisplayName.ToLower() == term)
                && u.TwitchUserId != null
                && peopleLines.Any(m =>
                    m.BroadcasterId == broadcasterId && m.UserId == u.TwitchUserId
                )
            )
            .Select(u => u.Id)
            .Take(2)
            .ToListAsync(ct);

        return matches.Count == 1 ? matches[0] : null;
    }

    private static QuoteDto ToDto(Quote q) =>
        new(
            q.Id,
            q.Number,
            q.Text,
            q.QuotedDisplayName,
            q.ContextGame,
            q.QuotedAt,
            q.CreatedAt,
            q.UserId
        );
}
