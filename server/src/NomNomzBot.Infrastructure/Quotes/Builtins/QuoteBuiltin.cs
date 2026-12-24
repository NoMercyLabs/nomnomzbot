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

using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Quotes.Dtos;
using NomNomzBot.Application.Quotes.Services;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Quotes.Builtins;

/// <summary>
/// <c>!quote</c> — the full chat surface for the quote library (quotes.md §4, D2). Reading is open to
/// everyone; the mutating sub-commands gate on the SAME capability keys the REST surface uses, so chat is a
/// second surface and never a bypass:
/// <list type="bullet">
///   <item><c>!quote</c> → a random quote; <c>!quote &lt;n&gt;</c> → that quote (Everyone). A BARE
///   <c>!quote</c> (no verb, no number) sent as a chat REPLY is instead treated as <c>!quote add</c> with no
///   text — it captures the replied-to message and credits its real author, gated on <c>quotes:write</c> the
///   same as an explicit <c>add</c>; an unpermitted caller degrades to the normal random read rather than
///   seeing an "add quotes" permission error for what looks like a plain read command. A NUMBERED read
///   (<c>!quote &lt;n&gt;</c>) sent as a reply is unambiguous read intent and is never reinterpreted.</item>
///   <item><c>!quote add &lt;text&gt;</c> → a new quote (<c>quotes:write</c>). Used as a REPLY with no text it
///   captures the replied-to message and attributes it to that user — the natural way to quote someone.</item>
///   <item><c>!quote edit|update &lt;n&gt; &lt;text&gt;</c> → re-body a quote, keeping its attribution
///   (<c>quotes:write</c>).</item>
///   <item><c>!quote del|delete|remove &lt;n&gt;</c> → soft-delete a quote (<c>quotes:delete</c>).</item>
/// </list>
/// Always replies (never a silent no-op) and renders through the shared <see cref="QuoteFormatter"/> so the
/// line matches the <c>post_quote</c> pipeline action.
/// </summary>
public sealed class QuoteBuiltin : IBuiltinCommand
{
    private const string WriteCapability = "quotes:write";
    private const string DeleteCapability = "quotes:delete";

    private readonly IQuoteService _quotes;
    private readonly IUserService _users;
    private readonly IRoleResolver _roles;
    private readonly ITtsDispatchService _tts;
    private readonly IBuiltinResponseComposer _composer;

    public QuoteBuiltin(
        IQuoteService quotes,
        IUserService users,
        IRoleResolver roles,
        ITtsDispatchService tts,
        IBuiltinResponseComposer composer
    )
    {
        _quotes = quotes;
        _users = users;
        _roles = roles;
        _tts = tts;
        _composer = composer;
    }

    public string BuiltinKey => "quote";
    public int DefaultCooldownSeconds => 45;

    // Read is Everyone; the mutating sub-commands self-gate on the quotes:write / quotes:delete capability.
    public int DefaultMinPermissionLevel => 0;
    public IReadOnlyList<CommandArgument> Arguments =>
        [
            CommandArgument.Choice(
                "action",
                required: false,
                CommandArgumentOption.Of("add", CommandArgument.Text("quote", required: true)),
                CommandArgumentOption.Of(
                    "edit",
                    CommandArgument.Number("number", required: true),
                    CommandArgument.Text("quote", required: true)
                ),
                CommandArgumentOption.Of("del", CommandArgument.Number("number", required: true))
            ),
        ];

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        (string verb, string rest) = SplitVerb(context.Args);

        // A bare `!quote` (no verb at all — not even a number) sent as a chat REPLY has unambiguous intent:
        // quote the message being replied to, not answer with an unrelated random quote. A NUMBERED read
        // (`!quote <n>`) is never reinterpreted this way — only the fully argument-less form is.
        bool bareWithReplyTarget =
            verb.Length == 0 && !string.IsNullOrWhiteSpace(context.ReplyParentMessageBody);

