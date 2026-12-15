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

namespace NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;

/// <summary>
/// The reviewer id a purge writes when the system, not a person, rejects a viewer's content. It matches no
/// user row, and the reviewer columns hold no foreign key, so a reader that finds no user shows "system".
/// </summary>
public static class SystemModerator
{
    public static readonly Guid Id = Guid.Parse("0192d000-0000-7000-8000-5973746d6f64");
}
