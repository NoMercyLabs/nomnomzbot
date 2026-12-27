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
using System.Security.Cryptography;
using System.Text;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Supporters.Dtos;
using NomNomzBot.Application.Supporters.Services;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Supporters.Adapters;

/// <summary>
/// Patreon monetization adapter (supporter-events.md §0 D2). Normalizes a Patreon <c>members:pledge:create</c>
/// webhook — a NEW paid pledge — into a <see cref="SupporterEventDraft"/> of kind <c>membership</c>. Gates on
/// the <c>patreon.event</c> the inbound adapter injected (the trigger is header-only, and an update/cancellation
/// carries an identical body), so a cancellation never records as a supporter event. Patreon already sends the
/// amount in <b>minor</b> units (<c>currently_entitled_amount_cents</c> — no ×100), the patron name is
/// <c>full_name</c>, the tier title is the first <c>included[]</c> entry of type <c>tier</c>, and — since there
/// is no native event id — the dedupe key is a composite of the member id + last-charge date.
/// </summary>
public sealed class PatreonSupporterSource : ISupporterSource
{
    private const string NewPledgeEvent = "members:pledge:create";

    private static readonly string[] ProvablePlatforms =
    [
        AuthEnums.Platform.Twitch,
        AuthEnums.Platform.YouTube,
    ];

    public string SourceKey => "patreon";

    public SupporterSourceCapabilities Capabilities { get; } =
        new(Kinds: ["membership"], ConnectionMode: "webhook", RequiresOAuth: true);

    public Task<Result<SupporterEventDraft>> NormalizeAsync(
        string rawPayload,
        CancellationToken ct = default
    )
    {
        Dictionary<string, string> fields = SupporterAdapterHelpers.ReadFlatFields(rawPayload);

        // Only a new paid pledge is a supporter event; updates/cancellations carry the same body shape.
        string trigger = fields.GetValueOrDefault("patreon.event", string.Empty).ToLowerInvariant();
        if (trigger != NewPledgeEvent)
            return Task.FromResult(
                Result.Failure<SupporterEventDraft>(
                    $"Ignored Patreon event '{trigger}' (only {NewPledgeEvent} is a supporter event).",
                    "VALIDATION_FAILED"
                )
            );

        long? amountMinor = ParseCents(
            fields.GetValueOrDefault("data.attributes.currently_entitled_amount_cents")
        );

        string? currency = SupporterAdapterHelpers.NormalizeCurrency(
            fields.GetValueOrDefault("data.attributes.currency")
        );
        string? tier = ResolveTierTitle(fields);

        (string? platform, string? platformUserId) = ResolvePatronAccount(fields);

        SupporterEventDraft draft = new(
            Kind: "membership",
            SupporterDisplayName: SupporterAdapterHelpers.Trimmed(
                fields.GetValueOrDefault("data.attributes.full_name"),
                "Anonymous",
                100
            ),
            AmountMinor: amountMinor,
            Currency: currency,
            Tier: tier,
            Quantity: null,
            ItemsJson: null,
            MessageText: null,
            IsRecurring: true,
            ProviderTransactionId: CompositeId(fields),
            PayloadJson: rawPayload,
            SupporterPlatform: platform,
            SupporterPlatformUserId: platformUserId
        );
        return Task.FromResult(Result.Success(draft));
    }

    /// <summary>
    /// The platform account the patron linked on Patreon (<c>social_connections</c>). Only the included user
    /// named by the pledge's own <c>user</c> relationship counts: the campaign creator can be included too.
    /// </summary>
    private static (string? Platform, string? PlatformUserId) ResolvePatronAccount(
        Dictionary<string, string> fields
    )
    {
        string? patronId = fields.GetValueOrDefault("data.relationships.user.data.id");
        if (string.IsNullOrWhiteSpace(patronId))
            return (null, null);

        foreach (KeyValuePair<string, string> field in fields)
        {
            if (!IsIncludedType(field, "user"))
                continue;

            string entry = field.Key[..^".type".Length];
            if (fields.GetValueOrDefault($"{entry}.id") != patronId)
                continue;

            foreach (string platform in ProvablePlatforms)
            {
                string? userId = fields.GetValueOrDefault(
                    $"{entry}.attributes.social_connections.{platform}.user_id"
                );
                if (!string.IsNullOrWhiteSpace(userId))
                    return (platform, userId);
            }
        }
        return (null, null);
    }

    private static bool IsIncludedType(KeyValuePair<string, string> field, string type) =>
        field.Key.StartsWith("included.", StringComparison.OrdinalIgnoreCase)
        && field.Key.EndsWith(".type", StringComparison.OrdinalIgnoreCase)
        && string.Equals(field.Value, type, StringComparison.OrdinalIgnoreCase);

    /// <summary>The tier title = the <c>attributes.title</c> of the first <c>included[]</c> entry of type <c>tier</c>.</summary>
    private static string? ResolveTierTitle(Dictionary<string, string> fields)
    {
        foreach (KeyValuePair<string, string> field in fields)
        {
            // Match keys like "included.2.type" whose value is "tier", then read that entry's title.
            if (!IsIncludedType(field, "tier"))
                continue;

            string index = field.Key["included.".Length..^".type".Length];
            string? title = fields.GetValueOrDefault($"included.{index}.attributes.title");
            if (!string.IsNullOrWhiteSpace(title))
                return SupporterAdapterHelpers.Trimmed(title, string.Empty, 50);
        }
        return null;
    }

    /// <summary>Patreon amounts are already in minor units (cents); parse straight through, no scaling.</summary>
    private static long? ParseCents(string? cents) =>
        long.TryParse(
            cents,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out long value
        ) switch
        {
            true => value,
            false => null,
        };

    /// <summary>
    /// Patreon carries no per-event id, so dedupe on the member + its last charge: a redelivery of the same
    /// charge collapses, while a new monthly charge (new <c>last_charge_date</c>) is a fresh event.
    /// </summary>
    private static string CompositeId(Dictionary<string, string> fields)
    {
        string material = string.Join(
            '|',
            fields.GetValueOrDefault("data.id", ""),
            fields.GetValueOrDefault("data.attributes.last_charge_date", ""),
            fields.GetValueOrDefault("data.attributes.currently_entitled_amount_cents", "")
        );
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(material));
        return "patreon-" + Convert.ToHexString(hash)[..32].ToLowerInvariant();
    }
}
