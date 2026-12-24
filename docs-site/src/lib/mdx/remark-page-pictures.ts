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

import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { toString } from 'mdast-util-to-string';
import type { Root } from 'mdast';

export type PagePicture = {
  picture: string;
  alt: string;
  caption: string;
  /** The heading the picture belongs to. Without it, the picture closes the intro. */
  under?: string;
  /** The part the page shows: left, top, width and height in the copied picture. Without it, the phone crop is shown on every screen. */
  crop?: number[];
  /** The top and height of the part a phone shows, over the full width. `false` when the phone picture is of no use here. */
  phone?: number[] | false;
};

export type PictureSizes = Record<string, { size: number[]; phone?: number[] }>;

type Area = { src: string; width: number; height: number };
type Crop = Area & { from: string; left: number; top: number };

const contentRoot = 'src/content/reference/en/';

function cropOf(from: string, area: number[], [fullWidth, fullHeight]: number[]): Crop {
  const [left, top, width, height] = area;
  if (left + width > fullWidth || top + height > fullHeight) {
    throw new Error(`Crop ${area} of "${from}" lies outside the picture of ${fullWidth} by ${fullHeight}.`);
  }

  return { from, src: `${from}-${area.join('-')}`, left, top, width, height };
}

/** The parts to cut out of one picture. Every wrong or missing crop stops the build. */
export function cropsOf({ picture, crop, phone }: PagePicture, known: PictureSizes[string]): { wide?: Crop; phone?: Crop } {
  if (!crop && !phone) throw new Error(`Picture "${picture}" needs a crop.`);
  if (phone && !known.phone) throw new Error(`Picture "${picture}" has no phone picture to crop.`);
  if (known.phone && phone === undefined) throw new Error(`Picture "${picture}" needs a phone crop, or false.`);

  return {
    ...(crop && { wide: cropOf(picture, crop, known.size) }),
    ...(phone &&
      known.phone && {
        phone: cropOf(`${picture}.phone`, [0, phone[0], known.phone[0], phone[1]], known.phone),
      }),
  };
}

/** Three attributes for one picture file: its address, width and height. */
function fileAttributes(name: string, { src, width, height }: Area, scale = 1) {
  const sizeName = (side: string) => (name === 'src' ? side.toLowerCase() : `${name}${side}`);
  return {
    [name]: `/pictures/${src}.webp`,
    [sizeName('Width')]: Math.round(width * scale),
    [sizeName('Height')]: Math.round(height * scale),
  };
}

function readJson<T>(path: string): T {
  return JSON.parse(readFileSync(join(process.cwd(), path), 'utf8'));
}

function placeOf(tree: Root, { picture, under }: PagePicture, slug: string): number {
  const nodes = tree.children;

  if (!under) {
    const first = nodes.findIndex((node) => node.type === 'heading');
    return first === -1 ? nodes.length : first;
  }

  const heading = nodes.findIndex((node) => node.type === 'heading' && toString(node) === under);
  if (heading === -1) {
    throw new Error(`${slug}: picture "${picture}" belongs under "${under}", but the page has no such heading.`);
  }

  return nodes[heading + 1]?.type === 'paragraph' ? heading + 2 : heading + 1;
}

/** Adds the pictures of one page to its tree. */
export function addPictures(tree: Root, slug: string, pictures: PagePicture[], sizes: PictureSizes): void {
  for (const entry of pictures) {
    const known = sizes[entry.picture];
    if (!known) throw new Error(`${slug}: picture "${entry.picture}" is not copied. Run "yarn pictures".`);

    const { picture } = entry;
    const { wide, phone } = cropsOf(entry, known);
    const [width, height] = known.size;
    const attributes = {
      id: `full-${picture}`,
      alt: entry.alt,
      caption: entry.caption,
      // Half the pixels, so the crop stays sharp on a dense screen.
      ...fileAttributes('src', (wide ?? phone)!, 0.5),
      ...(wide && phone && fileAttributes('phone', phone, 0.5)),
      ...fileAttributes('full', { src: picture, width, height }),
      ...(phone &&
        known.phone &&
        fileAttributes('fullPhone', { src: `${picture}.phone`, width: known.phone[0], height: known.phone[1] })),
    };

    const screenshot: any = {
      type: 'mdxJsxFlowElement',
      name: 'Screenshot',
      attributes: Object.entries(attributes).map(([name, value]) => ({
        type: 'mdxJsxAttribute',
        name,
        value: String(value),
      })),
      children: [],
    };
    tree.children.splice(placeOf(tree, entry, slug), 0, screenshot);
  }
}

/** Remark plugin: puts the pictures of page-pictures.json on their pages. */
export function remarkPagePictures() {
  return (tree: Root, file: { path?: string }) => {
    const path = (file.path ?? '').replaceAll('\\', '/');
    const start = path.lastIndexOf(contentRoot);
    if (start === -1) return;

    const slug = path.slice(start + contentRoot.length).replace(/\.mdx$/, '');
    const pictures = readJson<Record<string, PagePicture[]>>('src/lib/mdx/page-pictures.json')[slug];
    if (!pictures) return;

    addPictures(tree, slug, pictures, readJson<PictureSizes>('public/pictures/sizes.json'));
  };
}
