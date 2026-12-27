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

namespace NomNomzBot.Domain.Supporters;

/// <summary>The values of <c>SupporterConnection.Status</c> (20 characters at most).</summary>
public static class SupporterConnectionStatus
{
    /// <summary>Nothing has been read yet: a polled feed's first read is history, not new events.</summary>
    public const string Idle = "idle";

    /// <summary>The source was read or delivered successfully.</summary>
    public const string Active = "active";

    /// <summary>The source failed after it had worked.</summary>
    public const string Error = "error";

    /// <summary>The source failed before its history was read, so the next read is still history.</summary>
    public const string UnreadError = "unread_error";

    public static bool IsBroken(string status) => status is Error or UnreadError;
}