        return verb switch
        {
            "add" => await AddAsync(context, rest, ct),
            "edit" or "update" => await EditAsync(context, rest, ct),
            "del" or "delete" or "remove" => await DeleteAsync(context, rest, ct),
            _ when bareWithReplyTarget => await AddFromBareReplyOrReadAsync(context, ct),
            // Anything else (empty with no reply, a number, or a stray word) is a read — a number posts
            // that quote, else random.
            _ => await ReadAsync(context, ct),
        };
    }

    /// <summary>
    /// The bare-`!quote`-as-reply case (root cause of S-OBS-11: replying with plain <c>!quote</c> used to fall
    /// straight into <see cref="ReadAsync"/> and answer with an unrelated random quote, ignoring the reply
    /// entirely — never crediting the replied-to author). Gates on the SAME <c>quotes:write</c> capability
    /// <see cref="AddAsync"/> requires, since this silently performs an add; an unpermitted caller degrades to
    /// the ordinary Everyone-level read rather than surfacing an "add quotes" permission error for what reads
    /// in chat as a plain lookup command.
    /// </summary>
    private async Task<Result<string>> AddFromBareReplyOrReadAsync(
        BuiltinCommandContext context,
        CancellationToken ct
    )
    {
        // Reuses the SAME AuthorizeAsync seam AddAsync uses — one authorization mechanism, not a parallel
        // capability check. A denial here is a graceful degrade (silently fall back to the normal read), so
        // the failure's error message is deliberately discarded rather than surfaced.
        Result<Guid> invoker = await AuthorizeAsync(context, WriteCapability, "add quotes", ct);
        return invoker.IsSuccess switch
        {
            true => await AddAsAuthorizedAsync(context, string.Empty, invoker.Value, ct),
            false => await ReadAsync(context, ct),
        };
    }

    /// <summary><c>!quote</c> / <c>!quote &lt;n&gt;</c> — always replies, even when the quote/library is absent.</summary>
    private async Task<Result<string>> ReadAsync(
        BuiltinCommandContext context,
        CancellationToken ct
    )
    {
        int? number = ParseNumber(context.Args);

        Result<QuoteDto> result = (number is null) switch
        {
            true => await _quotes.GetRandomAsync(context.BroadcasterId, ct),
            false => await _quotes.GetAsync(context.BroadcasterId, number.Value, ct),
        };

        if (result.IsSuccess)
        {
            // Best-effort: a disabled channel / no overlay-voice / over-cap TTS gate must never affect the
            // chat reply, which always posts regardless of whether the TTS dispatch succeeded.
            if (context.SpeakWithTts)
            {
                context.HasSpoken = true;
                await SpeakAsync(context, result.Value, ct);
            }

            return await ReplyAsync(
                context,
                BuiltinResponseSlots.Quote.Show,
                "{quote}",
                QuoteVars(result.Value),
                ct
            );
        }

        // A miss is never silence — distinguish "no quotes yet" from "that number doesn't exist".
        return (number is null) switch
        {
            true => await ReplyAsync(
                context,
                BuiltinResponseSlots.Quote.Empty,
                "There are no quotes yet.",
                null,
                ct
            ),
            false => await NotFoundAsync(context, number.Value, ct),
        };
    }

    /// <summary>
    /// Fires the channel's opt-in "speak quotes with TTS" setting (S-OBS-12) through the shared TTS
    /// orchestrator, speaking as the channel/bot voice with the channel's default TTS voice. A failure here
    /// (TTS disabled, no resolvable voice, over cap) is swallowed — the caller already posted the quote to
    /// chat and this is a silent best-effort speak, never a claim that TTS spoke.
    /// </summary>
    private async Task SpeakAsync(
        BuiltinCommandContext context,
        QuoteDto quote,
        CancellationToken ct
    )
    {
        TtsSpeakRequest request = new(
            BroadcasterId: context.BroadcasterId,
            RequestedByUserId: Guid.Empty,
            RequestedByTwitchUserId: string.Empty,
            RequestedByDisplayName: string.Empty,
            Text: QuoteFormatter.FormatSpoken(quote),
            VoiceIdOverride: null,
            BitsAmount: 0,
            CommunityStanding: "everyone",
            SourceMessageId: context.MessageId,
            StreamId: null,
            SpokenNames: quote.QuotedDisplayName is { } author ? [author] : null,
            AlreadyPaid: true
        );

        await _tts.RequestSpeakAsync(request, ct);
    }

    /// <summary>
    /// <c>!quote add &lt;text&gt;</c>. As a reply with no text it captures the replied-to message and attributes
    /// it to that user; otherwise the quote is the text typed after <c>add</c>.
    /// </summary>
    private async Task<Result<string>> AddAsync(
        BuiltinCommandContext context,
        string rest,
        CancellationToken ct
    )
    {
        Result<Guid> invoker = await AuthorizeAsync(context, WriteCapability, "add quotes", ct);
        return invoker.IsFailure switch
        {
            true => await DeniedAsync(
                context,
                invoker,
                BuiltinResponseSlots.Quote.NoAddPermission,
                "You don't have permission to add quotes.",
                ct
            ),
            false => await AddAsAuthorizedAsync(context, rest, invoker.Value, ct),
        };
    }

    /// <summary>
    /// The add itself, once a caller has already cleared <c>quotes:write</c> — split out from
    /// <see cref="AddAsync"/> so the bare-`!quote`-as-reply path (<see cref="AddFromBareReplyOrReadAsync"/>)
    /// can reuse the SAME <see cref="AuthorizeAsync"/> call it already made for its routing decision, instead
    /// of resolving and checking the invoker's capability a second time.
    /// </summary>
    private async Task<Result<string>> AddAsAuthorizedAsync(
        BuiltinCommandContext context,
        string rest,
        Guid invokerId,
        CancellationToken ct
    )
    {
        string? replyBody = context.ReplyParentMessageBody?.Trim();
        bool captureReply = !string.IsNullOrWhiteSpace(replyBody);

        // A reply target is unambiguous — quote it and attribute to its author, ignoring any trailing text.
        string text = captureReply ? replyBody! : rest.Trim();
        string? attribution = captureReply ? context.ReplyParentUserName : null;

        if (string.IsNullOrWhiteSpace(text))
            return await ReplyAsync(
                context,
                BuiltinResponseSlots.Quote.AddUsage,
                "Usage: !quote add <text> — or reply to a message with !quote add.",
                null,
                ct
            );

        Result<QuoteDto> added = await _quotes.AddAsync(
            context.BroadcasterId,
            new(text, attribution, null, null, invokerId),
            ct
        );

        if (added.IsSuccess)
            return await ReplyAsync(
                context,
                BuiltinResponseSlots.Quote.Added,
                "Added {quote}",
                QuoteVars(added.Value),
                ct
            );

        return (added.ErrorCode == "VALIDATION_FAILED") switch
        {
            true => await InvalidTextAsync(context, ct),
            false => await ReplyAsync(
                context,
                BuiltinResponseSlots.Quote.AddFailed,
                "I couldn't add that quote.",
                null,
                ct
            ),
        };
    }

    /// <summary><c>!quote edit|update &lt;n&gt; &lt;text&gt;</c> — re-bodies a quote, keeping its attribution.</summary>
    private async Task<Result<string>> EditAsync(
        BuiltinCommandContext context,
        string rest,
        CancellationToken ct
    )
    {
        Result<Guid> invoker = await AuthorizeAsync(context, WriteCapability, "edit quotes", ct);
        if (invoker.IsFailure)
            return await DeniedAsync(
                context,
                invoker,
                BuiltinResponseSlots.Quote.NoEditPermission,
                "You don't have permission to edit quotes.",
                ct
            );

        (int? number, string text) = SplitNumberAndText(rest);
        if (number is null || string.IsNullOrWhiteSpace(text))
            return await ReplyAsync(
                context,
                BuiltinResponseSlots.Quote.EditUsage,
                "Usage: !quote edit <number> <new text>",
                null,
                ct
            );

        // EditAsync replaces the whole record, so carry the existing attribution forward — a chat edit changes
        // only the wording.
        Result<QuoteDto> existing = await _quotes.GetAsync(context.BroadcasterId, number.Value, ct);
        if (existing.IsFailure)
            return await NotFoundAsync(context, number.Value, ct);

        Result<QuoteDto> edited = await _quotes.EditAsync(
            context.BroadcasterId,
            number.Value,
            new(text.Trim(), existing.Value.QuotedDisplayName, existing.Value.ContextGame),
            ct
        );

        if (edited.IsSuccess)
            return await ReplyAsync(
                context,
                BuiltinResponseSlots.Quote.Updated,
                "Updated {quote}",
                QuoteVars(edited.Value),
                ct
            );

        return (edited.ErrorCode == "VALIDATION_FAILED") switch
        {
            true => await InvalidTextAsync(context, ct),
            false => await ReplyAsync(
                context,
                BuiltinResponseSlots.Quote.EditFailed,
                "I couldn't update that quote.",
                null,
                ct
            ),
        };
    }

    /// <summary><c>!quote del|delete|remove &lt;n&gt;</c> — soft-deletes a quote; its number is never reused.</summary>
    private async Task<Result<string>> DeleteAsync(
        BuiltinCommandContext context,
        string rest,
        CancellationToken ct
    )
    {
        Result<Guid> invoker = await AuthorizeAsync(context, DeleteCapability, "delete quotes", ct);
        if (invoker.IsFailure)
            return await DeniedAsync(
                context,
                invoker,
                BuiltinResponseSlots.Quote.NoDeletePermission,
                "You don't have permission to delete quotes.",
                ct
            );

        (int? number, _) = SplitNumberAndText(rest);
        if (number is null)
            return await ReplyAsync(
                context,
                BuiltinResponseSlots.Quote.DeleteUsage,
                "Usage: !quote del <number>",
                null,
                ct
            );

        Result deleted = await _quotes.DeleteAsync(context.BroadcasterId, number.Value, ct);
        return deleted.IsSuccess switch
        {
            true => await ReplyAsync(
                context,
                BuiltinResponseSlots.Quote.Deleted,
                "Deleted quote #{quote.number}.",
                NumberVars(number.Value),
                ct
            ),
            false => await NotFoundAsync(context, number.Value, ct),
        };
    }

    private async Task<Result<string>> ReplyAsync(
        BuiltinCommandContext context,
        string slot,
        string neutralFallback,
        IReadOnlyDictionary<string, string>? variables,
        CancellationToken ct
    ) =>
        Result.Success(
            await _composer.ComposeAsync(
                context,
                BuiltinResponseSlots.Quote.Key,
                slot,
                neutralFallback,
                variables,
                ct
            )
        );

    private Task<Result<string>> NotFoundAsync(
        BuiltinCommandContext context,
        int number,
        CancellationToken ct
    ) =>
        ReplyAsync(
            context,
            BuiltinResponseSlots.Quote.NotFound,
            "I couldn't find quote #{quote.number}.",
            NumberVars(number),
            ct
        );

    private Task<Result<string>> InvalidTextAsync(
        BuiltinCommandContext context,
        CancellationToken ct
    ) =>
        ReplyAsync(
            context,
            BuiltinResponseSlots.Quote.InvalidText,
            "A quote needs text, and it can be at most 500 characters.",
            null,
            ct
        );

    /// <summary>
    /// The reply for a failed <see cref="AuthorizeAsync"/>: "account unresolved" for the NOT_FOUND code, else the
    /// capability's own refusal slot. The service-side message stays for logs; chat gets the slot's wording.
    /// </summary>
    private Task<Result<string>> DeniedAsync(
        BuiltinCommandContext context,
        Result<Guid> failure,
        string forbiddenSlot,
        string forbiddenFallback,
        CancellationToken ct
    ) =>
        (failure.ErrorCode == "NOT_FOUND") switch
        {
            true => ReplyAsync(
                context,
                BuiltinResponseSlots.Quote.AccountUnresolved,
                "Your account could not be resolved — try again.",
                null,
                ct
            ),
            false => ReplyAsync(context.AsRefused(), forbiddenSlot, forbiddenFallback, null, ct),
        };

    private static Dictionary<string, string> QuoteVars(QuoteDto quote) =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["quote"] = QuoteFormatter.Format(quote),
            ["quote.number"] = quote.Number.ToString(),
        };

    private static Dictionary<string, string> NumberVars(int number) =>
        new(StringComparer.OrdinalIgnoreCase) { ["quote.number"] = number.ToString() };

    /// <summary>
    /// Resolves the invoking chatter to their internal user id (the get-or-create viewer seam) and requires
    /// the given capability. Fails closed with a friendly, role-name-free message — the streamer may have
    /// lowered the floor, so it never claims a specific role.
    /// </summary>
    private async Task<Result<Guid>> AuthorizeAsync(
        BuiltinCommandContext context,
        string capability,
        string verb,
        CancellationToken ct
    )
    {
        Result<UserDto> invoker = await _users.GetOrCreateTriggeringUserAsync(context, ct);
        if (invoker.IsFailure || !Guid.TryParse(invoker.Value.Id, out Guid invokerId))
            return Result.Failure<Guid>(
                "Your account could not be resolved — try again.",
                "NOT_FOUND"
            );

        Result<bool> allowed = await _roles.HasCapabilityAsync(
            invokerId,
            context.BroadcasterId,
            capability,
            ct
        );
        return (allowed is { IsSuccess: true, Value: true }) switch
        {
            true => Result.Success(invokerId),
            false => Result.Failure<Guid>($"You don't have permission to {verb}.", "FORBIDDEN"),
        };
    }

    /// <summary>Splits args into a lowercase leading verb and the trimmed remainder.</summary>
    private static (string Verb, string Remainder) SplitVerb(string args)
    {
        string trimmed = args.Trim();
        int space = trimmed.IndexOf(' ');
        return (space < 0) switch
        {
            true => (trimmed.ToLowerInvariant(), string.Empty),
            false => (trimmed[..space].ToLowerInvariant(), trimmed[(space + 1)..].Trim()),
        };
    }

    /// <summary>The first whitespace-delimited token of <paramref name="args"/> as a quote number, or null.</summary>
    private static int? ParseNumber(string args)
    {
        string first =
            args.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        return TryParseLeadingNumber(first);
    }

    /// <summary>Splits "&lt;number&gt; &lt;text…&gt;" into the leading number (or null) and the trailing text.</summary>
    private static (int? Number, string Text) SplitNumberAndText(string rest)
    {
        string trimmed = rest.Trim();
        int space = trimmed.IndexOf(' ');
        string head = space < 0 ? trimmed : trimmed[..space];
        string tail = space < 0 ? string.Empty : trimmed[(space + 1)..].Trim();
        return (TryParseLeadingNumber(head), tail);
    }

    /// <summary>
    /// Parses the leading run of ASCII digits in <paramref name="token"/> as a quote number, ignoring anything
    /// trailing them. A strict <c>int.TryParse</c> on the whole token fails silently the moment real chat noise
    /// rides along with it — Twitch's invisible anti-duplicate character some clients append, or a stray
    /// trailing punctuation mark — and a failed parse here reads as "no number" and falls through to a RANDOM
    /// quote instead of the one the viewer asked for, which is exactly the "!quote &lt;n&gt; returns the wrong
    /// quote" symptom: it never errors, it just silently answers a different question.
    /// </summary>
    private static int? TryParseLeadingNumber(string token)
    {
        int digitCount = 0;
        while (digitCount < token.Length && char.IsAsciiDigit(token[digitCount]))
            digitCount++;

        return digitCount > 0 && int.TryParse(token[..digitCount], out int number) ? number : null;
    }
}
