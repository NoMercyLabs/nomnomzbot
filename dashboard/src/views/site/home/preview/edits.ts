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

// What a visitor changed inside a preview. A preview runs the real dashboard page, so its switches, forms and
// delete buttons really send a request. The sample has no answer of its own for those: this keeps the change in
// memory instead, and lays it over what the sample says on the next read. It is gone when the page is closed.
import type { Json } from './fakeApi';

type Fields = { readonly [key: string]: Json };

const changed = new Map<string, Fields>();
const removed = new Set<string>();

// A record is found by the key its address ends in; a quote's address uses its number.
const recordKeys = ['id', 'number'] as const;

export function forgetEdits(): void {
  changed.clear();
  removed.clear();
}

function isFields(value: Json | undefined): value is Fields {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function isList(value: Json | undefined): value is readonly Json[] {
  return Array.isArray(value);
}

// One step up: a switch often has an address of its own under the record it belongs to (…/scripts/7/enabled).
function parentOf(path: string): string {
  return path.slice(0, path.lastIndexOf('/'));
}

export function keepEdit(method: string, path: string, sent: Json): void {
  if (method === 'DELETE') {
    removed.add(path);

    return;
  }

  if (method === 'POST' || !isFields(sent)) return;

  for (const at of [path, parentOf(path)]) {
    changed.set(at, { ...changed.get(at), ...sent });
  }
}

// Only fields the record already has, so a switch under a record changes that record and invents nothing.
function edited(path: string, record: Json): Json {
  const fields = changed.get(path);

  if (!fields || !isFields(record))
    return record;

  const known = Object.entries(fields).filter(([key]) => key in record);

  return { ...record, ...Object.fromEntries(known) };
}

function addressesOf(path: string, row: Json): string[] {
  if (!isFields(row))
    return [];

  return recordKeys.filter((key) => key in row).map((key) => `${path}/${String(row[key])}`);
}

function editedRow(path: string, row: Json): Json {
  return addressesOf(path, row).reduce((record, address) => edited(address, record), row);
}

function isKept(path: string, row: Json): boolean {
  return !addressesOf(path, row).some((address) => removed.has(address));
}

// The sample's answer to a read, with the visitor's changes laid over it.
export function withEdits(path: string, body: Json): Json {
  if (!isFields(body))
    return body;

  const { data } = body;

  if (isList(data)) {
    const rows = data.filter((row) => isKept(path, row)).map((row) => editedRow(path, row));

    return {
      ...body,
      data: rows,
      ...('total' in body
        ? { total: rows.length }
        : {}),
    };
  }

  return data === undefined
    ? body
    : { ...body, data: edited(path, data) };
}

// What the bot would send back for a change: the saved record, or what was sent when the sample has no record.
export function savedRecord(path: string, sent: Json, current: Json | undefined): Json {
  if (!isFields(current))
    return sent;

  const fields = isFields(sent)
    ? sent
    : {};

  return edited(path, { ...current, ...fields });
}
