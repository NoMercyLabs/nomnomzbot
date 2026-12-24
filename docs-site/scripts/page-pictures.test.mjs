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

import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { contentHeight } from './copy-pictures.mjs';
import { addPictures } from '../src/lib/mdx/remark-page-pictures.ts';

const pages = JSON.parse(readFileSync(new URL('../src/lib/mdx/page-pictures.json', import.meta.url), 'utf8'));
const heading = (value) => ({ type: 'heading', depth: 2, children: [{ type: 'text', value }] });
const paragraph = (value) => ({ type: 'paragraph', children: [{ type: 'text', value }] });
const sizes = { shot: { size: [1640, 500], phone: [390, 700] } };
const entry = { picture: 'shot', alt: 'A page.', caption: 'The page.' };
const names = (tree) => tree.children.map((node) => node.name ?? node.type);

test('every page in the picture list exists, and every picture says what it shows', () => {
  for (const [slug, pictures] of Object.entries(pages)) {
    const page = new URL(`../src/content/reference/en/${slug}.mdx`, import.meta.url);
    assert.ok(existsSync(page), `${slug} has pictures but no page`);

    for (const { picture, alt, caption } of pictures) {
      assert.ok(alt && caption, `${slug}: ${picture} needs an alt text and a caption`);
    }
  }
});

test('a picture closes the intro, or follows the first paragraph of its heading', () => {
  const tree = { type: 'root', children: [paragraph('Intro.'), heading('One'), paragraph('Text.'), paragraph('More.')] };
  addPictures(tree, 'page', [entry, { ...entry, under: 'One' }], sizes);

  assert.deepEqual(names(tree), ['paragraph', 'Screenshot', 'heading', 'paragraph', 'Screenshot', 'paragraph']);
  const attributes = Object.fromEntries(tree.children[1].attributes.map(({ name, value }) => [name, value]));
  assert.deepEqual(attributes, {
    src: '/pictures/shot.webp',
    width: '1640',
    height: '500',
    alt: 'A page.',
    caption: 'The page.',
    phone: '/pictures/shot.phone.webp',
    phoneWidth: '390',
    phoneHeight: '700',
  });
});

test('a heading or picture that does not exist stops the build', () => {
  const tree = { type: 'root', children: [heading('One')] };
  assert.throws(() => addPictures(tree, 'page', [{ ...entry, under: 'Two' }], sizes), /no such heading/);
  assert.throws(() => addPictures(tree, 'page', [{ ...entry, picture: 'gone' }], sizes), /not copied/);
});

test('the empty space at the bottom of a picture is left out, with a margin', () => {
  const data = new Uint8Array(2 * 100 * 3).fill(10);
  data[(20 * 2 + 1) * 3] = 200;
  assert.equal(contentHeight({ data, width: 2, height: 100, channels: 3 }), 53);

  data[(99 * 2 + 1) * 3] = 200;
  assert.equal(contentHeight({ data, width: 2, height: 100, channels: 3 }), 100);
});
