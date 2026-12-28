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

// What stands in the place of a value the bot does not have.
export const DASH = '–';

// A readable name from a key the bot sent without label words: "fontSize" -> "Font size",
// "send_message" -> "Send message".
export function humanize(key: string): string {
  const words = key
    .replace(/([a-z0-9])([A-Z])/g, '$1 $2')
    .replace(/[_.:-]+/g, ' ')
    .trim()
    .toLowerCase();

  return capitalized(words);
}

export function capitalized(words: string): string {
  return words.charAt(0).toUpperCase() + words.slice(1);
}

// The server may spell an end state either way; the translation tables have one key for it.
export function statusKey(status: string): string {
  // cspell:disable-next-line -- the server's status word
  return status.toLowerCase().replace('cancelled', 'canceled');
}

// The same words with no-break spaces, so they always stay together on one line.
export function unbroken(words: string): string {
  return words.replaceAll(' ', '\u00A0');
}

// "Name: value" lines to a name/value map. A blank line is skipped; a line with no colon or no name is
// returned in `invalid` so the caller can say so instead of dropping it.
export function parseHeaderLines(text: string) {
  const headers: Record<string, string> = {};
  const invalid: string[] = [];

  for (const raw of text.split('\n')) {
    const line = raw.trim();
    const colon = line.indexOf(':');

    if (line === '') continue;

    if (colon < 1) {
      invalid.push(line);
      continue;
    }

    headers[line.slice(0, colon).trim()] = line.slice(colon + 1).trim();
  }

  return { headers, invalid } as const satisfies {
    headers: Record<string, string>;
    invalid: string[];
  };
}

// A piece of a line of prose: plain text, a web address to open, or a web address to paste somewhere else.
export type LinkPart = {
  kind: 'text' | 'open' | 'paste';
  value: string;
};

// An address ends at a space, a quote, an angle bracket, or the slash of a self-closing tag ("/>").
const addressPattern = /https?:\/\/(?:(?!\/>)[^\s<>"'])+/g;
const addressTail = /[.,;:!?)\]]+$/;
const pasteAddressPath = /^https?:\/\/[^/]+\/api\//;

// A line of prose to its text and web address parts, in order. The punctuation that ends a sentence
// ("...dashboard.") belongs to the text after the address, not to the address.
export function splitLinks(line: string): LinkPart[] {
  const parts: LinkPart[] = [];
  let from = 0;

  for (const match of line.matchAll(addressPattern)) {
    const link = match[0].replace(addressTail, '');

    if (match.index > from) {
      parts.push({
        kind: 'text',
        value: line.slice(from, match.index),
      });
    }

    parts.push({
      kind: pasteAddressPath.test(link)
        ? 'paste'
        : 'open',
      value: link,
    });

    from = match.index + link.length;
  }

  if (from < line.length) {
    parts.push({
      kind: 'text',
      value: line.slice(from),
    });
  }

  return parts;
}

// A piece of a text: a hit of the query, or the text around it.
export type MatchPart = {
  text: string;
  match: boolean;
};

// A text split around every case-insensitive hit of a query, in order, so a view can mark the hits.
export function splitMatches(text: string, query: string): MatchPart[] {
  const needle = query.toLowerCase();
  const lower = text.toLowerCase();
  const parts: MatchPart[] = [];

  if (needle === '')
    return [{ text, match: false }];

  let from = 0;
  let hit = lower.indexOf(needle);

  while (hit !== -1) {
    if (hit > from) {
      parts.push({ text: text.slice(from, hit), match: false });
    }

    parts.push({ text: text.slice(hit, hit + needle.length), match: true });
    from = hit + needle.length;
    hit = lower.indexOf(needle, from);
  }

  if (from < text.length) {
    parts.push({ text: text.slice(from), match: false });
  }

  return parts.length > 0
    ? parts
    : [{ text, match: false }];
}

// Two letters for an avatar without a picture: "Stoney_Eagle" -> "ST".
export function initials(name: string): string {
  return name
    .replace(/[^A-Za-z0-9]/g, '')
    .slice(0, 2)
    .toUpperCase();
}
