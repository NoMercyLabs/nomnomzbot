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

using System.Globalization;
using System.Text;

namespace NomNomzBot.Domain.Moderation.SpamDefense;

/// <summary>
/// L0 of the spam-defense stack (spam-defense.md §L0) — the foundation every layer above consumes, so
/// they all get evasion resistance for free.
///
/// <para>The problem it solves: a blocklist entry for <c>viewers</c> does not match <c>VI EWERS</c>,
/// <c>vie̟wers</c>, <c>ѵiewers</c>, <c>ｖｉｅｗｅｒｓ</c> or <c>v13w3r5</c>, and each evasion is cheap for the
/// attacker while each blocklist line is expensive for the operator. Normalizing BEFORE matching collapses
/// all of them onto one skeleton, so a single corpus entry covers every future respacing of a phrase.</para>
///
/// <para>Pure and deterministic — no clock, no I/O, no state. That is what lets the corpus tests pin exact
/// skeletons and lets every layer above be tested without a database.</para>
///
/// <para><b>It never mutates the message shown in chat.</b> It exists only to decide.</para>
/// </summary>
public static class MessageNormalizer
{
    /// <summary>
    /// Confusables folded to their Latin skeleton. This is a CURATED subset of UTS #39
    /// <c>confusables.txt</c>, not the whole table: NFKD (step 1) already folds fullwidth,
    /// math-alphanumeric and compatibility forms, which leaves the cross-script homoglyphs that actually
    /// appear in chat spam — Cyrillic and Greek letters wearing Latin faces. Adding a row here is the
    /// extension point; vendoring the full table would be the alternative if the corpus ever needs it.
    /// </summary>
    private static readonly Dictionary<char, char> Confusables = new()
    {
        // ─ Cyrillic → Latin ─
        ['а'] = 'a', // а
        ['е'] = 'e', // е
        ['о'] = 'o', // о
        ['р'] = 'p', // р
        ['с'] = 'c', // с
        ['у'] = 'y', // у
        ['х'] = 'x', // х
        ['ѕ'] = 's', // ѕ
        ['і'] = 'i', // і
        ['ј'] = 'j', // ј
        ['һ'] = 'h', // һ
        ['ѵ'] = 'v', // ѵ izhitsa — caught by the corpus test, absent from the first draft
        ['ԁ'] = 'd', // ԁ
        ['ɡ'] = 'g', // ɡ Latin script-g
        ['ӏ'] = 'l', // ӏ palochka
        ['ԛ'] = 'q', // ԛ
        ['ԝ'] = 'w', // ԝ
        ['ż'] = 'z', // ż (survives NFKD as z + mark, but the precomposed form appears in lists)
        ['в'] = 'b', // в
        ['к'] = 'k', // к
        ['м'] = 'm', // м
        ['н'] = 'h', // н
        ['т'] = 't', // т
        ['А'] = 'a', // А
        ['В'] = 'b', // В
        ['Е'] = 'e', // Е
        ['К'] = 'k', // К
        ['М'] = 'm', // М
        ['Н'] = 'h', // Н
        ['О'] = 'o', // О
        ['Р'] = 'p', // Р
        ['С'] = 'c', // С
        ['Т'] = 't', // Т
        ['Х'] = 'x', // Х
        ['Ѕ'] = 's', // Ѕ
        ['І'] = 'i', // І
        ['Ј'] = 'j', // Ј
        // ─ Stroked / barred Latin (Windows Win+. → Symbols → Latin) ─
        // NFKD does NOT decompose these: a stroke is part of the letter, not a combining mark. They are
        // two clicks away on the on-screen keyboard, which makes them the cheapest disguise available.
        ['ø'] = 'o',
        ['Ø'] = 'o',
        ['đ'] = 'd',
        ['Đ'] = 'd',
        ['ð'] = 'd',
        ['ł'] = 'l',
        ['Ł'] = 'l',
        ['ħ'] = 'h',
        ['Ħ'] = 'h',
        ['ŧ'] = 't',
        ['Ŧ'] = 't',
        ['ɨ'] = 'i',
        ['Ɨ'] = 'i',
        ['ƶ'] = 'z',
        ['Ƶ'] = 'z',
        ['ɓ'] = 'b',
        ['ǥ'] = 'g',
        ['ɇ'] = 'e',
        ['ɏ'] = 'y',
        ['ꝑ'] = 'p',
        ['ı'] = 'i', // dotless i
        ['ȷ'] = 'j', // dotless j
        ['ſ'] = 's', // long s
        ['þ'] = 'p',
        ['Þ'] = 'p',
        ['ß'] = 'b',
        ['æ'] = 'a',
        ['Æ'] = 'a',
        ['œ'] = 'o',
        ['Œ'] = 'o',
        // ─ Canadian syllabics used as Latin capitals by "fancy text" generators ─
        ['ᗩ'] = 'a',
        ['ᗷ'] = 'b',
        ['ᑕ'] = 'c',
        ['ᗪ'] = 'd',
        ['ᗴ'] = 'e',
        ['ᖴ'] = 'f',
        ['ᕼ'] = 'h',
        ['ᒍ'] = 'j',
        ['ᒪ'] = 'l',
        ['ᗰ'] = 'm',
        ['ᑎ'] = 'n',
        ['ᑭ'] = 'p',
        ['ᑫ'] = 'q',
        ['ᖇ'] = 'r',
        ['ᔕ'] = 's',
        ['ᑌ'] = 'u',
        ['ᐯ'] = 'v',
        ['ᗯ'] = 'w',
        ['᙭'] = 'x',
        // ─ Small capitals (IPA / phonetic block) ─ NFKD leaves them alone.
        ['ᴀ'] = 'a',
        ['ʙ'] = 'b',
        ['ᴄ'] = 'c',
        ['ᴅ'] = 'd',
        ['ᴇ'] = 'e',
        ['ꜰ'] = 'f',
        ['ɢ'] = 'g',
        ['ʜ'] = 'h',
        ['ɪ'] = 'i',
        ['ᴊ'] = 'j',
        ['ᴋ'] = 'k',
        ['ʟ'] = 'l',
        ['ᴍ'] = 'm',
        ['ɴ'] = 'n',
        ['ᴏ'] = 'o',
        ['ᴘ'] = 'p',
        ['ʀ'] = 'r',
        ['ꜱ'] = 's',
        ['ᴛ'] = 't',
        ['ᴜ'] = 'u',
        ['ᴠ'] = 'v',
        ['ᴡ'] = 'w',
        ['ʏ'] = 'y',
        ['ᴢ'] = 'z',
        // ─ Currency (Win+. → Symbols → Currency) ─ each one wears a letter's face.
        ['¢'] = 'c',
        ['£'] = 'l',
        ['¥'] = 'y',
        ['₩'] = 'w',
        ['₽'] = 'p',
        ['€'] = 'e',
        ['₡'] = 'c',
        ['₺'] = 't',
        ['₴'] = 'e',
        ['ƒ'] = 'f',
        // ─ General symbols reachable from the same panel ─
        ['°'] = 'o',
        ['∅'] = 'o',
        ['✕'] = 'x',
        ['✗'] = 'x',
        ['✘'] = 'x',
        ['×'] = 'x',
        ['∆'] = 'a',
        ['∑'] = 'e',
        ['℮'] = 'e',
        ['№'] = 'n',
        ['Ω'] = 'o',
        ['µ'] = 'u', // micro sign
        ['μ'] = 'u', // Greek mu
        // ─ Greek → Latin ─
        ['ο'] = 'o', // ο
        ['α'] = 'a', // α
        ['ε'] = 'e', // ε
        ['ι'] = 'i', // ι
        ['κ'] = 'k', // κ
        ['ν'] = 'v', // ν
        ['ρ'] = 'p', // ρ
        ['σ'] = 'o', // σ
        ['υ'] = 'u', // υ
        ['χ'] = 'x', // χ
        ['Α'] = 'a', // Α
        ['Β'] = 'b', // Β
        ['Ε'] = 'e', // Ε
        ['Η'] = 'h', // Η
        ['Ι'] = 'i', // Ι
        ['Κ'] = 'k', // Κ
        ['Μ'] = 'm', // Μ
        ['Ν'] = 'n', // Ν
        ['Ο'] = 'o', // Ο
        ['Ρ'] = 'p', // Ρ
        ['Τ'] = 't', // Τ
        ['Υ'] = 'y', // Υ
        ['Χ'] = 'x', // Χ
    };

