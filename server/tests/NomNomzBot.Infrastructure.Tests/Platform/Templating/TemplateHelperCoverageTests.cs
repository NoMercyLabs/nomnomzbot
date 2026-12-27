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

using System.Text.RegularExpressions;
using FluentAssertions;
using NomNomzBot.Application.Abstractions.Templating;

namespace NomNomzBot.Infrastructure.Tests.Platform.Templating;

/// <summary>
/// S042's drift guard: <see cref="TemplateHelperRegistry"/> must never diverge from what
/// <c>TemplateResolver</c> actually resolves. Both sides are enumerated STRUCTURALLY from the real
/// <c>TemplateResolver.cs</c> source text — never a hand-written expectation list — so a helper that
/// becomes resolvable without being registered, or registered without being resolvable, fails here by
/// name.
///
/// Extraction targets the exact code shapes the resolver uses to read/write its variable bag
/// (<c>vars.TryAdd("key"</c>, <c>vars["key"]</c>, <c>vars.GetValueOrDefault("key"</c>,
/// <c>NeedsAny(needed, "key", ...)</c>, <c>needed.Contains("key"</c>) — every literal placeholder key
/// the resolver touches is written in one of these forms. Class/method names never match because they
/// start uppercase; a lowercase-first-letter filter removes them without a hand-picked denylist for
/// that class of noise. What remains after that filter is either a real placeholder key/prefix stem or
/// one of a small, explicitly justified set of non-key string VALUES the resolver happens to assign
/// (booleans, fallback words) — <see cref="NonKeyValueLiterals"/> documents exactly why each is there.
/// </summary>
public sealed partial class TemplateHelperCoverageTests
{
    // Fallback/constant VALUES the resolver assigns into its variable bag or compares against — never
    // placeholder KEYS — that happen to share the same lowercase-identifier shape as a real key.
    private static readonly HashSet<string> NonKeyValueLiterals = new(StringComparer.Ordinal)
    {
        "a",
        "b",
        "c", // {random.pick.a.b.c} doc-comment example values
        "are",
        "were",
        "was",
        "is", // grammar tense fallback/comparison values
        "true",
        "false", // {stream.isLive} value strings
        "live",
        "offline", // {status} value strings
        "person",
        "they",
        "them",
        "their", // universal pronoun-fallback VALUES (not keys)
        "unknown",
        "someone", // fallback display VALUES
        "twitch_bot", // bot-name fallback source tag, not a placeholder
        "s", // grapheme/pluralization filler, not a placeholder
        "www.", // link prefix {target.lastmessage.full} skips, like the old !mock
        "pasttense",
        "user.pasttense",
        "target.pasttense", // internal tense-fallback lookup key,
        // never a placeholder a streamer types directly ({presentTense}/{tense} are — both registered)
    };

    // Internal routing stems the resolver uses to detect a SIDE (user vs target vs viewer) before
    // dispatching to the concrete keys already covered by literal registry entries below — not
    // themselves placeholders a streamer would type.
    private static readonly HashSet<string> InternalRoutingStems = new(StringComparer.Ordinal)
    {
        "user.",
        "target.",
        "viewer.",
    };

