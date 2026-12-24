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
// its bottom, and writes the sizes the pages need. A picture comes from the dashboard's feature pictures, or
// from docs-site/pictures when only the guide uses it. A `.phone.webp` beside it is taken along.
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import sharp from 'sharp';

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

async function copy(from, name) {
  const { data, info } = await sharp(from).raw().toBuffer({ resolveWithObject: true });
  const height = contentHeight({ data, ...info });

  const written = await sharp(from)
    .extract({ left: 0, top: 0, width: info.width, height })
    .resize({ width: maxWidth, withoutEnlargement: true })
    .webp({ quality: 88 })
    .toFile(join(output, `${name}.webp`));

  return [written.width, written.height];
}

async function copyAll() {
  const pages = JSON.parse(readFileSync(join(site, 'src/lib/mdx/page-pictures.json'), 'utf8'));
  const names = [...new Set(Object.values(pages).flat().map(({ picture }) => picture))].sort();

  mkdirSync(output, { recursive: true });

  const entries = await Promise.all(
    names.map(async (name) => {
      const folder = sources.find((source) => existsSync(join(source, `${name}.webp`)));
      if (!folder) throw new Error(`No picture "${name}.webp" in ${sources.join(' or ')}`);

      const phone = join(folder, `${name}.phone.webp`);
      return [
        name,
        {
          size: await copy(join(folder, `${name}.webp`), name),
          ...(existsSync(phone) && { phone: await copy(phone, `${name}.phone`) }),
        },
      ];
    }),
  );

  writeFileSync(join(output, 'sizes.json'), `${JSON.stringify(Object.fromEntries(entries), null, 2)}\n`);
  console.log(`Copied ${names.length} pictures for ${Object.keys(pages).length} pages.`);
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  await copyAll();
}
