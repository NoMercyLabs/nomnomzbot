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

import { describe, expect, it } from 'vitest';

import { centsAsMoney, tipAsMoney } from '@/lib/money';
import { formatBytes, formatCount, toTenths } from '@/lib/number';
import { formatSpan } from '@/lib/time';

describe('formatCount', () => {
  it('is exact under a thousand and short above it, in the reader language', () => {
    expect(formatCount(999, 'en')).toBe('999');
    expect(formatCount(1234, 'en')).toBe('1.2k');
    expect(formatCount(54_431, 'en')).toBe('54.4k');
    expect(formatCount(1234, 'nl')).toMatch(/^1,2\sk$|^1,2k$/);
  });
});

describe('money', () => {
  it('reads a billing amount in yen as whole yen and one in euros as cents', () => {
    expect(centsAsMoney(500, 'JPY', 'en')).toBe('¥500');
    expect(centsAsMoney('500', 'jpy', 'en')).toBe('¥500');
    expect(centsAsMoney(1250, 'EUR', 'en')).toBe('€12.50');
  });

  it('reads a tip in yen from the hundredths the bot stores', () => {
    expect(tipAsMoney(50_000, 'JPY', 'en')).toBe('¥500');
  });
});

describe('toTenths', () => {
  it('drops float noise and keeps one decimal at most', () => {
    expect(toTenths(2559.9359999)).toBe(2559.9);
    expect(toTenths(1439.964)).toBe(1440);
    expect(toTenths(434.5)).toBe(434.5);
    expect(toTenths(-85.04)).toBe(-85);
  });
});

describe('formatBytes', () => {
  it('picks the biggest unit in which the size is at least one', () => {
    expect(formatBytes(3_394_022, 'en')).toBe('3.2 MB');
    expect(formatBytes(2_147_483_648, 'en')).toBe('2 GB');
    expect(formatBytes(2048, 'en')).toBe('2 kB');
    expect(formatBytes(12, 'en')).toBe('12 byte');
  });

  it('reads zero in megabytes', () => {
    expect(formatBytes(0, 'en')).toBe('0 MB');
  });
});

describe('formatSpan', () => {
  it('picks the biggest unit in which the span is at least one', () => {
    expect(formatSpan(1_800_000, 'en')).toBe('30 min');
    expect(formatSpan(90_000, 'en')).toBe('1.5 min');
    expect(formatSpan(7_200_000, 'en')).toBe('2 hr');
    expect(formatSpan(500, 'en')).toBe('500 ms');
  });

  it('reads zero in minutes', () => {
    expect(formatSpan(0, 'en')).toBe('0 min');
  });
});
