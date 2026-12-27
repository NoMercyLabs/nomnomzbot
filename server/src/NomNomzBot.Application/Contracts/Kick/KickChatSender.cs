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

namespace NomNomzBot.Application.Contracts.Kick;

/// <summary>Whose name Kick puts on a chat message (the <c>type</c> field of the send).</summary>
public enum KickChatSender
{
    /// <summary>The account the token belongs to.</summary>
    Account,

    /// <summary>The bot of the Kick app. Kick posts it in the channel the token belongs to.</summary>
    AppBot,
}