    /// <summary>Leetspeak digits and symbols to the letters they impersonate (§L0 step 5).</summary>
    private static readonly Dictionary<char, char> Leet = new()
    {
        ['0'] = 'o',
        ['1'] = 'i',
        ['3'] = 'e',
        ['4'] = 'a',
        ['5'] = 's',
        ['7'] = 't',
        ['8'] = 'b',
        ['@'] = 'a',
        ['$'] = 's',
    };

    /// <summary>The shared leetspeak character mapping. Callers decide whether a digit is a letter or a number.</summary>
    public static bool TryFoldLeet(char character, out char letter) =>
        Leet.TryGetValue(character, out letter);

    /// <summary>
    /// Run the full §L0 pipeline. Steps are applied in the spec's order — the order matters: folding
    /// before stripping marks would leave combining marks attached to already-folded characters, and
    /// de-leeting before homoglyph folding would turn a Cyrillic о into an o that the leet map never sees.
    /// </summary>
    public static NormalizedMessage Normalize(string? message)
    {
        string original = message ?? string.Empty;

        // The SD2 signal is judged on what the SENDER actually typed, never on the decomposed form.
        // NFKD manufactures combining marks out of innocent characters — `¯` (U+00AF) decomposes to
        // space + combining macron — so scanning after decomposition reports zalgo in a kaomoji and
        // punishes ordinary chat, the exact SD0 failure. Scan the original; decompose only to match.
        // NFC first: a keyboard that sends `a` + combining tilde for `ã` is ordinary Portuguese, not zalgo.
        // NFC composes every accent that has a letter of its own and leaves only real stacking behind.
        bool cosmeticAbuse = HasCosmeticAbuse(original.Normalize(NormalizationForm.FormC));

        // 1 + 2 + 3. NFKD, then strip the marks and invisibles so they cannot break up a match.
        string visibleText = StripCosmetic(original);

        // 4. Record mixed-script tokens BEFORE folding — after it, the evidence is gone.
        List<string> mixedScriptTokens = FindMixedScriptTokens(visibleText);

        // 4 (cont.) + 5. Fold confusables, lowercase, de-leet.
        StringBuilder folded = new(visibleText.Length);
        foreach (char c in visibleText)
        {
            char mapped = FoldCharacter(c);
            folded.Append(TryFoldLeet(mapped, out char letter) ? letter : mapped);
        }

        // 6. Collapse runs to two, then strip everything that is not a letter or digit.
        string skeleton = BuildSkeleton(folded.ToString());

        return new NormalizedMessage(original, skeleton, cosmeticAbuse, mixedScriptTokens);
    }

