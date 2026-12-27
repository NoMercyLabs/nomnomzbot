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

using NomNomzBot.Application.Contracts.Kick;

namespace NomNomzBot.Infrastructure.Chat.Kick;

/// <summary>A line in chat that the bot sent. Only a match by id proves which account wrote it.</summary>
public sealed record KickSentLine(KickChatSender Sender, bool MatchedById);
