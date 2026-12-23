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

import { pngSize, recapPage, recapResolution } from '../recapExport';
import { pngOf } from './recapFrameFake';

describe('recapResolution', () => {
  it('uses the stored output resolution', () => {
    expect(recapResolution({ outputWidth: 2560, outputHeight: 1440 })).toEqual({
      width: 2560,
      height: 1440,
      assumed: false,
    });
  });

  it('falls back to 1920 x 1080 and says it is assumed for an old recap', () => {
    expect(recapResolution({ outputWidth: null, outputHeight: null })).toEqual({
      width: 1920,
      height: 1080,
      assumed: true,
    });
  });
});

describe('recapPage', () => {
  it('lays a recap out on 1080 px on the short side, in the shape of the stream', () => {
    expect(recapPage({ width: 2560, height: 1440 })).toEqual({ width: 1920, height: 1080 });
    expect(recapPage({ width: 1280, height: 720 })).toEqual({ width: 1920, height: 1080 });
    expect(recapPage({ width: 1080, height: 1920 })).toEqual({ width: 1080, height: 1920 });
  });
});

describe('pngSize', () => {
  it('reads the pixel size from the picture itself', () => {
    expect(pngSize(pngOf(2560, 1440))).toEqual({ width: 2560, height: 1440 });
  });
});
