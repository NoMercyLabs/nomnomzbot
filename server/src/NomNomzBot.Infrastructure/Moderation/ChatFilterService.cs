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
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Moderation.ChatFilters;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Commands;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// CRUD for a channel's custom chat filters (moderation.md J.6). Stores <c>Terms</c> as a JSON string column
/// (<see cref="ChatFilter.TermsJson"/>) so the entity stays provider-agnostic; the enforcement handler and this
/// service both read that same column.
/// </summary>
public sealed class ChatFilterService(IApplicationDbContext db) : IChatFilterService
{
    /// <summary>
    /// Cap on a single regex evaluation — both at save-time validation and at hot-path matching
    /// (<see cref="Moderation.EventHandlers.ChatFilterExecutionHandler"/> uses the same value). 100ms is generous
    /// for any legitimate moderation pattern against a single chat message, while short enough that a catastrophic
    /// backtracking pattern (e.g. <c>(a+)+$</c>) throws <see cref="RegexMatchTimeoutException"/> long before it
    /// could stall the chat pipeline for other channels.
    /// </summary>
    public static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(100);

    public async Task<Result<PagedList<ChatFilterDto>>> ListAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<ChatFilter> query = db
            .ChatFilters.Where(f => f.BroadcasterId == broadcasterId)
            .OrderByDescending(f => f.CreatedAt);

