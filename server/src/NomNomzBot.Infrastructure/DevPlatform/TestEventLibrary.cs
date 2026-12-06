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
using System.Text.Json.Nodes;
using NomNomzBot.Application.DevPlatform;
using NomNomzBot.Application.DevPlatform.Dtos;
using NomNomzBot.Application.DevPlatform.Services;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Infrastructure.DevPlatform;

/// <summary>
/// The test-event library over the Event Catalog. Variant <c>default</c> is the catalog's official sample (the
/// translated EventSub fixture, or the reflection-built sample), text for text. The other variants are that sample
/// with named fields changed by <see cref="TestEventVariantRules"/>. Built once, on first use.
/// </summary>
public sealed class TestEventLibrary(IEventCatalog catalog) : ITestEventLibrary
{
    public const string DefaultVariantId = "default";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly Lazy<IReadOnlyList<TestEventEntryDto>> _entries = new(() => Build(catalog));

    public IReadOnlyList<TestEventEntryDto> Entries() => _entries.Value;

    private static List<TestEventEntryDto> Build(IEventCatalog catalog)
    {
        TranslatedEventSamples translated = TranslatedEventSamples.For(catalog);
        return
        [
            .. catalog
                .Descriptors.Where(d => d.Visibility != EventVisibility.Internal)
                .Select(d => EntryFor(d, translated)),
        ];
    }

    private static TestEventEntryDto EntryFor(
        EventDescriptor descriptor,
        TranslatedEventSamples translated
    )
    {
        const SdkContext context = SdkContext.Script;
        string official =
            translated.SampleFor(descriptor, context)
            ?? ReflectionSampleGenerator.Generate(descriptor.ClrType, context);
        JsonObject sample = (JsonObject)JsonNode.Parse(official)!;

        List<TestEventVariantDto> variants =
        [
            new(DefaultVariantId, VariantLabelKey(DefaultVariantId), official),
        ];
        variants.AddRange(ExtraVariants(descriptor.WireName, sample));

        return new(
            descriptor.WireName,
            TestEventClassifier.CategoryOf(descriptor),
            TestEventClassifier.PlatformOf(descriptor, sample),
            "test_event.event." + descriptor.WireName,
            variants
        );
    }

    private static IEnumerable<TestEventVariantDto> ExtraVariants(
        string eventType,
        JsonObject sample
    ) =>
        TestEventVariantRules
            .All.Select(rule =>
                (Rule: rule, Payload: TestEventVariantRules.Apply(rule, eventType, sample))
            )
            .Where(made => made.Payload is not null)
            .Take(TestEventVariantRules.MaxExtraVariants)
            .Select(made => new TestEventVariantDto(
                made.Rule.Id,
                VariantLabelKey(made.Rule.Id),
                made.Payload!.ToJsonString(Indented)
            ));

    private static string VariantLabelKey(string variantId) => "test_event.variant." + variantId;
}