    // Supplied by the CALLER's seedVariables (PipelineEngine / EventResponseExecutor / command
    // dispatch) and never assigned inside TemplateResolver.cs itself — resolved purely by the generic
    // "already in the merged vars dict" substitution pass, so they never appear as a literal
    // TryAdd/GetValueOrDefault/NeedsAny call site there.
    private static readonly HashSet<string> SeedPassthroughOnly = new(StringComparer.Ordinal)
    {
        "args.",
        "args",
        "user",
        "user.id",
        "user.name",
        "user.provider",
        "target",
        "provider", // set by the provider-scoped event handlers (S022b) into EventResponseExecutor's
        // seed variables (e.g. NewSubscriptionEventHandler) — never assigned inside TemplateResolver.cs
        "broadcaster",
        "channel.name",
        "channel.title",
        "channel.game",
        "channel.platform",
        "channel.url",
        "stream.url",
        "channel.login",
        "channel.avatar",
        "stream.thumbnail",
        "title",
        "game",
        "raw.message", // Discord-only seed aliases — supplied by DiscordGoLiveNotificationHandler /
        // SendDiscordNotificationAction, never assigned inside TemplateResolver.cs
        "ad.duration",
        "ad.when", // supplied by AdScheduleWarner for channel.ad_break.upcoming, same seed-passthrough shape
        "ad.seconds",
        "clip.title", // supplied by ClipDetector for channel.clip.created, same seed-passthrough shape
        "clip.creator",
        "clip.url",
        "ad.automatic", // supplied by AdBreakBeganAlertHandler.BuildVariables, never assigned inside
        // TemplateResolver.cs
        // Supplied directly by each EventSub/webhook-ingest handler's BuildVariables — the same
        // seed-passthrough shape as ad.duration/ad.automatic above, never assigned inside
        // TemplateResolver.cs. See TemplateHelperRegistry's EventSourceOnlyContexts doc comment for
        // the full handler list this covers.
        "followed_at",
        "voice.word", // supplied by VoiceTriggerPipelineTriggerSource, same seed-passthrough shape
        "voice.count",
        "voice.sticker",
        "poll.title", // supplied by PollEndedHandler.BuildVariables, same seed-passthrough shape
        "poll.status",
        "poll.winner",
        "poll.winner.votes",
        "poll.winner.percentage",
        "poll.outcome",
        "poll.results",
        "poll.id",
        "poll.duration",
        "poll.choices",
        "prediction.id",
        "prediction.title",
        "prediction.window",
        "prediction.outcomes",
        "prediction.total_points",
        "prediction.status",
        "prediction.winner",
        "prediction.winner.points",
        "prediction.winner.users",
        "hype_train.id",
        "hype_train.level",
        "hype_train.total",
        "hype_train.goal",
        "tier",
        "months",
        "streak",
        "message",
        "also_said", // supplied by ResubscriptionEventHandler.BuildVariables, never assigned inside
        // TemplateResolver.cs
        "count",
        "anonymous",
        "gifter", // supplied by GiftSubscriptionReceivedEventHandler.BuildVariables
        "gifter.id",
        "bits",
        "amount", // both supplied by CheerEventHandler.BuildVariables
        "currency",
        "viewers",
        "reward",
        "reward.id",
        "redemption.id",
        "cost",
        "input",
        "moderator",
        "reason",
        "duration",
        "viewer.name",
        "engagement.daysSinceLastSeen",
        "engagement.streak",
        "engagement.months",
        "engagement.years", // both supplied by ModiversaryTriggerSource.BuildVariables
        "supporter.name",
        "supporter.kind",
        "supporter.amount",
        "supporter.currency",
        "supporter.tier",
        "supporter.quantity",
        "supporter.message",
        // "broadcaster"/"title"/"game" (listed above as Discord-only seed aliases) are ALSO seeded by
        // ChannelOnlineHandler/ChannelOfflineHandler now (stream.online/.offline) — same passthrough
        // shape, no separate entry needed since HashSet<string> membership doesn't distinguish source.
        "obs.event.", // ObsEventTriggerSource.BuildVariables — dynamic per-event-type field prefix
        "vts.event.", // VtsEventTriggerSource.BuildVariables — dynamic per-event-type field prefix
        "event.", // OutboundWebhookFanoutHandler.BuildVariables — the fields of the event a webhook sends
        "playlist_id",
        "music.favorite.track",
        "music.favorite.artist",
        "music.favorite.count",
        "music.favorite.outcome", // seeded by SongRequestFavoriteAction for its own pipeline's later steps
        "catalog.item.id",
        "catalog.item.name",
        "catalog.item.cost",
        "catalog.purchase.id", // seeded by CatalogService.RunDirectTargetAsync for the bought item's pipeline
        "track_name", // PlaylistAddAction (!banger) seed aliases — S-OWN17, never assigned inside
        // TemplateResolver.cs
    };

