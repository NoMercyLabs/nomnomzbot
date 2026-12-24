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

using System.Reflection;
using System.Text.Json;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>
/// One requested change to something that holds a <see cref="BindingTarget"/>. Every field of the request counts
/// as a change to who can use it or how, except the <paramref name="Free"/> ones; so a field that is added later
/// is guarded until somebody frees it. A form that sends a stored value back changes nothing.
/// </summary>
internal sealed record TriggerUpdate(
    object Request,
    BindingTarget? Target,
    Guid? PipelineId,
    params string[] Free
)
{
    private static readonly string[] BindingFields =
    [
        "Target",
        "PipelineId",
        "PrizePipelineId",
        "TargetPipelineId",
    ];

    /// <summary>True when the request replaces everything, so a missing field clears the stored one.</summary>
    public bool ReplacesAll { get; init; }

    public bool Changes(IBindingTargetHolder stored) =>
        ChangesTarget(stored)
        || Request
            .GetType()
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(field => !BindingFields.Contains(field.Name) && !Free.Contains(field.Name))
            .Any(field => ChangesField(field, stored));

    /// <summary>What the row can run after this change.</summary>
    public IReadOnlyList<BindingTarget?> TargetsAfter(IBindingTargetHolder stored)
    {
        bool replacesTarget =
            Target is not null
            || (PipelineId is not null && stored.TargetKind == BindingTargetKind.Pipeline);
        return replacesTarget switch
        {
            true => [Target, LegacyTarget],
            false => [Target, LegacyTarget, stored.GetBindingTarget()],
        };
    }

    private BindingTarget? LegacyTarget =>
        PipelineId switch
        {
            { } id => new(BindingTargetKind.Pipeline, id.ToString()),
            null => null,
        };

    private bool ChangesTarget(IBindingTargetHolder stored) =>
        (Target ?? LegacyTarget) is { } wanted
        && !SavedValue.IsSame(Plain(wanted), Plain(stored.GetBindingTarget()));

    // Ids travel in two spellings and an empty id means "nothing", so both sides are written one way first.
    private static JsonElement Plain(BindingTarget? target) =>
        SavedValue.Of(
            target switch
            {
                null => null,
                { Kind: BindingTargetKind.Action } => target with { Id = null },
                _ when OwnedIdCodec.TryDecode(target.Id, out Guid id) && id != Guid.Empty =>
                    new BindingTarget(target.Kind, id.ToString()),
                _ => null,
            }
        );

    private bool ChangesField(PropertyInfo field, IBindingTargetHolder stored)
    {
        object? wanted = field.GetValue(Request);
        if (wanted is null && !ReplacesAll)
            return false;
        PropertyInfo? plain = stored.GetType().GetProperty(field.Name);
        PropertyInfo? column = plain ?? stored.GetType().GetProperty(field.Name + "Json");
        object? current = column?.GetValue(stored);

        return (field.Name, wanted, current) switch
        {
            // Turning something off is always allowed.
            ("IsEnabled", false, _) => false,
            ("IsPaused", true, _) => false,
            (_, ReplyDelivery delivery, _) => !Equals(ReplyDelivery.ForStorage(delivery), current),
            (_, string level, int rung) => PermissionLevelNames.ToLevelValue(level) != rung,
            _ => !SavedValue.IsSame(Read(field.Name, wanted), Read(column?.Name, current)),
        };
    }

    private static JsonElement Read(string? name, object? value) =>
        value switch
        {
            string text when name?.EndsWith("Json", StringComparison.Ordinal) == true =>
                SavedValue.OfJsonText(text),
            _ => SavedValue.Of(value),
        };
}
