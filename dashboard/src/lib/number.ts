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

// The API sends an int32 as a number or a numeric string; an absent, empty or non-numeric value is null.
export function numberOrNull(value: number | string | null | undefined): number | null {
  if (value === null || value === undefined || value === '')
    return null;

  const parsed = Number(value);

  return Number.isFinite(parsed)
    ? parsed
    : null;
}

// A measure for a person to read: 2559.9359999 reads 2559.9, 1439.964 reads 1440.
export function toTenths(value: number): number {
  return Math.round(value * 10) / 10;
}

// The whole number in the reader's language: "1,234" in English, "1.234" in Dutch. In a component, n() from
// useI18n gives the same text.
export function formatNumber(value: number, locale: string): string {
  return new Intl.NumberFormat(locale).format(value);
}

const COMPACT_FROM = 1000;

// A count for a tight spot (a tile, an axis): exact under a thousand, short above it: 1234 reads "1.2k".
// <CountText> shows it with the exact number on hover.
export function formatCount(value: number, locale: string): string {
  if (Math.abs(value) < COMPACT_FROM)
    return formatNumber(value, locale);

  const format = new Intl.NumberFormat(locale, { notation: 'compact', maximumFractionDigits: 1 });

  // Intl writes a capital K, the sign for kelvin; a thousand is a small k.
  return format.format(value).replace('K', 'k');
}

const BYTES_PER_STEP = 1024;

const BYTE_STEPS = [
  ['gigabyte', BYTES_PER_STEP ** 3],
  ['megabyte', BYTES_PER_STEP ** 2],
  ['kilobyte', BYTES_PER_STEP],
  ['byte', 1],
] as const satisfies readonly (readonly [Intl.NumberFormatOptions['unit'], number])[];

// "3.2 MB", "2 GB": the biggest unit in which the size is at least one. Nothing reads "0 MB", not "0 byte".
export function formatBytes(bytes: number, locale: string): string {
  const [unit, size] = bytes === 0
    ? BYTE_STEPS[1]
    : BYTE_STEPS.find(([, stepSize]) => bytes >= stepSize) ?? BYTE_STEPS[3];

  return new Intl.NumberFormat(locale, {
    style: 'unit',
    unit,
    unitDisplay: 'short',
    maximumFractionDigits: 1,
  }).format(bytes / size);
}
