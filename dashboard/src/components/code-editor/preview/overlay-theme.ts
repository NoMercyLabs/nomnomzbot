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

// The stylesheet the live overlay page links (/overlay/theme.css), with its typeface inside it: the preview frame
// has an origin of its own, and a browser refuses a font file from another origin.
let theme: Promise<string> | null = null;

async function readTheme(): Promise<string> {
  const [css, latin, latinExt] = await Promise.all([
    import('../../../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Theme/overlay-theme.css?raw'),
    import('../../../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Theme/font-latin.woff2?inline'),
    import('../../../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Theme/font-latin-ext.woff2?inline'),
  ]);

  return css.default
    .replace('/overlay/theme/font-latin.woff2', latin.default)
    .replace('/overlay/theme/font-latin-ext.woff2', latinExt.default);
}

export function loadOverlayTheme(): Promise<string> {
  theme ??= readTheme().catch((error: Error) => {
    theme = null;

    throw error;
  });

  return theme;
}
