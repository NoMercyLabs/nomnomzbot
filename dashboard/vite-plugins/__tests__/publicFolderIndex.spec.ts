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

import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

import { afterAll, describe, expect, it } from 'vitest';

import { folderIndexOf } from '../publicFolderIndex';

const publicDir = mkdtempSync(join(tmpdir(), 'nnz-public-'));
mkdirSync(join(publicDir, 'mockups', 'visual-editor'), { recursive: true });
mkdirSync(join(publicDir, 'mockups', 'base'), { recursive: true });
writeFileSync(join(publicDir, 'mockups', 'index.html'), '');
writeFileSync(join(publicDir, 'mockups', 'visual-editor', 'index.html'), '');

afterAll(() => {
  rmSync(publicDir, { recursive: true, force: true });
});

describe('folderIndexOf', () => {
  it('serves the index page of a public folder that has one', () => {
    expect(folderIndexOf(publicDir, '/mockups/')).toBe('/mockups/index.html');
    expect(folderIndexOf(publicDir, '/mockups/visual-editor/?setup=kitte')).toBe('/mockups/visual-editor/index.html');
  });

  it('leaves the app shell to every other address', () => {
    expect(folderIndexOf(publicDir, '/')).toBeUndefined();
    expect(folderIndexOf(publicDir, '/mockups/base/')).toBeUndefined();
    expect(folderIndexOf(publicDir, '/mockups')).toBeUndefined();
    expect(folderIndexOf(publicDir, '/app/overlays/')).toBeUndefined();
  });

  it('never reaches outside the public folder', () => {
    expect(folderIndexOf(publicDir, '/../../')).toBeUndefined();
    expect(folderIndexOf(publicDir, '/%2e%2e/')).toBeUndefined();
  });

  it('leaves a broken percent address to the app instead of failing the request', () => {
    expect(folderIndexOf(publicDir, '/mockups%/')).toBeUndefined();
  });
});