    // Resolved via a colon-containing literal (verb:.../user.verb:.../target.verb:...) or a dedicated
    // pre-pass regex (list.pick./custom./transform.) that this test's [a-zA-Z0-9_.]-only extractor
    // cannot capture — verified directly against TemplateResolver.cs by file/line in the comment on each
    // usage, not by the structural scan.
    private static readonly HashSet<string> ColonOrPrePassOnly = new(StringComparer.Ordinal)
    {
        "verb:", // ResolveVerbAgreement: key.StartsWith("verb:", ...)
        "user.verb:", // ResolveVerbAgreement: key.StartsWith("user.verb:", ...)
        "target.verb:", // ResolveVerbAgreement: key.StartsWith("target.verb:", ...)
        "list.pick.", // ExpandListPicksAsync pre-pass: template.Contains("{list.pick.", ...) + its own regex
        "custom.", // ExpandCustomDataAsync pre-pass: template.Contains("{custom.", ...) + its own regex
        "transform.", // ApplyTransforms: its own TransformPattern regex, run after main substitution
        "date:", // DateExpressionRenderer.ExpandAll: its own {date:…} regex, run before ApplyTransforms
    };

    [GeneratedRegex(@"vars\.TryAdd\(""([a-zA-Z][a-zA-Z0-9_.]*)""")]
    private static partial Regex TryAddPattern();

    [GeneratedRegex(@"vars\[""([a-zA-Z][a-zA-Z0-9_.]*)""\]")]
    private static partial Regex IndexerPattern();

    [GeneratedRegex(@"vars\.GetValueOrDefault\(""([a-zA-Z][a-zA-Z0-9_.]*)""")]
    private static partial Regex GetValueOrDefaultPattern();

    [GeneratedRegex(@"NeedsAny\(\s*needed,([^)]*)\)")]
    private static partial Regex NeedsAnyCallPattern();

    [GeneratedRegex(@"needed\.Contains\(""([a-zA-Z][a-zA-Z0-9_.]*)""")]
    private static partial Regex NeededContainsPattern();

    // Prefix families dispatched via a StartsWith predicate inside a `needed.Where(n => ...)` /
    // `needed.Any(n => ...)` lambda (count.*, viewer.data.*, custom.*, random.number.*, ...) rather than
    // a plain literal comparison.
    [GeneratedRegex(@"StartsWith\(""([a-zA-Z][a-zA-Z0-9_.]*)""")]
    private static partial Regex StartsWithPattern();

    // Single-key equality checks against a lambda-bound key variable (e.g. random.user).
    [GeneratedRegex(@"key\.Equals\(""([a-zA-Z][a-zA-Z0-9_.]*)""")]
    private static partial Regex KeyEqualsPattern();

    [GeneratedRegex(@"""([a-zA-Z][a-zA-Z0-9_.]*)""")]
    private static partial Regex QuotedLiteralPattern();

    [GeneratedRegex(@"PronounGrammarSuffixes\s*=\s*\[(.*?)\];", RegexOptions.Singleline)]
    private static partial Regex PronounGrammarSuffixesArrayPattern();

    [Fact]
    public void Every_helper_the_resolver_can_resolve_is_registered_for_at_least_one_context()
    {
        HashSet<string> resolverLiterals = ExtractResolverLiterals();

        List<string> unregistered =
        [
            .. resolverLiterals.Where(literal =>
                !TemplateHelperRegistry.All.Any(entry => EntryCoversLiteral(entry, literal))
            ),
        ];

        unregistered
            .Should()
            .BeEmpty(
                "TemplateResolver.cs resolves these keys/prefixes but TemplateHelperRegistry has no "
                    + $"matching entry: {string.Join(", ", unregistered)}"
            );
    }

