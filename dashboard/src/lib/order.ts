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

// The one way the dashboard puts a list in order, so a person finds a row by reading down (owner 2026-12-15:
// "things should be visually ordered"). Text sorts by the active language, ignoring case and accents, with
// numbers read as numbers: "Item 2" comes before "Item 10".

import { i18n } from '@/i18n';

const collators = new Map<string, Intl.Collator>();

// One collator per language; building one is the slow part of a compare.
function textCollator(locale: string): Intl.Collator {
  const known = collators.get(locale);

  if (known !== undefined)
    return known;

  const made = new Intl.Collator(locale, { sensitivity: 'base', numeric: true });

  collators.set(locale, made);

  return made;
}

// Two texts in the order of the active language (or the one given).
export function compareText(
  left: string,
  right: string,
  locale: string = i18n.global.locale.value,
): number {
  return textCollator(locale).compare(left, right);
}

// A comparator that orders rows by the text `read` gives.
export function byText<Row>(
  read: (row: Row) => string,
  locale?: string,
): (left: Row, right: Row) => number {
  return (left, right) => compareText(read(left), read(right), locale);
}

// A new list ordered by text; the input stays as it is.
export function sortedByText<Row>(
  rows: readonly Row[],
  read: (row: Row) => string,
  locale?: string,
): Row[] {
  return [...rows].sort(byText(read, locale));
}

type Moment = Date | string | number | null | undefined;

// A time as a number. A missing or unreadable time counts as the oldest.
function momentOf(value: Moment): number {
  if (value === null || value === undefined)
    return Number.NEGATIVE_INFINITY;

  const moment = value instanceof Date
    ? value.getTime()
    : new Date(value).getTime();

  return Number.isNaN(moment)
    ? Number.NEGATIVE_INFINITY
    : moment;
}

// A comparator that puts the newest row first, by the time `read` gives.
export function newestFirst<Row>(read: (row: Row) => Moment): (left: Row, right: Row) => number {
  return (left, right) => {
    const a = momentOf(read(left));
    const b = momentOf(read(right));

    // Two missing times are equal; subtracting two infinities would be NaN.
    return a === b
      ? 0
      : b - a;
  };
}

// A comparator that puts the row with the highest number first, by the number `read` gives.
export function highestFirst<Row>(read: (row: Row) => number): (left: Row, right: Row) => number {
  return (left, right) => read(right) - read(left);
}
