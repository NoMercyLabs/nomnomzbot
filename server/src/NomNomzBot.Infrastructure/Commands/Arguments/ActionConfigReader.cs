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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Builtin;

namespace NomNomzBot.Infrastructure.Commands.Arguments;

/// <summary>
/// Reads the typed words in the values of one action. What each field wants comes from the action's own field
/// list: a word in a user field is a person, in a number field a number, anywhere else a text.
/// </summary>
internal sealed class ActionConfigReader(
    IReadOnlyDictionary<string, IReadOnlyList<PipelineActionFieldDescriptor>> actionFields,
    TemplateArgumentReader templates
)
{
    private static readonly ArgumentUse PronounUse = new(CommandArgumentKinds.Text, "pronoun");
    private static readonly ArgumentUse VoiceUse = new(CommandArgumentKinds.Text, "voice");

    public void Read(
        string actionType,
        IReadOnlyDictionary<string, JsonElement> values,
        IArgumentReads reads
    )
    {
        IReadOnlyList<PipelineActionFieldDescriptor> fields = actionFields.GetValueOrDefault(
            actionType,
            []
        );
        foreach ((string name, JsonElement value) in values)
        {
            PipelineActionFieldKind kind =
                fields.FirstOrDefault(field => field.Name == name)?.Kind
                ?? PipelineActionFieldKind.Text;
            if (kind == PipelineActionFieldKind.PickList && value.ValueKind == JsonValueKind.String)
                templates.ReadPickList(value.ToString().Trim(), ArgumentUse.Text, reads);

            ReadValue(
                value,
                IsRaidTarget(actionType, name) ? ArgumentUse.Channel : UseOf(kind),
                reads
            );
        }
    }

    // Twitch only lets you raid a channel that is live, so this user field is a channel.
    private static bool IsRaidTarget(string actionType, string field) =>
        actionType == "start_raid" && field == "target";

    /// <summary>Reads every text inside one value as a template.</summary>
    public void ReadValue(JsonElement value, ArgumentUse use, IArgumentReads reads)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                templates.Read(value.GetString(), use, reads);
                break;
            case JsonValueKind.Array:
                foreach (JsonElement item in value.EnumerateArray())
                    ReadValue(item, use, reads);
                break;
            case JsonValueKind.Object:
                foreach (JsonProperty property in value.EnumerateObject())
                    ReadValue(property.Value, use, reads);
                break;
        }
    }

    private static ArgumentUse UseOf(PipelineActionFieldKind kind) =>
        kind switch
        {
            PipelineActionFieldKind.TwitchUser => ArgumentUse.User,
            PipelineActionFieldKind.Number => ArgumentUse.Number,
            PipelineActionFieldKind.Pronoun => PronounUse,
            PipelineActionFieldKind.Voice => VoiceUse,
            _ => ArgumentUse.Text,
        };
}