    [Fact]
    public void Every_registered_helper_is_actually_resolvable_by_the_resolver()
    {
        HashSet<string> resolverLiterals = ExtractResolverLiterals();

        List<string> unresolvable =
        [
            .. TemplateHelperRegistry
                .All.Where(entry => !SeedPassthroughOnly.Contains(entry.Prefix ?? entry.Key))
                .Where(entry => !ColonOrPrePassOnly.Contains(entry.Prefix ?? entry.Key))
                .Where(entry =>
                    !resolverLiterals.Any(literal => EntryCoversLiteral(entry, literal))
                )
                .Select(entry => entry.Key),
        ];

        unresolvable
            .Should()
            .BeEmpty(
                "TemplateHelperRegistry registers these keys but TemplateResolver.cs never resolves "
                    + $"them (and they are not documented seed-passthrough): {string.Join(", ", unresolvable)}"
            );
    }

    private static bool EntryCoversLiteral(TemplateHelperEntry entry, string literal)
    {
        if (entry.Prefix is not null)
            return string.Equals(entry.Prefix, literal, StringComparison.Ordinal)
                || literal.StartsWith(entry.Prefix, StringComparison.Ordinal)
                || entry.Prefix.StartsWith(literal, StringComparison.Ordinal);

        return string.Equals(entry.Key, literal, StringComparison.OrdinalIgnoreCase);
    }

    private static HashSet<string> ExtractResolverLiterals()
    {
        string source = string.Concat(
            ResolverSourceRelativePaths.Select(relative =>
                File.ReadAllText(ResolveSourcePath(relative))
            )
        );
        HashSet<string> literals = new(StringComparer.Ordinal);

        foreach (Match m in TryAddPattern().Matches(source))
            literals.Add(m.Groups[1].Value);
        foreach (Match m in IndexerPattern().Matches(source))
            literals.Add(m.Groups[1].Value);
        foreach (Match m in GetValueOrDefaultPattern().Matches(source))
            literals.Add(m.Groups[1].Value);
        foreach (Match m in NeededContainsPattern().Matches(source))
            literals.Add(m.Groups[1].Value);
        foreach (Match m in StartsWithPattern().Matches(source))
            literals.Add(m.Groups[1].Value);
        foreach (Match m in KeyEqualsPattern().Matches(source))
            literals.Add(m.Groups[1].Value);
        foreach (Match call in NeedsAnyCallPattern().Matches(source))
        foreach (Match arg in QuotedLiteralPattern().Matches(call.Groups[1].Value))
            literals.Add(arg.Groups[1].Value);

        // The pronoun-grammar suffixes (subject/object/possessive/presentTense/genderedTerm) and the
        // live/offline tense key are built by string INTERPOLATION ($"{side}{suffix}", $"{side}tense")
        // off the PronounGrammarSuffixes array and the bare/user./target. sides — not something a plain
        // literal regex can match — but the array itself is real, non-hand-typed source content: pull
        // its entries structurally and expand the three known sides (bare, user., target.) the same way
        // ApplyPronounGrammarBareAndFallback/ResolveVerbAgreement do.
        Match suffixArray = PronounGrammarSuffixesArrayPattern().Match(source);
        if (suffixArray.Success)
        {
            foreach (Match m in QuotedLiteralPattern().Matches(suffixArray.Groups[1].Value))
            {
                string suffix = m.Groups[1].Value;
                literals.Add(suffix);
                literals.Add($"user.{suffix}");
                literals.Add($"target.{suffix}");
            }
        }
        literals.Add("tense");
        literals.Add("user.tense");
        literals.Add("target.tense");

        literals.ExceptWith(NonKeyValueLiterals);
        literals.ExceptWith(InternalRoutingStems);

        return literals;
    }

    // The thin resolver dispatches; the as-built helper keys live in LegacyTemplateHelpers. Both are scanned.
    private static readonly string[] ResolverSourceRelativePaths =
    [
        "server/src/NomNomzBot.Infrastructure/Platform/Templating/TemplateResolver.cs",
        "server/src/NomNomzBot.Infrastructure/Platform/Templating/Helpers/Legacy/LegacyTemplateHelpers.cs",
    ];

    private static string ResolveSourcePath(string relative)
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException(
            $"Could not locate '{relative}' above '{AppContext.BaseDirectory}'."
        );
    }
}
