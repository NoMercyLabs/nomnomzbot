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

// An image, sound or font in a widget project: one line, `nnz-asset:<link>`, that points at the channel's stored file.
// An import of it gives the link. The bot's build reads the same line (server ProjectMediaFile.cs).

export type MediaKind = 'image' | 'audio' | 'font';

const KIND_BY_EXTENSION = {
  png: 'image',
  jpg: 'image',
  jpeg: 'image',
  gif: 'image',
  webp: 'image',
  svg: 'image',
  mp3: 'audio',
  ogg: 'audio',
  wav: 'audio',
  woff2: 'font',
  woff: 'font',
  ttf: 'font',
  otf: 'font',
} as const satisfies Record<string, MediaKind>;

const PREFIX = 'nnz-asset:';
const POINTER = /^nnz-asset:(\/api\/v1\/assets\/file\/[0-9a-f-]{36}\/[\w-]{1,50})\s*$/i;

function isMediaExtension(extension: string): extension is keyof typeof KIND_BY_EXTENSION {
  return Object.hasOwn(KIND_BY_EXTENSION, extension);
}

export function mediaKindOf(path: string): MediaKind | null {
  const extension = /\.([^./]+)$/.exec(path)?.[1]?.toLowerCase() ?? '';

  return isMediaExtension(extension)
    ? KIND_BY_EXTENSION[extension]
    : null;
}

/** The project file's text for a stored file; the link's `?v=` is dropped. */
export function mediaPointer(link: string): string {
  return `${PREFIX}${link.replace(/\?.*$/, '')}\n`;
}

/** The stored file's link, or null when the text points at none. */
export function mediaLink(content: string): string | null {
  return POINTER.exec(content)?.[1] ?? null;
}

/** Every stored file of a project by its path: what `NomNomz.asset(path)` reads in the preview. */
export function mediaLinks(files: Readonly<Record<string, string>>): Record<string, string> {
  return Object.fromEntries(Object.entries(files).flatMap(([path, content]) => {
    const link = mediaKindOf(path) && mediaLink(content);

    return link
      ? [[path, link]]
      : [];
  }));
}

/** What the Add files dialog offers. */
export const MEDIA_ACCEPT = Object.keys(KIND_BY_EXTENSION)
  .map((extension) => `.${extension}`)
  .join(',');

/** Types `import qr from './assets/qr.png'` as a string in the editor. */
export const MEDIA_DECLARATIONS = Object.keys(KIND_BY_EXTENSION)
  .map((extension) => `declare module '*.${extension}' {\n  const link: string;\n  export default link;\n}\n`)
  .join('');
