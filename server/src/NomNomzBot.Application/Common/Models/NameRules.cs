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

namespace NomNomzBot.Application.Common.Models;

/// <summary>The one rule every rename follows: a name is stored as typed, trimmed, never empty, never too long.</summary>
public static class NameRules
{
    public static Result<string> Normalize(string? name, int maxLength)
    {
        string trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            return Result.Failure<string>("A name cannot be empty.", "VALIDATION_FAILED");
        if (trimmed.Length > maxLength)
            return Result.Failure<string>(
                $"A name can be at most {maxLength} characters.",
                "VALIDATION_FAILED"
            );
        return Result.Success(trimmed);
    }
}
