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

// The words of the random reply list and the code script picker belong to the commands page. A form on another
// page that offers the same options loads them with these (ensureWords).
export const commandWords = (locale: string) => import(`./i18n/${locale}.json`);

// The code script picker makes a new script in place, with the script page's own dialog.
export const scriptWords = (locale: string) => import(`../scripts/i18n/${locale}.json`);