    /// <summary>
    /// The message with its disguises folded away but its punctuation and spacing kept: fullwidth,
    /// homoglyph and zero-width tricks are undone (steps 1-4 of the pipeline), nothing else changes.
    ///
    /// <para>This is what a matcher that needs the DOTS and SLASHES uses — a link detector cannot read
    /// <see cref="Normalize"/>'s skeleton, which has no punctuation left, and it must not de-leet either:
    /// a version number like <c>v1.2</c> would become letters. Sharing these steps keeps one definition
    /// of "the same character" across every layer that reads chat.</para>
    /// </summary>
    public static string ReadableForm(string? message)
    {
        string visibleText = StripCosmetic(message ?? string.Empty);
        StringBuilder folded = new(visibleText.Length);
        foreach (char c in visibleText)
            folded.Append(FoldCharacter(c));
        return folded.ToString();
    }

    /// <summary>NFKD, then drop combining marks and invisibles; odd whitespace becomes a plain space.</summary>
    private static string StripCosmetic(string original)
    {
        // 1. NFKD — separates base characters from combining marks and folds fullwidth /
        //    math-alphanumeric / compatibility forms toward ASCII.
        string decomposed = original.Normalize(NormalizationForm.FormKD);

        // 2 + 3. Strip the marks and invisibles themselves so they cannot break up a match.
        StringBuilder visible = new(decomposed.Length);
        foreach (char c in decomposed)
        {
            if (IsCosmeticAbuse(c))
                continue;
            visible.Append(IsCollapsibleWhitespace(c) ? ' ' : c);
        }

        return visible.ToString();
    }

