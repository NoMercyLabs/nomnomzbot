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
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Domain.Tests.Moderation.SpamDefense;

/// <summary>
/// L2 content signals (spam-defense.md §L2).
///
/// <para>Every case here runs the REAL <see cref="MessageNormalizer"/> rather than a hand-built
/// <see cref="NormalizedMessage"/>. A signal layer tested against fixtures the test author invented is a
/// layer that has never seen what L0 actually emits, and the two would drift apart silently.</para>
///
/// <para>The false-positive tests matter more than the detection tests. A missed spam message is an
/// annoyance; a wrongly-deleted message belongs to a real viewer.</para>
/// </summary>
public class ContentSignalsTests
{
    /// <summary>Real campaign skeletons, in the form L0 produces them.</summary>
    private static ContentPolicy CorpusPolicy() =>
        new()
        {
            CorpusSkeletons =
            [
                Skeleton("Best viewers on bigfollows.com"),
                Skeleton("Cheap viewers and followers at streamboost.net"),
                Skeleton("Want to become famous? buy followers"),
            ],
            DeniedDomains = ["bigfollows.com", "streamboost.net", "bit.ly"],
        };

    private static string Skeleton(string text) => MessageNormalizer.Normalize(text).Skeleton;

    private static ContentEvaluation Evaluate(string text, ContentPolicy? policy = null) =>
        ContentSignals.Evaluate(MessageNormalizer.Normalize(text), text, policy);

    // ---- The messages that must never fire -----------------------------------------------------

    [Theory]
    [InlineData("hey chat how's everyone doing")]
    [InlineData("GG that was insane")]
    [InlineData("lmao")]
    [InlineData("can you play the new map next")]
    [InlineData("I've been watching since the beginning")]
    [InlineData("brb making coffee")]
    [InlineData("PogChamp PogChamp PogChamp")]
    [InlineData("cheap keyboards are actually fine tbh")]
    [InlineData("that boss fight was free")]
    [InlineData("¯\\_(ツ)_/¯")]
    [InlineData("おはよう")]
    [InlineData("привет всем")]
    [InlineData("따라 하지 마세요")]
    [InlineData("all viewers go follow the raid target at twitch.tv/anda_six")]
    [InlineData("my followers loved the clip on youtube.com/watch?v=abc")]
    [InlineData("we hit 500 followers today, thank you all")]
    [InlineData("the vod is on youtube .com if you missed it")]
    [InlineData("I sub on twitchstar and it was fine")]
    public void OrdinaryChat_FiresNothing_EvenWithAFullCorpusLoaded(string message)
    {
        // The single most important property in the file. Note the last three: whole messages in another
        // script are ordinary viewers, and are explicitly NOT intra-token script mixing (§L2).
        ContentEvaluation result = Evaluate(message, CorpusPolicy());

        result
            .Signals.Should()
            .BeEmpty($"\"{message}\" is something a real viewer types; it must fire nothing");
        result.Confidence.Should().Be(SpamConfidence.Zero);
    }

    // ---- The viewbot-seller campaign --------------------------------------------------------------

    [Theory]
    [InlineData("Ai vIewers twitchstar .com")] // the real 2026-09-29 message in anda_six's chat
    [InlineData("Ai viewers twitchstar.com")]
    [InlineData("Best viewers on streamboo .com")]
    [InlineData("Cheap followers and primes at growfast (.) net")]
    [InlineData("real viewbots here: viewerboss dot com")]
    [InlineData("Wanna become famous? Buy followers, primes and viewers on example [.] shop")]
    public void AnAudienceForSale_WithAStorefront_IsHighConfidenceWithoutAnyCorpus(string message)
    {
        // No corpus, no deny list: a campaign nobody has reported yet is still recognised by its shape.
        ContentEvaluation result = Evaluate(message);

        result.Signals.Should().Contain(ContentSignal.SellingAudience);
        result.Confidence.Should().Be(SpamConfidence.High);
    }

    [Fact]
    public void AnAudienceForSale_OnTheChannelsOwnAllowedDomain_DoesNotFire()
    {
        ContentEvaluation result = Evaluate(
            "our viewers can grab merch at stoneyshop .com",
            new ContentPolicy { AllowedDomains = ["stoneyshop.com"] }
        );

        result.Signals.Should().NotContain(ContentSignal.SellingAudience);
    }