        int total = await query.CountAsync(ct);
        List<ChatFilter> page = await query
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);

        List<ChatFilterDto> items = [.. page.Select(ToDto)];
        return Result.Success(
            new PagedList<ChatFilterDto>(items, pagination.Page, pagination.PageSize, total)
        );
    }

    public async Task<Result<ChatFilterDto>> GetAsync(
        Guid broadcasterId,
        Guid filterId,
        CancellationToken ct = default
    )
    {
        ChatFilter? filter = await db.ChatFilters.FirstOrDefaultAsync(
            f => f.BroadcasterId == broadcasterId && f.Id == filterId,
            ct
        );
        if (filter is null)
            return Result.Failure<ChatFilterDto>("Filter not found.", "NOT_FOUND");

        return Result.Success(ToDto(filter));
    }

    public async Task<Result<ChatFilterDto>> CreateAsync(
        Guid broadcasterId,
        CreateChatFilterRequest request,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return Result.Failure<ChatFilterDto>("A filter needs a name.", "VALIDATION_FAILED");

        Result compileCheck = ValidateRegex(request.FilterType, request.Pattern);
        if (compileCheck.IsFailure)
            return Result.Failure<ChatFilterDto>(
                compileCheck.ErrorMessage!,
                compileCheck.ErrorCode!
            );

        Result linkPolicyCheck = ResolveLinkPolicy(
            request.FilterType,
            request.LinkPolicy,
            request.LinkPolicyJson,
            out string? linkPolicyJson
        );
        if (linkPolicyCheck.IsFailure)
            return Result.Failure<ChatFilterDto>(
                linkPolicyCheck.ErrorMessage!,
                linkPolicyCheck.ErrorCode!
            );

        if (request is { Action: ChatFilterAction.Timeout, TimeoutSeconds: not > 0 })
            return Result.Failure<ChatFilterDto>(
                "A timeout filter needs a positive duration.",
                "VALIDATION_FAILED"
            );

        Result targetCheck = await BindingTargetBinder.ValidateAsync(
            db,
            broadcasterId,
            request.Target,
            ct
        );
        if (targetCheck.IsFailure)
            return targetCheck.ToTyped<ChatFilterDto>();

        ChatFilter filter = new()
        {
            BroadcasterId = broadcasterId,
            FilterType = request.FilterType,
            Name = request.Name,
            Pattern = request.Pattern,
            TermsJson = SerializeTerms(request.Terms),
            LinkPolicyJson = linkPolicyJson,
            Action = request.Action,
            TimeoutSeconds = request.TimeoutSeconds,
            ExemptMinRoleLevel = request.ExemptMinRoleLevel,
            IsEnabled = request.IsEnabled,
            IsCaseSensitive = request.IsCaseSensitive,
        };
        BindingTargetBinder.ApplyTo(filter, request.Target, filter.PipelineId);

        db.ChatFilters.Add(filter);
        await db.SaveChangesAsync(ct);
        return Result.Success(ToDto(filter));
    }

    public async Task<Result<ChatFilterDto>> UpdateAsync(
        Guid broadcasterId,
        Guid filterId,
        UpdateChatFilterRequest request,
        CancellationToken ct = default
    )
    {
        ChatFilter? filter = await db.ChatFilters.FirstOrDefaultAsync(
            f => f.BroadcasterId == broadcasterId && f.Id == filterId,
            ct
        );
        if (filter is null)
            return Result.Failure<ChatFilterDto>("Filter not found.", "NOT_FOUND");

        string? linkPolicyJson = filter.LinkPolicyJson;
        if (request.LinkPolicy is not null || request.LinkPolicyJson is not null)
        {
            Result linkPolicyCheck = ResolveLinkPolicy(
                filter.FilterType,
                request.LinkPolicy,
                request.LinkPolicyJson,
                out linkPolicyJson
            );
            if (linkPolicyCheck.IsFailure)
                return Result.Failure<ChatFilterDto>(
                    linkPolicyCheck.ErrorMessage!,
                    linkPolicyCheck.ErrorCode!
                );
        }

        Result targetCheck = await BindingTargetBinder.ValidateAsync(
            db,
            broadcasterId,
            request.Target,
            ct
        );
        if (targetCheck.IsFailure)
            return targetCheck.ToTyped<ChatFilterDto>();

        if (request.Pattern is not null)
        {
            Result compileCheck = ValidateRegex(filter.FilterType, request.Pattern);
            if (compileCheck.IsFailure)
                return Result.Failure<ChatFilterDto>(
                    compileCheck.ErrorMessage!,
                    compileCheck.ErrorCode!
                );
            filter.Pattern = request.Pattern;
        }

        if (request.Name is not null)
            filter.Name = request.Name;
        if (request.Action is { } action)
            filter.Action = action;
        if (request.Terms is not null)
            filter.TermsJson = SerializeTerms(request.Terms);
        filter.LinkPolicyJson = linkPolicyJson;
        if (request.TimeoutSeconds is not null)
            filter.TimeoutSeconds = request.TimeoutSeconds;
        if (request.ExemptMinRoleLevel is { } exempt)
            filter.ExemptMinRoleLevel = exempt;
        if (request.IsEnabled is { } enabled)
            filter.IsEnabled = enabled;
        if (request.IsCaseSensitive is { } caseSensitive)
            filter.IsCaseSensitive = caseSensitive;
        BindingTargetBinder.ApplyTo(filter, request.Target, filter.PipelineId);

        await db.SaveChangesAsync(ct);
        return Result.Success(ToDto(filter));
    }

    public async Task<Result> DeleteAsync(
        Guid broadcasterId,
        Guid filterId,
        CancellationToken ct = default
    )
    {
        ChatFilter? filter = await db.ChatFilters.FirstOrDefaultAsync(
            f => f.BroadcasterId == broadcasterId && f.Id == filterId,
            ct
        );
        if (filter is null)
            return Result.Failure("Filter not found.", "NOT_FOUND");

        db.ChatFilters.Remove(filter); // soft-deleted by SoftDeleteInterceptor
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    private static Result ValidateRegex(ChatFilterType type, string? pattern)
    {
        if (type != ChatFilterType.Regex)
            return Result.Success();
        if (string.IsNullOrEmpty(pattern))
            return Result.Failure("A regex filter needs a pattern.", "VALIDATION_FAILED");

        string? compileError = TryCompile(pattern);
        return (compileError is null) switch
        {
            true => Result.Success(),
            false => Result.Failure(
                $"The regex pattern does not compile: {compileError}",
                "VALIDATION_FAILED"
            ),
        };
    }

    /// <summary>
    /// Settles the policy a save will store. The typed <paramref name="typed"/> policy wins over the older
    /// <paramref name="json"/> field. A link-policy filter's JSON must parse and name valid domains; it is stored
    /// in its canonical form. Nothing is stored when this fails.
    /// </summary>
    private static Result ResolveLinkPolicy(
        ChatFilterType type,
        LinkPolicy? typed,
        string? json,
        out string? storedJson
    )
    {
        storedJson = json;
        if (typed is not null)
        {
            string? typedError = typed.FindError();
            if (typedError is not null)
                return Result.Failure(typedError, "VALIDATION_FAILED");

            storedJson = typed.ToStoredJson();
            return Result.Success();
        }

        if (type != ChatFilterType.LinkPolicy || string.IsNullOrWhiteSpace(json))
            return Result.Success();

        if (!LinkPolicy.TryParse(json, out LinkPolicy parsed, out string? error))
            return Result.Failure(error!, "VALIDATION_FAILED");

        storedJson = parsed.ToStoredJson();
        return Result.Success();
    }

    /// <summary>
    /// True when the pattern matches the raw message OR, for a case-insensitive pattern only, its readable
    /// form (fullwidth, homoglyph and zero-width disguises folded away; the readable form is lowercased, so a
    /// case-sensitive pattern keeps the raw match). The one regex matcher for live chat and the dashboard test.
    /// </summary>
    internal static bool RegexMatchesMessage(string pattern, RegexOptions options, string message)
    {
        if (Regex.IsMatch(message, pattern, options, MatchTimeout))
            return true;

        if (!options.HasFlag(RegexOptions.IgnoreCase))
            return false;

        string readable = MessageNormalizer.ReadableForm(message);
        return readable != message && Regex.IsMatch(readable, pattern, options, MatchTimeout);
    }

    /// <summary>
    /// True when any term appears in the raw message or in its readable form; a term is also compared
    /// in its own readable form, so a blocklist term typed with lookalike characters still matches. The
    /// readable form is lowercased, so a case-sensitive comparison keeps the raw match only.
    /// </summary>
    internal static bool BlocklistMatchesMessage(
        IEnumerable<string>? terms,
        StringComparison comparison,
        string message
    )
    {
        if (terms is null)
            return false;

        bool ignoreCase =
            comparison
            is StringComparison.OrdinalIgnoreCase
                or StringComparison.CurrentCultureIgnoreCase
                or StringComparison.InvariantCultureIgnoreCase;
        string readableMessage = MessageNormalizer.ReadableForm(message);
        foreach (string term in terms)
        {
            if (string.IsNullOrEmpty(term))
                continue;

            if (message.Contains(term, comparison))
                return true;

            if (!ignoreCase)
                continue;

            string readableTerm = MessageNormalizer.ReadableForm(term);
            if (
                readableMessage.Contains(term, comparison)
                || (readableTerm.Length > 0 && readableMessage.Contains(readableTerm, comparison))
            )
                return true;
        }

        return false;
    }

    /// <summary>
    /// Compiles <paramref name="pattern"/> with the shared <see cref="MatchTimeout"/> and returns the .NET regex
    /// parser's own diagnostic (it names the offending position and reason, e.g. "Not enough )'s") on failure, or
    /// <see langword="null"/> when the pattern is well-formed. Never falls back to treating the pattern as a
    /// literal string — a bad regex is always reported, never silently reinterpreted.
    /// </summary>
    private static string? TryCompile(string pattern)
    {
        try
        {
            _ = new Regex(pattern, RegexOptions.None, MatchTimeout);
            return null;
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>
    /// Dashboard "test this filter" seam (moderation.md J.6): compiles the candidate pattern/terms without
    /// persisting anything and reports whether the sample message would have matched. A regex that fails to
    /// compile comes back as a non-match carrying <see cref="ChatFilterTestResult.CompileError"/> rather than
    /// throwing or silently falling back to literal matching.
    /// </summary>
    public Result<ChatFilterTestResult> TestPattern(TestChatFilterRequest request)
    {
        switch (request.FilterType)
        {
            case ChatFilterType.Regex:
                if (string.IsNullOrEmpty(request.Pattern))
                    return Result.Success(
                        new ChatFilterTestResult(false, "A pattern is required.")
                    );

                string? compileError = TryCompile(request.Pattern);
                if (compileError is not null)
                    return Result.Success(new ChatFilterTestResult(false, compileError));

                RegexOptions options = request.IsCaseSensitive switch
                {
                    true => RegexOptions.None,
                    false => RegexOptions.IgnoreCase,
                };
                try
                {
                    bool isMatch = RegexMatchesMessage(
                        request.Pattern,
                        options,
                        request.SampleMessage
                    );
                    return Result.Success(new ChatFilterTestResult(isMatch, null));
                }
                catch (RegexMatchTimeoutException)
                {
                    return Result.Success(
                        new ChatFilterTestResult(
                            false,
                            $"The pattern did not finish matching within {MatchTimeout.TotalMilliseconds}ms — likely catastrophic backtracking."
                        )
                    );
                }

            case ChatFilterType.Blocklist:
                StringComparison comparison = request.IsCaseSensitive switch
                {
                    true => StringComparison.Ordinal,
                    false => StringComparison.OrdinalIgnoreCase,
                };
                bool blocklistMatch = BlocklistMatchesMessage(
                    request.Terms,
                    comparison,
                    request.SampleMessage
                );
                return Result.Success(new ChatFilterTestResult(blocklistMatch, null));

            case ChatFilterType.LinkPolicy:
                LinkPolicy policy = request.LinkPolicy ?? LinkPolicy.Default;
                string? policyError = policy.FindError();
                if (policyError is not null)
                    return Result.Success(new ChatFilterTestResult(false, policyError));

                return Result.Success(
                    new ChatFilterTestResult(policy.IsTrippedBy(request.SampleMessage), null)
                );

            default:
                return Result.Failure<ChatFilterTestResult>(
                    "Unknown filter type.",
                    "VALIDATION_FAILED"
                );
        }
    }

    private static string? SerializeTerms(List<string>? terms) =>
        terms is { Count: > 0 } ? JsonSerializer.Serialize(terms) : null;

    private static IReadOnlyList<string> DeserializeTerms(string? termsJson)
    {
        if (string.IsNullOrEmpty(termsJson))
            return [];
        try
        {
            return JsonSerializer.Deserialize<List<string>>(termsJson) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static ChatFilterDto ToDto(ChatFilter f) =>
        new(
            f.Id,
            f.FilterType,
            f.Name,
            f.Pattern,
            DeserializeTerms(f.TermsJson),
            f.Action,
            f.TimeoutSeconds,
            f.ExemptMinRoleLevel,
            f.IsEnabled,
            f.IsCaseSensitive,
            f.MatchCount,
            f.CreatedAt,
            f.UpdatedAt,
            (f.FilterType == ChatFilterType.LinkPolicy) switch
            {
                true => LinkPolicy.FromStoredJson(f.LinkPolicyJson),
                false => null,
            }
        )
        {
            Target = f.GetBindingTarget(),
        };
}
