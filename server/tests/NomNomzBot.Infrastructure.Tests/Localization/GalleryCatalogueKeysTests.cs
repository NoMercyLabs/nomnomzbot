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
using NomNomzBot.Infrastructure.Content.Widgets;

namespace NomNomzBot.Infrastructure.Tests.Localization;

/// <summary>
/// S-EDITOR-I18N (gallery half): every first-party gallery entry carries a stable translation key pair derived
/// from its catalogue key, and both keys resolve to non-blank text in the English and Dutch dashboard files.
/// The keys are also part of the committed manifest (see SchemaLocalizationManifestTests).
/// </summary>
public sealed class GalleryCatalogueKeysTests
{
    [Fact]
    public void Every_catalogue_entry_has_a_name_and_description_key_derived_from_its_key()
    {
        FirstPartyWidgetCatalogue.All.Should().NotBeEmpty();

        foreach (FirstPartyWidgetDefinition widget in FirstPartyWidgetCatalogue.All)
        {
            widget.NameKey.Should().Be($"widget.gallery.{widget.Key}.name");
            widget.DescriptionKey.Should().Be($"widget.gallery.{widget.Key}.description");
        }
    }

    // Stoney, 2026-12-09, on a 444-character overlay text: "this is quite the essey". The header and the
    // gallery card show one short sentence; setup detail belongs in the settings help, not here.
    private const int ShortDescription = 90;

    [Fact]
    public void Every_overlay_description_is_one_short_sentence_in_every_language()
    {
        DashboardStringsXmlCatalog catalog = new();

        foreach (FirstPartyWidgetDefinition widget in FirstPartyWidgetCatalogue.All)
        {
            widget.Description.Length.Should().BeLessThanOrEqualTo(ShortDescription, widget.Key);
            catalog.TryGetEnglish(widget.DescriptionKey, out string en);
            en.Length.Should().BeLessThanOrEqualTo(ShortDescription, $"{widget.Key} (en)");
            catalog.TryGetDutch(widget.DescriptionKey, out string nl);
            nl.Length.Should().BeLessThanOrEqualTo(ShortDescription, $"{widget.Key} (nl)");
        }
    }

    [Fact]
    public void Every_catalogue_key_has_non_blank_english_and_dutch_text()
    {
        DashboardStringsXmlCatalog catalog = new();

        foreach (FirstPartyWidgetDefinition widget in FirstPartyWidgetCatalogue.All)
        foreach (string key in new[] { widget.NameKey, widget.DescriptionKey })
        {
            catalog
                .TryGetEnglish(key, out string en)
                .Should()
                .BeTrue($"'{key}' needs an English entry in values/strings.xml");
            en.Should().NotBeNullOrWhiteSpace($"'{key}' needs non-blank English text");
            catalog
                .TryGetDutch(key, out string nl)
                .Should()
                .BeTrue($"'{key}' needs a Dutch entry in values-nl/strings.xml");
            nl.Should().NotBeNullOrWhiteSpace($"'{key}' needs non-blank Dutch text");
        }
    }
}
