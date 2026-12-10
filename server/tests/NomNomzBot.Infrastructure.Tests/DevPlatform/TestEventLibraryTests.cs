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
using System.Text.Json.Serialization;
using FluentAssertions;
using NomNomzBot.Application.DevPlatform;
using NomNomzBot.Application.DevPlatform.Dtos;
using NomNomzBot.Application.DevPlatform.Services;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.DevPlatform;

namespace NomNomzBot.Infrastructure.Tests.DevPlatform;

/// <summary>
/// The test-event library gives every SDK catalog event at least one official sample, plus variants that change
/// named fields of it. A variant must still be the event's official shape: it reads back into the domain event
/// type and writes out as the very same JSON.
/// </summary>
public sealed class TestEventLibraryTests
{
    private static readonly string[] Categories =
    [
        "chat",
        "community",
        "money",
        "moderation",
        "stream",
        "custom",
        "other",
    ];

    private static readonly JsonSerializerOptions Reader = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly EventCatalog Catalog = new();

    private static readonly TestEventLibrary Library = new(Catalog);

    private static List<EventDescriptor> SdkEvents() =>
        [.. Catalog.Descriptors.Where(d => d.Visibility != EventVisibility.Internal)];

    [Fact]
    public void Every_SDK_catalog_event_has_an_entry_with_a_default_variant()
    {
        List<EventDescriptor> expected = SdkEvents();

        IReadOnlyList<TestEventEntryDto> entries = Library.Entries();

        expected.Should().HaveCountGreaterThan(100);
        entries.Select(e => e.EventType).Should().Equal(expected.Select(d => d.WireName));
        entries.Should().OnlyContain(e => e.Variants.Count >= 1 && e.Variants[0].Id == "default");
    }

    [Fact]
    public void The_default_variant_is_the_catalog_sample_unchanged()
    {
        SdkTypeEmitter emitter = new(Catalog);
        Dictionary<string, string?> official = emitter
            .EmitEventCatalog(SdkContext.Script)
            .ToDictionary(item => item.WireName, item => item.SamplePayloadJson);

        foreach (TestEventEntryDto entry in Library.Entries())
            entry.Variants[0].PayloadJson.Should().Be(official[entry.EventType], entry.EventType);
    }

    [Fact]
    public void Every_variant_reads_back_into_its_domain_event_and_writes_out_unchanged()
    {
        List<string> failures = [];
        int checkedVariants = 0;
        foreach (EventDescriptor descriptor in SdkEvents())
        {
            TestEventEntryDto entry = Library
                .Entries()
                .Single(e => e.EventType == descriptor.WireName);
            foreach (TestEventVariantDto variant in entry.Variants)
            {
                checkedVariants++;
                string? problem = RoundTripProblem(descriptor, variant);
                if (problem is not null)
                    failures.Add($"{entry.EventType}/{variant.Id}: {problem}");
            }
        }

        checkedVariants.Should().BeGreaterThan(SdkEvents().Count);
        failures.Should().BeEmpty();
    }

    [Fact]
    public void Variant_ids_are_unique_per_event_and_the_same_on_a_second_library()
    {
        TestEventLibrary second = new(new EventCatalog());

        foreach (TestEventEntryDto entry in Library.Entries())
        {
            entry.Variants.Select(v => v.Id).Should().OnlyHaveUniqueItems(entry.EventType);
            second
                .Entries()
                .Single(e => e.EventType == entry.EventType)
                .Variants.Should()
                .Equal(entry.Variants, (a, b) => a.Id == b.Id && a.PayloadJson == b.PayloadJson);
        }
    }

    [Fact]
    public void A_variant_changes_only_the_named_fields_of_the_official_sample()
    {
        TestEventEntryDto gift = Library
            .Entries()
            .Single(e => e.Variants.Any(v => v.Id == "gift_50_tier_3"));
        JsonObject official = (JsonObject)JsonNode.Parse(gift.Variants[0].PayloadJson)!;
        JsonObject changed = (JsonObject)
            JsonNode.Parse(gift.Variants.Single(v => v.Id == "gift_50_tier_3").PayloadJson)!;

        changed["giftCount"]!.GetValue<int>().Should().Be(50);
        changed["tier"]!.GetValue<string>().Should().Be("3000");
        foreach (
            KeyValuePair<string, JsonNode?> field in official.Where(f =>
                f.Key is not "giftCount" and not "tier"
            )
        )
            JsonNode.DeepEquals(changed[field.Key], field.Value).Should().BeTrue(field.Key);
    }

