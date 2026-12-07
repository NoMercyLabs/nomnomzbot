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

export type AssetKind = 'image' | 'audio';

// What a text setting links to: its key says it (qrImageUrl, startupSoundUrl), else the file ending of its value.
const KINDS = [
  {
    kind: 'image',
    key: /(image|picture)(url)?$/i,
    value: /^(https?:|\/).*\.(png|jpe?g|gif|webp|svg)$/i,
  },
  {
    kind: 'audio',
    key: /(sound|audio)url$/i,
    value: /^(https?:|\/).*\.(mp3|ogg|wav)$/i,
  },
] as const satisfies readonly {
  kind: AssetKind;
  key: RegExp;
  value: RegExp;
}[];

const MAX_NAME = 50;

export function assetKindOf(key: string, value: string): AssetKind | null {
  const file = withoutVersion(value);

  return KINDS.find((rule) => rule.key.test(key) || rule.value.test(file))?.kind ?? null;
}

// The bot adds ?v= to a file link so a replaced file loads again; a saved setting keeps the plain link.
export function withoutVersion(link: string): string {
  return link.replace(/\?.*$/, '');
}

// The name a person sees for an uploaded file: its file name without the ending.
export function assetTitle(fileName: string): string {
  return fileName.replace(/\.[^.]*$/, '');
}

function cleanName(fileName: string): string {
  return assetTitle(fileName)
    .replace(/[^A-Za-z0-9_-]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, MAX_NAME) || 'file';
}

// A file in a widget's code never takes another file's name: older versions of the code keep their own file.
export function uniqueAssetName(fileName: string): string {
  const random = crypto.getRandomValues(new Uint32Array(1))[0] ?? 0;
  const ending = `-${random.toString(16).padStart(8, '0')}`;

  return cleanName(fileName).slice(0, MAX_NAME - ending.length) + ending;
}

// An upload under a taken name replaces that file, so a new file gets the next free name.
export function freeAssetName(fileName: string, taken: readonly string[]): string {
  const base = cleanName(fileName);
  let name = base;

  for (let number = 2; taken.includes(name); number++) {
    const ending = `-${number}`;

    name = base.slice(0, MAX_NAME - ending.length) + ending;
  }

  return name;
}
