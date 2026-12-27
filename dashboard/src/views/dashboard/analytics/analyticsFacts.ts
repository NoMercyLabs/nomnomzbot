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

import { getLocalTimeZone, parseDate, type CalendarDate } from '@internationalized/date';

import {
  ANALYTICS_RANGES,
  rangeDates,
  type AnalyticsDay,
  type AnalyticsRange,
  type MonthlyChatters,
  type StreamRow,
} from '@/api/analytics';
import type { ChartRow } from '@/components/layout/ChartPanel.vue';
import { formatTime } from '@/lib/time';

export type TopCategory = {
  name: string;
  seconds: number;
  streams: number;
};

function seconds(row: StreamRow): number {
  return Number(row.durationSeconds ?? 0);
}

export function liveSeconds(rows: readonly StreamRow[]): number {
  return rows.reduce((total: number, row) => total + seconds(row), 0);
}

// The chat of the streams that have a length, so it can be set against their live time.
export function streamLines(rows: readonly StreamRow[]): number {
  return rows
    .filter((row) => seconds(row) > 0)
    .reduce((total: number, row) => total + Number(row.totalMessages), 0);
}

export function averageSeconds(rows: readonly StreamRow[]): number {
  return rows.length === 0
    ? 0
    : liveSeconds(rows) / rows.length;
}

// The category the channel spent the most live time in; a stream without one is not counted.
export function topCategory(rows: readonly StreamRow[]): TopCategory | null {
  const byName = new Map<string, TopCategory>();

  for (const row of rows) {
    if (!row.gameName) continue;

    const known = byName.get(row.gameName) ?? {
      name: row.gameName,
      seconds: 0,
      streams: 0,
    };

    byName.set(row.gameName, {
      ...known,
      seconds: known.seconds + seconds(row),
      streams: known.streams + 1,
    });
  }

  const longest = [...byName.values()]
    .sort((a: TopCategory, b: TopCategory) => b.seconds - a.seconds);

  return longest[0] ?? null;
}

type Slot = {
  at: Date;
  total: number;
};

// Every calendar day of the range, oldest first.
function calendarDays(range: AnalyticsRange): CalendarDate[] {
  const first = parseDate(rangeDates(range).from);

  return Array.from(Array(ANALYTICS_RANGES[range]).keys(), (at: number) =>
    first.add({ days: at }));
}

// One slot per calendar day of the range. A day without a row counts as 0, so every series lines up by date.
// A year is too many bars, so 12 months shows one slot per month. A month is the sum of its days, which is
// right for events such as follows and wrong for people: perMonth takes those.
export function perPeriod(
  days: readonly AnalyticsDay[],
  range: AnalyticsRange,
  value: (day: AnalyticsDay) => number,
  locale: string,
): ChartRow[] {
  const byDate = new Map<string, number>();

  for (const day of days) {
    const key = day.activityDate.slice(0, 10);

    byDate.set(key, (byDate.get(key) ?? 0) + value(day));
  }

  const zone = getLocalTimeZone();
  const slots = calendarDays(range).map((date) => ({
    at: date.toDate(zone),
    total: byDate.get(date.toString()) ?? 0,
  }) as const satisfies Slot);

  if (range !== 'r365') {
    return slots.map((slot) => ({
      period: slot.at,
      value: slot.total,
    }));
  }

  const months = new Map<string, number>();

  for (const slot of slots) {
    const month = formatTime(slot.at, 'monthYearShort', locale);

    months.set(month, (months.get(month) ?? 0) + slot.total);
  }

  return [...months].map(([period, total]) => ({ period, value: total }));
}

// The year chart of chatters: the server counts each person once a month. A month without a row counts as 0.
export function perMonth(months: readonly MonthlyChatters[], locale: string): ChartRow[] {
  const counted = new Map(months.map((row) => [row.month.slice(0, 7), Number(row.uniqueChatters)]));
  const zone = getLocalTimeZone();
  const slots = new Map<string, number>();

  for (const date of calendarDays('r365')) {
    const month = formatTime(date.toDate(zone), 'monthYearShort', locale);

    const key = date.toString().slice(0, 7);

    slots.set(month, counted.get(key) ?? 0);
  }

  return [...slots].map(([period, value]) => ({ period, value }));
}
