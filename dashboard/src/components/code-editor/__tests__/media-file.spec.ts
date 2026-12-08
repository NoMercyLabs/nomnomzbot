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

import { uniqueAssetName } from '@/views/dashboard/overlays/components/assetLink';

import { mediaKindOf, mediaLink, mediaLinks, mediaPointer } from '../media-file';
import { sdkDeclarations } from '../workspace-language';

const LINK = '/api/v1/assets/file/01234567-89ab-cdef-0123-456789abcdef/qr-1';

describe('media files in a project', () => {
  it('knows images, sounds and fonts by their ending', () => {
    expect(['a/QR.PNG', 'ding.mp3', 'Bangers.woff2', 'App.vue', 'png'].map(mediaKindOf))
      .toEqual(['image', 'audio', 'font', null, null]);
  });

  it('keeps the plain link and reads it back', () => {
    expect(mediaPointer(`${LINK}?v=12`)).toBe(`nnz-asset:${LINK}\n`);
    expect(mediaLink(mediaPointer(LINK))).toBe(LINK);
  });

  it.each(['', LINK, 'nnz-asset:https://evil.example/a.png', `nnz-asset:${LINK}";alert(1)`])(
    'reads no link from %j',
    (content) => {
      expect(mediaLink(content)).toBeNull();
    },
  );

  it('lists only the stored files of a project', () => {
    const files = {
      'index.html': mediaPointer(LINK),
      'assets/qr.png': mediaPointer(LINK),
      'assets/broken.png': 'x',
    };

    expect(mediaLinks(files)).toEqual({ 'assets/qr.png': LINK });
  });

  it('types the import in a widget only', () => {
    expect(Object.values(sdkDeclarations('', 'widget')).join('')).toContain('declare module \'*.png\'');
    expect(sdkDeclarations('', 'script')).toEqual({});
  });

  it('gives every upload its own valid name', () => {
    const names = [uniqueAssetName('My QR code!.png'), uniqueAssetName('My QR code!.png'), uniqueAssetName(`${'a'.repeat(80)}.png`)];

    expect(new Set(names).size).toBe(3);
    expect(names[0]).toMatch(/^My-QR-code-[0-9a-f]{8}$/);
    expect(names.every((name) => /^[A-Za-z0-9_-]{1,50}$/.test(name))).toBe(true);
  });
});
