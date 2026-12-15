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
using NomNomzBot.Infrastructure.Tts;

namespace NomNomzBot.Infrastructure.Tests.Tts;

public sealed class SpokenNameFormatterTests
{
    private readonly SpokenNameFormatter _sut = new();

    [Theory]
    [InlineData("N00bSl4y3r", "Noob Slayer")]
    [InlineData("xX_D4rk_Xx", "Dark")]
    [InlineData("xXD4rkXx", "Dark")]
    [InlineData("Stoney_Eagle", "Stoney Eagle")]
    [InlineData("gamer123", "gamer 123")]
    [InlineData("kani_dev", "kani dev")]
    [InlineData("kani-dev", "kani dev")]
    [InlineData("kani.dev", "kani dev")]
    [InlineData("NoMercyBot", "No Mercy Bot")]
    [InlineData("TTSBot", "TTS Bot")]
    [InlineData("12345", "12345")]
    [InlineData("1337", "1337")]
    [InlineData("Sl@yer", "Slayer")]
    [InlineData("Ca$h", "Cash")]
    [InlineData("L1ght", "Light")]
    [InlineData("Pro2Win", "Pro 2 Win")]
    [InlineData("__Quiet__", "Quiet")]
    [InlineData("~~~Wave~~~", "Wave")]
    [InlineData("@Stoney_Eagle", "Stoney Eagle")]
    [InlineData("Max", "Max")]
    [InlineData("MaxX", "Max X")]
    [InlineData("Star🔥Fire", "Star Fire")]
    [InlineData("Dark1", "Dark 1")]
    [InlineData("Player1Gamer", "Player 1 Gamer")]
    [InlineData("Team4Life", "Team 4 Life")]
    [InlineData("L33T", "LEET")]
    [InlineData("H4X0R", "HACKER")]
    [InlineData("h4x0r", "hacker")]
    [InlineData("5p3c7r4l_HH", "spectral HH")]
    [InlineData("4ng3l", "angel")]
    [InlineData("1Gamer", "1 Gamer")]
    [InlineData("3D4rk", "3 Dark")]
    [InlineData("1gamer", "1 gamer")]
    [InlineData("xX_D4rk_St0rm_Xx", "Dark Storm")]
    [InlineData("L33tH4x0r", "Leet Hacker")]
    [InlineData("Pr0_G4m3r_99", "Pro Gamer")]
    [InlineData("Anna1990", "Anna 1990")]
    [InlineData("R2D2", "R 2 D 2")]
    [InlineData("Team_99", "Team 99")]
    [InlineData("G4mer_11", "Gamer 11")]
    [InlineData("Pr0_G4m3r_11", "Pro Gamer 11")]
    [InlineData("r1l37", "rilet")]
    [InlineData("@r1l37", "rilet")]
    [InlineData("n1ght5", "nights")]
    [InlineData("f0xb17", "foxbit")]
    [InlineData("F0xB17", "Fox Bit")]
    [InlineData("Gamer2024", "Gamer 2024")]
    // Stoney 2026-10-23: an English voice said nothing for the Korean name once its rule was removed.
    [InlineData("케이라라", "Keirara")]
    [InlineData("김치", "Gimchi")]
    [InlineData("한글", "Hangeul")]
    public void Format_GivesTheSpokenForm(string name, string expected) =>
        _sut.Format(name).Should().Be(expected);

    [Theory]
    [InlineData("xX_Xx")]
    [InlineData("___")]
    [InlineData("🔥🔥")]
    public void Format_NeverReturnsEmpty_ItFallsBackToTheOriginal(string name) =>
        _sut.Format(name).Should().Be(name);

    [Fact]
    public void ApplyToText_CleansKnownNamesAndMentions_AndLeavesPlainWordsAlone()
    {
        string spoken = _sut.ApplyToText(
            "thanks xX_D4rk_Xx and @N00bSl4y3r, also gamer123 said hi",
            ["xX_D4rk_Xx"]
        );

        spoken.Should().Be("thanks Dark and Noob Slayer, also gamer123 said hi");
    }

    // Stoney 2026-11-10: "smirking_squiggly should be pronounced as Smirking Squiggly". A word joined by
    // underscores or hyphens is spoken as its words, with no name list and no @ needed.
    [Fact]
    public void ApplyToText_SpeaksAWordJoinedByUnderscoresOrHyphensAsItsWords()
    {
        _sut.ApplyToText(
                "smirking_squiggly and Stoney_Eagle_fan_2 thank mister-x and kani_devs, 10-30 stays",
                []
            )
            .Should()
            .Be(
                "smirking squiggly and Stoney Eagle fan 2 thank mister x and kani devs, 10-30 stays"
            );
    }

    [Theory]
    [InlineData("h-h3llo", "h-h3llo")]
    [InlineData("b-b-b4d", "b-b-b4d")]
    [InlineData("say e-e3ls now", "say e-e3ls now")]
    public void ApplyToText_LeavesHelperStutterOutputAsWritten(string text, string expected)
    {
        _sut.ApplyToText(text, []).Should().Be(expected);
    }

    [Fact]
    public void ApplyToText_StillCleansATypedNameBesideAHelperStutter()
    {
        _sut.ApplyToText("n0mz said b-b-b4d and Sl@yer", ["n0mz"])
            .Should()
            .Be("nomz said b-b-b4d and Slayer");
    }

    [Fact]
    public void ApplyToText_MatchesKnownNames_CaseInsensitively()
    {
        _sut.ApplyToText("kani_dev and KANI_DEV", ["kani_dev"])
            .Should()
            .Be("kani dev and KANI DEV");
    }

    // Stoney 2026-10-23: "f0xb17" spoke its characters once its pronunciation rule was removed. A bare word
    // with a leet glyph inside its letters is cleaned in message text too, with no name list needed.
    [Fact]
    public void ApplyToText_DecodesABareLeetWord_WithoutAKnownName()
    {
        _sut.ApplyToText("hey f0xb17 and Sl@yer, h3llo there", [])
            .Should()
            .Be("hey foxbit and Slayer, hello there");
    }

    [Fact]
    public void ApplyToText_LeavesOrdinaryWordsWithDigitsAlone()
    {
        const string text = "play mp3 on ps5 in 4k, gr8 l8r, gamer123 and R2D2 for 5$ at 10:30";

        _sut.ApplyToText(text, []).Should().Be(text);
    }

    [Fact]
    public void ApplyToText_RomanizesAKoreanKnownName_AndLeavesOtherKoreanTextAlone()
    {
        _sut.ApplyToText("Stoney hugs 케이라라 and says 안녕", ["케이라라"])
            .Should()
            .Be("Stoney hugs Keirara and says 안녕");
    }

    [Fact]
    public void ApplyToText_LeavesAnEmailAlone()
    {
        _sut.ApplyToText("mail me at a@b_c.com", []).Should().Be("mail me at a@b_c.com");
    }
}