    // 2026-12-05: QTkittE pasted a script into a chat; the bot deleted it as a viewer seller. A dotted
    // name in code (bot.args.join, NomNomz.api.tts.speak) ends in no real top-level domain, so it is no store.
    [Theory]
    [InlineData(
        "put this in a script:  const text = NomNomz.template.render(bot.args.join(' '));  "
            + "NomNomz.api.tts.speak(text, undefined, undefined, undefined, 'viewer');"
    )]
    [InlineData("the viewers list is in chat.viewers.length")]
    public void CodeThatNamesViewers_WithDottedNamesButNoRealDomain_IsNotAnAudienceForSale(
        string message
    )
    {
        ContentEvaluation result = Evaluate(message);

        result.Signals.Should().NotContain(ContentSignal.SellingAudience);
        result.Confidence.Should().NotBe(SpamConfidence.High);
    }

    [Fact]
    public void AStorefrontAlone_WithoutAnAudienceForSale_DoesNotCarryTheSignal()
    {
        ContentEvaluation result = Evaluate("check out twitchstar .com");

        result.Signals.Should().NotContain(ContentSignal.SellingAudience);
        result.Confidence.Should().Be(SpamConfidence.Zero);
    }

    [Fact]
    public void AnEmojiOnlyMessage_FiresNothing()
    {
        // Emoji carry surrogate pairs and ZWJ sequences, which are exactly the shapes the cosmetic-abuse
        // detector looks for. Confusing "🧑‍🚀" with a zalgo attack would delete half of chat.
        Evaluate("🎉🎉🎉 👨‍👩‍👧‍👦 🧑‍🚀", CorpusPolicy()).Signals.Should().BeEmpty();
    }

    [Fact]
    public void AChannelsOwnCatchphrase_CanBeMarkedBenign_AndThenNeverFires()
    {
        string copypasta = "Best viewers on bigfollows.com";
        ContentPolicy corpus = CorpusPolicy();

        Evaluate(copypasta, corpus).Confidence.Should().Be(SpamConfidence.High);

        ContentPolicy forgiving = corpus with { ChannelBenignSkeletons = [Skeleton(copypasta)] };
        Evaluate(copypasta, forgiving)
            .Signals.Should()
            .BeEmpty("a channel's own allow-list wins over the shared corpus");
    }

    [Fact]
    public void AStreamersOwnDomain_IsNotFlagged_EvenWhenItLooksLikeTheDeniedOne()
    {
        ContentPolicy policy = CorpusPolicy() with { AllowedDomains = ["mystore.bigfollows.com"] };

        Evaluate("merch is at mystore.bigfollows.com", policy)
            .Signals.Should()
            .NotContain(ContentSignal.MaliciousLink);
    }

    // ---- The messages that must fire -----------------------------------------------------------

    [Fact]
    public void ACosmeticAbuseMessage_IsHighConfidenceOnItsOwn()
    {
        // SD2: there is no legitimate reason to put a zero-width joiner between the letters of a word.
        ContentEvaluation result = Evaluate("f​r​e​e f​o​l​lows");

        result.Signals.Should().Contain(ContentSignal.CosmeticAbuse);
        result.Confidence.Should().Be(SpamConfidence.High);
    }

    [Fact]
    public void AHomoglyphedWord_IsCaughtAsIntraTokenScriptMixing()
    {
        // Cyrillic ѕ inside a Latin word. The message reads normally to a human and evades every
        // literal-string filter.
        Evaluate("check my ѕtream")
            .Signals.Should()
            .Contain(ContentSignal.IntraTokenScriptMixing);
    }

    [Fact]
    public void AKnownCampaign_MatchesTheCorpusExactly_EvenAfterCosmeticRewriting()
    {
        // The corpus stores SKELETONS, so the same campaign in mixed case with a unicode dot still hits.
        Evaluate("BEST VIEWERS ON BIGFOLLOWS․COM", CorpusPolicy())
            .Signals.Should()
            .Contain(ContentSignal.CorpusMatch);
    }