    /// <summary>One character folded to its Latin, lowercase form: confusable table, then derived, then lowercase.</summary>
    private static char FoldCharacter(char c) =>
        Confusables.TryGetValue(c, out char latin) ? latin
        : DeriveLatinSkeleton(c) is char derived ? derived
        : char.ToLowerInvariant(c);

    /// <summary>
    /// Combining marks (zalgo, <c>B̟est</c>) and format/invisible characters — zero-width space, joiners,
    /// BOM, word joiner, bidi overrides, and the U+E0000–E007F tag block. No legitimate chat message
    /// needs any of them.
    /// </summary>
    private static bool IsCosmeticAbuse(char c)
    {
        UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(c);
        if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.Format)
            return true;

        return c switch
        {
            '​' or '‌' or '‍' => true, // ZWSP / ZWNJ / ZWJ
            '﻿' or '⁠' => true, // BOM / word joiner
            '‪' or '‫' or '‬' or '‭' or '‮' => true, // bidi overrides
            >= '\uDB40' and <= '\uDB43' => true, // high surrogates of the U+E0000–E007F tag block
            _ => false,
        };
    }

    /// <summary>
    /// The SD2 signal, judged positionally rather than per character.
    ///
    /// <para>A zero-width joiner between two LETTERS is evasion — there is no reason to write
    /// <c>f​ree</c>. A zero-width joiner between two EMOJI is how emoji are built: the family
    /// <c>👨‍👩</c> and every skin-tone and profession sequence on the Windows
    /// emoji keyboard is a joined sequence, and so is every variation selector. Treating those as an
    /// attack would delete a large share of ordinary chat, so a format character next to an emoji is
    /// not a signal.</para>
    ///
    /// <para>Stripping is still unconditional — the skeleton wants none of these characters either.
    /// Only the SIGNAL is context-aware, because only the signal can hurt somebody.</para>
    /// </summary>
    private static bool HasCosmeticAbuse(string text)
    {
        int markerStart = TrailingRepeatMarkerStart(text);
        for (int i = 0; i < markerStart; i++)
        {
            if (!IsCosmeticAbuse(text[i]))
                continue;

            bool isFormat =
                CharUnicodeInfo.GetUnicodeCategory(text[i]) == UnicodeCategory.Format
                || text[i] is '​' or '‌' or '‍' or '﻿' or '⁠';
            if (
                isFormat
                && (IsEmojiLike(text, EmojiBaseBefore(text, i)) || IsEmojiLike(text, i + 1))
            )
                continue;

            if (IsEmojiVariationSelector(text, i) || IsEmojiTagCharacter(text, i))
                continue;

            if (!isFormat && !MarkSitsOnLetter(text, i))
                continue;

            return true;
        }

        return false;
    }

    /// <summary>
    /// True when the combining mark at <paramref name="index"/> is drawn on a letter or digit. Zalgo hides a
    /// word under marks stacked on its letters; a kaomoji such as <c>( ͡° ͜ʖ ͡°)</c> draws its marks on spaces
    /// and punctuation, which hides nothing.
    /// </summary>
    private static bool MarkSitsOnLetter(string text, int index)
    {
        int baseIndex = index - 1;
        while (
            baseIndex >= 0
            && CharUnicodeInfo.GetUnicodeCategory(text[baseIndex]) == UnicodeCategory.NonSpacingMark
        )
            baseIndex--;

        return baseIndex >= 0 && char.IsLetterOrDigit(text[baseIndex]);
    }

    /// <summary>
    /// Where the invisible repeat marker starts. Chat clients append U+034F or a tag character (U+E0000,
    /// U+E0002 ...) to a message sent twice in a row, after a space; the sender never typed it. Only a run
    /// at the very end of the message counts, so the same characters inside a word stay a signal.
    /// </summary>
    private static int TrailingRepeatMarkerStart(string text)
    {
        int start = text.Length;
        while (start > 0)
        {
            if (text[start - 1] == '͏' || char.IsWhiteSpace(text[start - 1]))
                start--;
            else if (
                start >= 2
                && text[start - 2] == '\uDB40'
                && text[start - 1] is >= '\uDC00' and <= '\uDC7F'
            )
                start -= 2;
            else
                break;
        }

        return start;
    }

    /// <summary>
    /// True for a tag character (U+E0020–E007F, a surrogate pair) inside a tag sequence: a run of tag
    /// characters that starts right after the black flag U+1F3F4, which is how the England, Scotland and
    /// Wales flags are written. A tag character anywhere else is still invisible text.
    /// </summary>
    private static bool IsEmojiTagCharacter(string text, int index)
    {
        if (!IsTagPair(text, index))
            return false;

        int start = index;
        while (start >= 2 && IsTagPair(text, start - 2))
            start -= 2;

        return start >= 2 && text[start - 2] == '\uD83C' && text[start - 1] == '\uDFF4';
    }

    private static bool IsTagPair(string text, int index) =>
        index + 1 < text.Length
        && text[index] == '\uDB40'
        && text[index + 1] is >= '\uDC20' and <= '\uDC7F';

    private static bool IsVariationSelector(char c) => c is '︎' or '️';

    /// <summary>
    /// The index of the character a joiner is attached to, looking through a variation selector:
    /// in <c>🏳️‍🌈</c> the joiner follows U+FE0F, but it joins the flag.
    /// </summary>
    private static int EmojiBaseBefore(string text, int index) =>
        index > 0 && IsVariationSelector(text[index - 1]) ? index - 2 : index - 1;

    /// <summary>
    /// A variation selector (U+FE0E/U+FE0F) picks the emoji or text look of the character before it:
    /// <c>✈️</c>, <c>➡️</c>, <c>❤️</c>, and the keycap <c>1️⃣</c> (digit, selector, U+20E3).
    /// After a letter it is still an invisible character and still a signal.
    /// </summary>
    private static bool IsEmojiVariationSelector(string text, int index)
    {
        if (!IsVariationSelector(text[index]) || index == 0)
            return false;

        char previous = text[index - 1];
        bool isKeycap =
            previous is (>= '0' and <= '9') or '#' or '*'
            && index + 1 < text.Length
            && text[index + 1] == '⃣';
        return isKeycap || IsEmojiLike(text, index - 1);
    }

    /// <summary>
    /// True when the character at <paramref name="index"/> is part of an emoji. Surrogates cover the
    /// astral-plane emoji blocks; <see cref="UnicodeCategory.OtherSymbol"/> covers the BMP ones
    /// (❤, ☀) that the on-screen keyboard also offers.
    /// </summary>
    private static bool IsEmojiLike(string text, int index)
    {
        if (index < 0 || index >= text.Length)
            return false;

        char c = text[index];
        return char.IsSurrogate(c)
            || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.OtherSymbol;
    }

    /// <summary>Any Unicode whitespace that is not a plain space — folded to U+0020 rather than dropped.</summary>
    private static bool IsCollapsibleWhitespace(char c) => c != ' ' && char.IsWhiteSpace(c);

    /// <summary>
    /// Derives a Latin letter from a character's own Unicode decomposition, so accented, circled,
    /// parenthesised, superscript and other compatibility forms fold WITHOUT anyone hand-listing them.
    ///
    /// <para>This exists because a hand-maintained confusable table is the wrong shape for the part of the
    /// problem that Unicode already answers: every <c>é ⓐ ⑴ ᵃ ǽ</c> the on-screen keyboard can produce
    /// decomposes to its base letter, and deriving that is a rule rather than 400 more rows. The
    /// <see cref="Confusables"/> table is then only responsible for what NO algorithm derives —
    /// cross-script homoglyphs (Cyrillic <c>о</c> is a genuinely different letter that merely looks Latin)
    /// and stroked letters (<c>ø đ ł</c> carry no decomposition at all). Those two classes are irreducible
    /// data; everything else is generated here.</para>
    /// </summary>
    private static char? DeriveLatinSkeleton(char c)
    {
        if (c < 128)
            return null; // already ASCII — nothing to derive

        // A lone surrogate half is not a valid string on its own: normalizing one throws
        // ArgumentException. Emoji are surrogate pairs, so without this guard the normalizer crashed on
        // ordinary chat — every message carrying 🎉 — which the corpus test caught immediately. Emoji
        // carry no Latin skeleton anyway; the skeleton builder drops them as non-alphanumeric.
        if (char.IsSurrogate(c))
            return null;

        foreach (char part in c.ToString().Normalize(NormalizationForm.FormKD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(part) is UnicodeCategory.NonSpacingMark)
                continue;
            char lower = char.ToLowerInvariant(part);
            // Only accept a decomposition that lands on a plain ASCII letter; anything else (a second
            // letter of a ligature, punctuation, another script) is left to the table or kept as-is.
            return lower is >= 'a' and <= 'z' ? lower : null;
        }

        return null;
    }

    /// <summary>
    /// A token is mixed-script when it contains letters from two different scripts — the signature of
    /// <c>ѕtream</c> (Cyrillic ѕ + Latin). A token written ENTIRELY in one non-Latin script is ordinary
    /// chat in a lot of channels and is deliberately not reported here.
    /// </summary>
    private static List<string> FindMixedScriptTokens(string text)
    {
        List<string> mixed = [];
        foreach (string token in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            bool latin = false;
            bool nonLatin = false;
            foreach (char c in token)
            {
                if (!char.IsLetter(c))
                    continue;
                if (c < 128 || c == 'ß')
                    latin = true;
                else if (Confusables.ContainsKey(c))
                    nonLatin = true;
            }
            if (latin && nonLatin)
                mixed.Add(token);
        }
        return mixed;
    }

    /// <summary>
    /// Collapse runs of the same character to two (<c>heeeeey</c> → <c>heey</c>), then keep only letters
    /// and digits. Dropping spaces is what makes <c>VI EWERS</c> and <c>viewers</c> the same skeleton, and
    /// it is why one corpus entry covers every future respacing of a phrase.
    /// </summary>
    private static string BuildSkeleton(string folded)
    {
        StringBuilder skeleton = new(folded.Length);
        char previous = '\0';
        int runLength = 0;

        foreach (char c in folded)
        {
            if (!char.IsLetterOrDigit(c))
            {
                previous = '\0';
                runLength = 0;
                continue;
            }

            if (c == previous)
            {
                if (runLength >= 2)
                    continue;
                runLength++;
            }
            else
            {
                previous = c;
                runLength = 1;
            }
            skeleton.Append(c);
        }

        return skeleton.ToString();
    }
}
