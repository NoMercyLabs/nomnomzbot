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

const hex = (byte: number): string =>
  byte.toString(16).padStart(2, '0');

// A version 4 id from random bytes, for a page that is not secure.
function idFromBytes(): string {
  const bytes = crypto.getRandomValues(new Uint8Array(16));

  bytes[6] = (bytes[6]! & 0x0f) | 0x40;
  bytes[8] = (bytes[8]! & 0x3f) | 0x80;

  const text = Array.from(bytes, hex).join('');

  return [
    text.slice(0, 8),
    text.slice(8, 12),
    text.slice(12, 16),
    text.slice(16, 20),
    text.slice(20),
  ].join('-');
}

const guid = /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;
const ulidDigits = '0123456789ABCDEFGHJKMNPQRSTVWXYZ';

// The API names its own rows by ULID, but an id kept inside an action's settings is stored as a GUID. Both are the
// same 128 bits; this gives the ULID, and any other text as it is.
export function toUlid(id: string): string {
  if (!guid.test(id))
    return id;

  const bits = BigInt(`0x${id.replaceAll('-', '')}`);

  return Array.from({ length: 26 }, (_, index) =>
    ulidDigits[Number((bits >> BigInt((25 - index) * 5)) & 31n)]).join('');
}

// crypto.randomUUID exists only on https and localhost; a dashboard on plain http still needs ids.
export function newId(): string {
  if (typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }

  return idFromBytes();
}