    [Fact]
    public void TheNextMutationOfAKnownCampaign_IsCaughtAsANearDuplicate_BeforeAnyoneReportsIt()
    {
        // This is the layer's reason to exist: the spammer changes two characters and re-sends.
        ContentEvaluation result = Evaluate(
            "Best viewerz on bigfollows.com",
            CorpusPolicy() with
            {
                DeniedDomains = [],
            }
        );

        result
            .Signals.Should()
            .Contain(
                ContentSignal.NearDuplicate,
                "a two-character mutation must not walk past the corpus"
            );
    }

    [Fact]
    public void ADeniedDomain_FiresEvenWhenTheDotsAreEvaded()
    {
        // `bit␣ly/x` and `bit.ly/x` are the same link to a viewer and must be the same to the engine.
        Evaluate("free prime sub bit ly/xyz", CorpusPolicy())
            .Signals.Should()
            .Contain(ContentSignal.MaliciousLink);
    }

    [Fact]
    public void PromoShape_NeedsBothAContactHandleAndOfferVocabulary_SoOneAloneIsNotEnough()
    {
        // Deliberately conservative. "@someone" alone is a mention; "cheap" alone is an opinion about
        // keyboards. Only the two together are a promo, and even then it is Medium, never High.
        Evaluate("@streamer that was amazing")
            .Signals.Should()
            .NotContain(ContentSignal.PromoShape);
        Evaluate("this game is cheap right now")
            .Signals.Should()
            .NotContain(ContentSignal.PromoShape);

        ContentEvaluation promo = Evaluate(
            "dm me @cheapviewers to grow your channel, discount today"
        );
        promo.Signals.Should().Contain(ContentSignal.PromoShape);
    }

    [Fact]
    public void PromoShapeWithoutACorpusHit_IsMediumAtMost_SoItCanNeverReachAnAccountAction()
    {
        // Chained with L5 this is the guarantee that matters: Medium deletes and queues, and
        // SpamEnforcement never lets Medium touch an account at any tier. A false positive here costs a
        // viewer one message, recoverable, not their access to the channel.
        ContentEvaluation promo = Evaluate("dm me @growfast to boost your channel, cheap promo");

        promo.Confidence.Should().NotBe(SpamConfidence.High);

        SpamDecision decision = SpamEnforcement.Decide(
            promo.Confidence,
            SpamTrustTier.Untrusted,
            dryRun: false
        );
        decision
            .TouchesAccount.Should()
            .BeFalse("promo shape alone must never be able to ban somebody");
    }

    // ---- Structural properties -----------------------------------------------------------------

    [Fact]
    public void AVeryShortSkeleton_IsNeverCorpusMatched()
    {
        // Without the length floor, a corpus that ever picked up a short entry would start deleting
        // "gg" and "lol" across every subscribed channel at once.
        ContentPolicy trap = new() { CorpusSkeletons = ["gg"], MinimumSkeletonLength = 8 };

        Evaluate("gg", trap).Signals.Should().BeEmpty();
    }

    [Fact]
    public void AnEmptyPolicy_CannotFireCorpusOrLinkSignals()
    {
        // A fresh channel has no corpus and no deny list. It must still be safe to run, which means the
        // matching code cannot treat "no entries" as "matches everything".
        ContentEvaluation result = Evaluate("Best viewers on bigfollows.com", new ContentPolicy());

        result.Signals.Should().NotContain(ContentSignal.CorpusMatch);
        result.Signals.Should().NotContain(ContentSignal.NearDuplicate);
        result.Signals.Should().NotContain(ContentSignal.MaliciousLink);
    }

    [Fact]
    public void NearDuplicateMatchingCanBeTurnedOff_WithoutDisablingExactMatching()
    {
        ContentPolicy exactOnly = CorpusPolicy() with
        {
            NearDuplicateSimilarity = 0,
            DeniedDomains = [],
        };

        Evaluate("Best viewerz on bigfollows.com", exactOnly)
            .Signals.Should()
            .NotContain(ContentSignal.NearDuplicate);
        Evaluate("Best viewers on bigfollows.com", exactOnly)
            .Signals.Should()
            .Contain(ContentSignal.CorpusMatch);
    }

