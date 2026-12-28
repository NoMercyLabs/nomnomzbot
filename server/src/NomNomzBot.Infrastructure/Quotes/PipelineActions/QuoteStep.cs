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
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Quotes.Dtos;

namespace NomNomzBot.Infrastructure.Quotes.PipelineActions;

/// <summary>What the steps that add, change and delete a quote share.</summary>
internal static class QuoteStep
{
    public const string NumberField = "number";
    public const string TextField = "quote_text";
    public const string PersonField = "quoted_person";

    public static readonly string[] Outputs = ["quote", "quote.number"];

    public static PipelineActionFieldDescriptor Number(LocalizedText help) =>
        new(
            NumberField,
            PipelineActionFieldKind.Quote,
            Required: true,
            Templated: true,
            Description: help
        );

    /// <summary>The quote number, typed as 12 or #12; null for anything else.</summary>
    public static int? ReadNumber(ActionDefinition action)
    {
        string typed = action.GetText(NumberField).TrimStart('#');
        bool isNumber = int.TryParse(
            typed,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out int number
        );
        return isNumber ? number : null;
    }

    public static ActionResult NoNumber(string step) =>
        ActionResult.Failure(
            $"{step}: pick a quote, or give its number, such as 12",
            "VALIDATION_FAILED"
        );

    /// <summary>Keeps the quote for later steps and ends the step.</summary>
    public static ActionResult Done(PipelineExecutionContext run, QuoteDto quote)
    {
        string line = QuoteFormatter.Format(quote);
        run.Variables["quote"] = line;
        run.Variables["quote.number"] = quote.Number.ToString(CultureInfo.InvariantCulture);
        return ActionResult.Success(line);
    }

    public static ActionResult Failed(string step, Result refused)
    {
        string? reason = refused.ErrorCode switch
        {
            "NOT_FOUND" => "there is no quote with this number",
            _ => refused.ErrorMessage,
        };
        return ActionResult.Failure($"{step}: {reason}", refused.ErrorCode);
    }
}