    [Fact]
    public void An_event_gets_at_most_four_extra_variants_and_only_fields_it_already_has()
    {
        foreach (TestEventEntryDto entry in Library.Entries())
        {
            entry.Variants.Count.Should().BeLessThanOrEqualTo(5, entry.EventType);
            JsonObject official = (JsonObject)JsonNode.Parse(entry.Variants[0].PayloadJson)!;
            foreach (TestEventVariantDto variant in entry.Variants.Skip(1))
            {
                JsonObject made = (JsonObject)JsonNode.Parse(variant.PayloadJson)!;
                made.Select(f => f.Key)
                    .Should()
                    .Equal(official.Select(f => f.Key), entry.EventType);
                JsonNode
                    .DeepEquals(made, official)
                    .Should()
                    .BeFalse($"{entry.EventType}/{variant.Id}");
            }
        }
    }

    [Fact]
    public void Every_entry_has_a_known_category_a_platform_and_label_keys()
    {
        foreach (TestEventEntryDto entry in Library.Entries())
        {
            Categories.Should().Contain(entry.Category, entry.EventType);
            entry.Platform.Should().NotBeNullOrWhiteSpace(entry.EventType);
            entry.LabelKey.Should().Be("test_event.event." + entry.EventType);
            entry.Variants.Should().OnlyContain(v => v.LabelKey == "test_event.variant." + v.Id);
        }
    }

    [Fact]
    public void Category_and_platform_follow_the_event_module_and_its_wire_fixture()
    {
        IReadOnlyList<TestEventEntryDto> entries = Library.Entries();

        TestEventEntryDto chat = entries.Single(e => e.EventType == "chat.message");
        chat.Category.Should().Be("chat");
        chat.Platform.Should().Be("twitch");
        entries
            .Single(e => e.EventType == "moderation.user.banned")
            .Category.Should()
            .Be("moderation");
        entries
            .Where(e => e.EventType.StartsWith("stream.", StringComparison.Ordinal))
            .Should()
            .OnlyContain(e => e.Category == "stream");
        entries
            .Where(e => e.EventType.StartsWith("discord.", StringComparison.Ordinal))
            .Should()
            .OnlyContain(e => e.Platform == "discord");
        entries
            .Where(e => e.EventType.StartsWith("quotes.", StringComparison.Ordinal))
            .Should()
            .NotBeEmpty()
            .And.OnlyContain(e => e.Category == "chat");
    }

    // The reflection-built samples write an instant as "...Z" and the domain writer as "...+00:00": the same
    // instant. Both spellings are put in one form before the comparison.
    private static JsonNode Instants(JsonNode node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (KeyValuePair<string, JsonNode?> field in obj.ToList())
                    if (
                        field.Value is not null
                        && !ReferenceEquals(Instants(field.Value), field.Value)
                    )
                        obj[field.Key] = Instants(field.Value);
                return obj;
            case JsonArray array:
                for (int i = 0; i < array.Count; i++)
                    if (array[i] is { } item && !ReferenceEquals(Instants(item), item))
                        array[i] = Instants(item);
                return array;
            case JsonValue value
                when value.TryGetValue(out string? text)
                    && text.Contains('T', StringComparison.Ordinal)
                    && DateTimeOffset.TryParse(text, out DateTimeOffset instant):
                return JsonValue.Create(instant.UtcDateTime.ToString("O"));
            default:
                return node;
        }
    }

    private static string? RoundTripProblem(EventDescriptor descriptor, TestEventVariantDto variant)
    {
        object? read;
        try
        {
            read = JsonSerializer.Deserialize(variant.PayloadJson, descriptor.ClrType, Reader);
        }
        catch (JsonException exception)
        {
            return "does not read into " + descriptor.ClrType.Name + ": " + exception.Message;
        }
        if (read is null)
            return "reads as null";

        JsonNode written = Instants(
            JsonNode.Parse(DomainEventSampleWriter.Write(read, SdkContext.Script))!
        );
        JsonNode sent = Instants(JsonNode.Parse(variant.PayloadJson)!);
        return JsonNode.DeepEquals(written, sent) switch
        {
            true => null,
            false => $"writes out differently: {written.ToJsonString()} vs {sent.ToJsonString()}",
        };
    }
}
