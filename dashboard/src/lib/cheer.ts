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

// The words of a cheer, named the way its platform names it. The server sends every platform's paid support
// as one cheer: Twitch Bits, Kick Kicks and a YouTube Super Chat or Super Sticker.

export type Cheer = {
  platform: string;
  // Bits or Kicks. For YouTube it is the money in cents, which is never printed as a count.
  count: number | null;
  // The price as YouTube writes it ("$5.00"); null when the data does not carry it.
  price: string | null;
  // Only a Super Sticker comes with a picture.
  sticker: boolean;
};

export type CheerKind = 'bits' | 'kicks' | 'superChat' | 'superSticker';

export type CheerWords = {
  kind: CheerKind;
  labelKey: string;
  // The words between the person and the amount: "cheered", "sent a Super Chat of".
  verbKey: string;
  // The amount that stands apart on its own, or null when the data names none.
  amount: { key: 'bits' | 'kicks' | 'price'; value: number | string } | null;
  // The whole deed as one sentence ("Sent 100 Kicks"), or null when the data names too little for one.
  rowKey: string | null;
  // What the sentences name: the count of Bits or Kicks, or the price of a Super Chat.
  params: { count?: number; amount?: string };
};

// A Super Chat or a Super Sticker: money, not a count of anything.
export function isMoney(kind: CheerKind): boolean {
  return kind === 'superChat' || kind === 'superSticker';
}

function moneyWords(kind: 'superChat' | 'superSticker', price: string | null) {
  const form = price === null
    ? `${kind}Unpriced`
    : kind;

  return {
    kind,
    labelKey: `cheer.label.${kind}`,
    verbKey: `cheer.verb.${form}`,
    amount: price === null
      ? null
      : { key: 'price', value: price },
    rowKey: `cheer.row.${form}`,
    params: price === null
      ? {}
      : { amount: price },
  } as const satisfies CheerWords;
}

function countWords(kind: 'bits' | 'kicks', count: number | null) {
  return {
    kind,
    labelKey: `cheer.label.${kind}`,
    verbKey: `cheer.verb.${kind}`,
    amount: count === null
      ? null
      : { key: kind, value: count },
    rowKey: count === null
      ? null
      : `cheer.row.${kind}`,
    params: count === null
      ? {}
      : { count },
  } as const satisfies CheerWords;
}

export function cheerWords(cheer: Cheer): CheerWords {
  if (cheer.platform === 'youtube')
    return moneyWords(
      cheer.sticker
        ? 'superSticker'
        : 'superChat',
      cheer.price,
    );

  return countWords(
    cheer.platform === 'kick'
      ? 'kicks'
      : 'bits',
    cheer.count,
  );
}
