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

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// Why a chat platform refused the last moderation write of this scope. The platform seam answers only yes
/// or no, so a platform that knows the reason leaves it here for the caller to show.
/// </summary>
public sealed class ModerationRefusalNote
{
    private string? _reason;

    public void Set(string? reason) => _reason = reason;

    /// <summary>The noted reason, once: reading it clears it.</summary>
    public string? Take()
    {
        string? reason = _reason;
        _reason = null;
        return reason;
    }
}
