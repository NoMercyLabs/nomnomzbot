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

import { describe, expect, it } from 'vitest';

import projectFiles from '../../../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Html/project-files.js?raw';
import { fontFamilyOf } from '../font-file';

const LINK = '/api/v1/assets/file/01234567-89ab-cdef-0123-456789abcdef/font-1';

type Face = {
  family: string;
  source: string;
  weight: string;
  style: string;
};

type Page = { WIDGET_ASSETS?: Record<string, string> };

// The overlay page's own script, on a page that only has fonts.
function overlayPage(page: Page = {}) {
  const faces: Face[] = [];

  Object.assign(page, {
    document: { fonts: { add: (face: Face) => faces.push(face) } },
    FontFace: class {
      constructor(
        public family: string,
        public source: string,
        options: Pick<Face, 'weight' | 'style'>,
      ) {
        Object.assign(this, options);
      }
    },
  });

  // oxlint-disable-next-line no-new-func -- the overlay runs this file as a plain script
  new Function('window', projectFiles)(page);

  return { page, faces } as const satisfies { page: Page; faces: Face[] };
}

describe('a font file in a widget project', () => {
  it.each([
    ['assets/Bangers.woff2', 'Bangers', '400', 'normal'],
    ['Bangers-Regular.ttf', 'Bangers', '400', 'normal'],
    ['fonts/Open Sans-SemiBoldItalic.otf', 'Open Sans', '600', 'italic'],
    ['Lora-Italic.woff', 'Lora', '400', 'italic'],
    ['Nunito-VariableFont_wght.ttf', 'Nunito', '100 900', 'normal'],
    ['Nunito-Italic-VariableFont_wght.ttf', 'Nunito', '100 900', 'italic'],
    ['bangers-latin-400-normal.woff2', 'bangers', '400', 'normal'],
    ['open-sans-latin-ext-700-italic.woff2', 'open sans', '700', 'italic'],
    ['ArialBlack.ttf', 'ArialBlack', '400', 'normal'],
    ['my-font.woff2', 'my-font', '400', 'normal'],
  ])('%s is the font %s on the page and in the editor', (path, family, weight, style) => {
    const { page, faces } = overlayPage();

    page.WIDGET_ASSETS = { [path]: LINK, 'assets/qr.png': LINK };

    expect(faces).toEqual([{
      family,
      source: `url("${LINK}")`,
      weight,
      style,
    }]);

    expect(page.WIDGET_ASSETS[path]).toBe(LINK);
    expect(fontFamilyOf(path)).toBe(family);
  });

  it('is there too when the page has the list first, as in the preview', () => {
    const { faces } = overlayPage({ WIDGET_ASSETS: { 'Bangers.woff2': LINK } });

    expect(faces.map((face) => face.family)).toEqual(['Bangers']);
  });
});