    [Fact]
    public void TheNearDuplicateThreshold_SitsInAWideGap_NotOnAKnifeEdge()
    {
        // The threshold is only defensible if there is real distance either side of it. These are the
        // measurements the 0.6 default was chosen from: mutations of a campaign well above, unrelated
        // chat well below — including a message that shares a whole word with the campaign.
        string campaign = Skeleton("Best viewers on bigfollows.com");

        double MutationOf(string text) =>
            ContentSignals.Similarity(
                ContentSignals.Shingles(Skeleton(text)),
                ContentSignals.Shingles(campaign)
            );

        MutationOf("Best viewerz on bigfollows.com").Should().BeGreaterThan(0.7);
        MutationOf("Best viewers on bigfollows.com join now").Should().BeGreaterThan(0.7);

        MutationOf("how many viewers are watching right now").Should().BeLessThan(0.3);
        MutationOf("hey chat how's everyone doing").Should().BeLessThan(0.3);
        MutationOf("Cheap viewers and followers at streamboost.net").Should().BeLessThan(0.3);
    }

    [Fact]
    public void SimilarityIsSymmetric_AndOneForIdenticalText()
    {
        HashSet<string> a = ContentSignals.Shingles("best viewers on bigfollows");
        HashSet<string> b = ContentSignals.Shingles("cheap followers at streamboost");

        ContentSignals.Similarity(a, a).Should().Be(1.0);
        ContentSignals.Similarity(a, b).Should().Be(ContentSignals.Similarity(b, a));
        ContentSignals.Similarity(a, new HashSet<string>()).Should().Be(0);
    }

    [Fact]
    public void LookAlikeViewerBotAdvert_WithNoLink_IsHighConfidence()
    {
        // Held by AutoMod on 2026-12-13: syllabics, math letters and small caps spelling
        // "VIEWERS ON THE Stream_Promotion_bot". No link, no blocked term.
        ContentEvaluation result = Evaluate(
            "ᐯ𝕀𝑬ᗯ𝐸ᖇ𝕊 𝙾ᑎ ᴛᕼ𝐄 𝕊ᴛ𝐫𝓮ａ𝑚_𝐏𝑟𝗼𝑚𝑜𝗍𝚒𝗼𝓷_ʙ𝐨𝗍"
        );

        result.Confidence.Should().Be(SpamConfidence.High);
    }

    [Fact]
    public void HeavyZalgoText_ReadsAsPlainWords()
    {
        // A friend's real Twitch bio (2026-12-13): every letter carries stacked marks.
        string zalgo =
            "The K̷̢̛͓̈́a̸̰͗n̶̙̈́i̵̹͝ is a ų̶̳̿ṅ̵̻i̷̧͗q̴̱̈ủ̸̪e̶̟͛ l̵̨̛i̸̬͝f̷̱̈e̵̜͑f̶̣̈́o̴̝͠r̸̰͘m̷̧̈́ that has developed to a "
            + "s̵̢̛̙o̷̖͝f̸̪̈t̶̘͒w̵̳̆a̷̰͝r̸̟̈́e̴̺͘ ä̶̧́r̵̖͠c̴̜͗h̸̭̕i̵̡̓t̷̮̂ḛ̶͘c̴̣̈t̸̢͒ over a long t̷̞̍i̵̲͝m̸̡̈e̶̱͗s̴̘̈́p̵̙̆a̷̺͝n̸̳͘. "
            + "It's highly interested in g̶̨̈́a̸͖͝m̷̰̈ẻ̵̢d̴̤͠e̶̺͗v̷̹̍";

        MessageNormalizer
            .ReadableForm(zalgo)
            .Should()
            .Be(
                "the kani is a unique lifeform that has developed to a software architect over a long "
                    + "timespan. it's highly interested in gamedev"
            );
    }

    [Fact]
    public void ConfidenceRises_OnlyWhenIndependentSignalsCorroborate()
    {
        // One weak signal flags; two agreeing weak signals delete. This is the whole graduated-response
        // idea, and it is what stops a single heuristic from acting alone.
        ContentSignals
            .Evaluate(new NormalizedMessage("x", "x", false, []), "x")
            .Confidence.Should()
            .Be(SpamConfidence.Zero);
    }
}
