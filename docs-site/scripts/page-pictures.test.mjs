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
const sizes = { shot: { size: [2048, 1000], phone: [780, 1400] }, wideOnly: { size: [1600, 900] } };
const entry = { picture: 'shot', crop: [30, 100, 1200, 500], phone: [200, 600], alt: 'A page.', caption: 'The page.' };
const names = (tree) => tree.children.map((node) => node.name ?? node.type);
const attributesOf = (picture) => {
  const tree = { type: 'root', children: [] };
  addPictures(tree, 'page', [picture], sizes);
  return Object.fromEntries(tree.children[0].attributes.map(({ name, value }) => [name, value]));
};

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
});

test('the page shows the crop at half its pixels, and the full screen is there for a click', () => {
  assert.deepEqual(attributesOf(entry), {
    id: 'full-shot',
    alt: 'A page.',
    caption: 'The page.',
    src: '/pictures/shot-30-100-1200-500.webp',
    width: '600',
    height: '250',
    phone: '/pictures/shot.phone-0-200-780-600.webp',
    phoneWidth: '390',
    phoneHeight: '300',
    full: '/pictures/shot.webp',
    fullWidth: '2048',
    fullHeight: '1000',
    fullPhone: '/pictures/shot.phone.webp',
    fullPhoneWidth: '780',
    fullPhoneHeight: '1400',
  });
});

test('a picture without a wide crop shows its phone crop on every screen', () => {
  const { crop, ...phoneOnly } = entry;
  const attributes = attributesOf(phoneOnly);
  assert.equal(attributes.src, '/pictures/shot.phone-0-200-780-600.webp');
  assert.equal(attributes.phone, undefined);
  assert.equal(attributes.full, '/pictures/shot.webp');
});

test('a phone picture that is switched off is used nowhere', () => {
  const attributes = attributesOf({ ...entry, phone: false });
  assert.deepEqual([attributes.phone, attributes.fullPhone], [undefined, undefined]);
});

test('a missing crop, or one outside the picture, stops the build', () => {
  const { crop, phone, ...none } = entry;
  assert.throws(() => attributesOf(none), /needs a crop/);
  assert.throws(() => attributesOf({ ...entry, phone: undefined }), /needs a phone crop/);
  assert.throws(() => attributesOf({ ...entry, crop: [1000, 0, 1200, 500] }), /outside the picture/);
  assert.throws(() => attributesOf({ ...entry, phone: [1000, 600] }), /outside the picture/);
  assert.throws(() => attributesOf({ ...entry, picture: 'wideOnly' }), /has no phone picture/);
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
