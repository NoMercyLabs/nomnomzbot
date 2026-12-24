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

// Copies every picture named in src/lib/mdx/page-pictures.json to public/pictures, without the empty space at
// its bottom, cuts out the part each page shows, and writes the sizes the pages need. A picture comes from the dashboard's feature pictures, or
// from docs-site/pictures when only the guide uses it. A `.phone.webp` beside it is taken along.
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import sharp from 'sharp';
import { cropsOf } from '../src/lib/mdx/remark-page-pictures.ts';

const site = fileURLToPath(new URL('..', import.meta.url));
const sources = [join(site, 'pictures'), resolve(site, '../dashboard/public/showcase/features')];
const output = join(site, 'public/pictures');

// How far a color may be from the background before the row counts as content, and the space kept below it.
const tolerance = 10;
const margin = 32;
// Twice the widest column of the site (64rem), so a picture stays sharp on a dense screen.
const maxWidth = 2048;

/** The height of the picture without the rows at the bottom that hold only the background. */
export function contentHeight({ data, width, height, channels }) {
  const last = (height - 1) * width * channels;
  const background = [data[last], data[last + 1], data[last + 2]];

  for (let row = height - 1; row >= 0; row -= 1) {
    for (let column = 0; column < width; column += 1) {
      const at = (row * width + column) * channels;
      if (background.some((value, index) => Math.abs(data[at + index] - value) > tolerance)) {
        return Math.min(height, row + 1 + margin);
      }
    }
  }

  return height;
}

const save = (image, name) => image.webp({ quality: 88 }).toFile(join(output, `${name}.webp`));

/** Writes the whole picture and gives back its pixels, so the crops are cut from the same picture. */
async function copy(from, name) {
  const { data, info } = await sharp(from).raw().toBuffer({ resolveWithObject: true });
  const height = contentHeight({ data, ...info });

  const copied = await sharp(from)
    .extract({ left: 0, top: 0, width: info.width, height })
    .resize({ width: maxWidth, withoutEnlargement: true })
    .raw()
    .toBuffer({ resolveWithObject: true });
  await save(sharp(copied.data, { raw: copied.info }), name);

  return copied;
}

async function copyAll() {
  const pages = JSON.parse(readFileSync(join(site, 'src/lib/mdx/page-pictures.json'), 'utf8'));
  const placements = Object.values(pages).flat();
  const names = [...new Set(placements.map(({ picture }) => picture))].sort();

  rmSync(output, { recursive: true, force: true });
  mkdirSync(output, { recursive: true });

  const entries = await Promise.all(
    names.map(async (name) => {
      const folder = sources.find((source) => existsSync(join(source, `${name}.webp`)));
      if (!folder) throw new Error(`No picture "${name}.webp" in ${sources.join(' or ')}`);

      const phoneName = `${name}.phone`;
      const phoneFile = join(folder, `${phoneName}.webp`);
      const copies = {
        [name]: await copy(join(folder, `${name}.webp`), name),
        ...(existsSync(phoneFile) && { [phoneName]: await copy(phoneFile, phoneName) }),
      };
      const sizeOf = ({ info }) => [info.width, info.height];
      const sizes = {
        size: sizeOf(copies[name]),
        ...(copies[phoneName] && { phone: sizeOf(copies[phoneName]) }),
      };

      const crops = placements
        .filter(({ picture }) => picture === name)
        .flatMap((placement) => Object.values(cropsOf(placement, sizes)));
      // Two pages can show the same part, so each file is written once.
      const files = new Map(crops.map((crop) => [crop.src, crop]));
      for (const [src, { from, left, top, width, height }] of files) {
        const { data, info } = copies[from];
        await save(sharp(data, { raw: info }).extract({ left, top, width, height }), src);
      }

      return [name, sizes];
    }),
  );

  writeFileSync(join(output, 'sizes.json'), `${JSON.stringify(Object.fromEntries(entries), null, 2)}\n`);
  console.log(`Copied ${names.length} pictures for ${Object.keys(pages).length} pages.`);
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  await copyAll();
}
