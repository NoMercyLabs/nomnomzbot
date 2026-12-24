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
};

export type PictureSizes = Record<string, { size: number[]; phone?: number[] }>;

const contentRoot = 'src/content/reference/en/';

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

    const [width, height] = known.size;
    const attributes = {
      src: `/pictures/${entry.picture}.webp`,
      width,
      height,
      alt: entry.alt,
      caption: entry.caption,
      ...(known.phone && {
        phone: `/pictures/${entry.picture}.phone.webp`,
        phoneWidth: known.phone[0],
        phoneHeight: known.phone[1],
      }),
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
