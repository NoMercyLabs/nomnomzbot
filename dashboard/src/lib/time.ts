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

import { useLocalStorage } from '@vueuse/core';

import { keysOf, merge } from '@/lib/array';
import { unbroken } from '@/lib/text';

// The clock every time on screen uses, kept on this device: the one the language would pick, or always 12 or
// 24 hours, which it is without a choice. The chat Display panel sets it.
export type ClockHours = 'language' | '12' | '24';

// A clock picked in chat before the other pages read it counts before Chat is opened. Only read here.
const chatDisplay = useLocalStorage<{ timestamps?: ClockHours | 'off' }>('nnz.chat.display', {}, {
  writeDefaults: false,
});
const inChat = chatDisplay.value.timestamps;

export const clockHours = useLocalStorage<ClockHours>(
  'nnz.clock.hours',
  inChat && inChat !== 'off'
    ? inChat
    : '24',
);

const CLOCK_OPTIONS = {
  language: {},
  12: { hourCycle: 'h12' },
  24: { hourCycle: 'h23' },
} as const satisfies Record<ClockHours, Intl.DateTimeFormatOptions>;

const UNITS = [
  ['day', 86_400],
  ['hour', 3_600],
  ['minute', 60],
  ['second', 1],
] as const satisfies readonly (readonly [Intl.NumberFormatOptions['unit'], number])[];

// A length in its largest whole unit, in the reader's language: "45 sec", "10 min", "14 days".
export function formatLength(seconds: number, locale: string): string {
  const [unit, size] = UNITS.find(([, unitSeconds]) => seconds >= unitSeconds) ?? UNITS[3];
  const format = new Intl.NumberFormat(locale, {
    style: 'unit',
    unit,
    unitDisplay: 'short',
  });

  return format.format(Math.round(seconds / size));
}

// How long a run or a step took: "350 ms" under a second, "1.2 sec" from there on.
export function durationText(milliseconds: number, locale: string): string {
  const short = milliseconds < 1000;
  const format = new Intl.NumberFormat(locale, {
    style: 'unit',
    unit: short
      ? 'millisecond'
      : 'second',
    unitDisplay: 'short',
    maximumFractionDigits: short
      ? 0
      : 1,
  });

  return format.format(short
    ? milliseconds
    : milliseconds / 1000);
}

// A stream length in hours and minutes: "6 hr 46 min", "45 min" under an hour. Only full minutes count.
export function hoursMinutes(seconds: number, locale: string): string {
  const minutes = Math.floor(seconds / 60);
  const hours = Math.floor(minutes / 60);
  const unit = (value: number, name: 'hour' | 'minute'): string =>
    new Intl.NumberFormat(locale, {
      style: 'unit',
      unit: name,
      unitDisplay: 'short',
    }).format(value);

  if (hours === 0)
    return unit(minutes, 'minute');

  if (minutes % 60 === 0)
    return unit(hours, 'hour');

  return `${unit(hours, 'hour')} ${unit(minutes % 60, 'minute')}`;
}

const DAY_SECONDS = 86_400;

// How long something has been running: "3 days 4 hr" from a day on, else hours and minutes.
export function uptimeText(seconds: number, locale: string): string {
  const hours = Math.floor((seconds % DAY_SECONDS) / 3600);

  if (seconds < DAY_SECONDS)
    return hoursMinutes(seconds, locale);

  const days = daysText(Math.floor(seconds / DAY_SECONDS), locale);

  return hours === 0
    ? days
    : `${days} ${hoursMinutes(hours * 3600, locale)}`;
}

// "1 day", "7 days", with the whole word.
function daysText(days: number, locale: string): string {
  return new Intl.NumberFormat(locale, {
    style: 'unit',
    unit: 'day',
    unitDisplay: 'long',
  }).format(days);
}

// A length as a field shows it, a form parseLength reads back: "4:30", "60:00", "1 day" for whole days, and
// "25:00:00" for more than a day that is not a whole number of days.
export function typedLength(seconds: number, locale: string): string {
  const total = Math.max(0, Math.floor(seconds));

  if (total < DAY_SECONDS)
    return `${Math.floor(total / 60)}:${twoDigits(total % 60)}`;

  return total % DAY_SECONDS === 0
    ? daysText(total / DAY_SECONDS, locale)
    : clockLength(total);
}

// What a person types for a length: "4:30", "1:30:00", "2d", "2 days" (in the language on screen), or bare
// digits, which are minutes unless the field says they are seconds. Anything else is NaN.
export function parseLength(text: string, locale: string, secondsPerBare = 60): number {
  const trimmed = text.trim().toLowerCase();
  const clock = /^(?:(\d+):(?=\d\d:))?(\d+):([0-5]\d)$/.exec(trimmed);

  if (clock)
    return Number(clock[1] ?? 0) * 3600 + Number(clock[2]) * 60 + Number(clock[3]);

  if (/^\d+$/.test(trimmed))
    return Number(trimmed) * secondsPerBare;

  const days = Number.parseInt(trimmed, 10);
  const isDays = /^\d+\s*d$/.test(trimmed) || trimmed === daysText(days, locale).toLowerCase();

  return isDays
    ? days * DAY_SECONDS
    : Number.NaN;
}

// The timeout lengths every timeout menu offers, in seconds: 1 minute, 10 minutes, 1 hour, 1 day.
export const TIMEOUT_LENGTHS = [60, 600, 3600, 86400] as const satisfies readonly number[];

function twoDigits(value: number): string {
  return String(value).padStart(2, '0');
}

function localDate(moment: Date): string {
  const month = twoDigits(moment.getMonth() + 1);

  return `${moment.getFullYear()}-${month}-${twoDigits(moment.getDate())}`;
}

// A moment as "10:47 PM" on the same local day as `now`, else "Oct 14, 1:05 AM" in the reader's language and
// clock (the year only when it is not this year); empty when unreadable.
export function clockTime(iso: string | undefined, now: Date, locale: string): string {
  const moment = new Date(iso ?? '');

  if (Number.isNaN(moment.getTime()))
    return '';

  const clock = formatTime(moment, 'time', locale);

  if (localDate(moment) === localDate(now))
    return clock;

  const variant = moment.getFullYear() === now.getFullYear()
    ? 'dateShort'
    : 'date';

  return `${formatTime(moment, variant, locale)}, ${clock}`;
}

const AGO_UNITS = [
  ['year', 31_536_000],
  ['month', 2_592_000],
  ['week', 604_800],
  ['day', 86_400],
  ['hour', 3_600],
  ['minute', 60],
] as const satisfies readonly (readonly [Intl.RelativeTimeFormatUnit, number])[];

// A past moment as "3 days ago" in its largest whole unit, in the reader's language; empty when unreadable.
export function agoText(iso: string | undefined, now: Date, locale: string): string {
  const moment = new Date(iso ?? '');

  if (Number.isNaN(moment.getTime()))
    return '';

  const elapsed = (now.getTime() - moment.getTime()) / 1000;
  const seconds = Math.max(0, Math.round(elapsed));
  const [unit, size] = AGO_UNITS.find(([, unitSeconds]) => seconds >= unitSeconds) ?? ['minute', 60];
  const format = new Intl.RelativeTimeFormat(locale, { numeric: 'auto' });

  return format.format(-Math.floor(seconds / size), unit);
}

// A moment as a short date in the reader's language: "Mar 4, 2020".
export function shortDate(iso: string, locale: string): string {
  return formatTime(iso, 'date', locale);
}

// The viewer's own time zone name, as the API takes it: "Europe/Amsterdam".
export function localTimeZone(): string {
  return Intl.DateTimeFormat().resolvedOptions().timeZone;
}

const MINUTE_MS = 60_000;

// The value a datetime-local input shows for a moment: the viewer's own clock, to the minute, no zone.
export function toLocalInput(iso: string | null | undefined): string {
  if (!iso)
    return '';

  const moment = new Date(iso);
  const shifted = new Date(moment.getTime() - moment.getTimezoneOffset() * MINUTE_MS);

  return shifted.toISOString().slice(0, 16);
}

// The moment a datetime-local value means on the viewer's clock, as the ISO text the API takes.
export function fromLocalInput(value: string): string {
  return new Date(value).toISOString();
}

// The same moment N calendar months later, in UTC. A day the target month lacks becomes its last day
// (Jan 31 + 1 month = Feb 28), the same rule the server applies, so a preview names the date it will store.
export function addMonths(from: Date, months: number): Date {
  const target = new Date(from.getTime());
  const day = target.getUTCDate();

  target.setUTCDate(1);
  target.setUTCMonth(target.getUTCMonth() + months);

  // Day 0 of the next month is the last day of this one.
  const monthEnd = Date.UTC(target.getUTCFullYear(), target.getUTCMonth() + 1, 0);
  const lastDay = new Date(monthEnd).getUTCDate();

  target.setUTCDate(Math.min(day, lastDay));

  return target;
}

// Whole minutes between two ISO moments.
export function minutesBetween(startIso: string, endIso: string): number {
  return Math.round((new Date(endIso).getTime() - new Date(startIso).getTime()) / MINUTE_MS);
}

export type TimeValue = Date | string | number | null | undefined;

// Every look a moment can have on screen. Add a look here; never build a formatter at a call site.
const DATE_VARIANTS = {
  date: { dateStyle: 'medium' },
  dateShort: { day: 'numeric', month: 'short' },
  weekdayDate: {
    weekday: 'short',
    day: 'numeric',
    month: 'short',
  },
  time: { hour: 'numeric', minute: '2-digit' },
  timeSeconds: {
    hour: 'numeric',
    minute: '2-digit',
    second: '2-digit',
  },
  dateTime: { dateStyle: 'medium', timeStyle: 'short' },
  dateTimeShort: {
    day: 'numeric',
    month: 'short',
    hour: 'numeric',
    minute: '2-digit',
  },
  dateTimeFull: { dateStyle: 'long', timeStyle: 'medium' },
  weekday: { weekday: 'long' },
  weekdayShort: { weekday: 'short' },
  hour: { hour: 'numeric' },
  weekdayTime: {
    weekday: 'short',
    hour: 'numeric',
    minute: '2-digit',
  },
  monthYear: { month: 'long', year: 'numeric' },
  monthYearShort: { month: 'short', year: 'numeric' },
} as const satisfies Record<string, Intl.DateTimeFormatOptions>;

// `relative` and `iso` read a moment; `duration` and `durationClock` read a length in seconds.
const OTHER_VARIANTS = ['relative', 'iso', 'duration', 'durationClock'] as const;

export type TimeVariant = keyof typeof DATE_VARIANTS | (typeof OTHER_VARIANTS)[number];

// Every variant, built from the tables above so a new look cannot be left out of the composables.
export const TIME_VARIANTS: readonly TimeVariant[] = merge(keysOf(DATE_VARIANTS), OTHER_VARIANTS);

const RELATIVE_UNITS = [
  ['year', 31_536_000],
  ['month', 2_592_000],
  ['week', 604_800],
  ['day', 86_400],
  ['hour', 3_600],
  ['minute', 60],
  ['second', 1],
] as const satisfies readonly (readonly [Intl.RelativeTimeFormatUnit, number])[];

const dateFormats = new Map<string, Intl.DateTimeFormat>();
const relativeFormats = new Map<string, Intl.RelativeTimeFormat>();

function dateFormat(locale: string, variant: keyof typeof DATE_VARIANTS): Intl.DateTimeFormat {
  const key = `${locale}|${variant}|${clockHours.value}`;
  const cached = dateFormats.get(key);

  if (cached)
    return cached;

  const made = new Intl.DateTimeFormat(locale, {
    ...DATE_VARIANTS[variant],
    ...CLOCK_OPTIONS[clockHours.value],
  });

  dateFormats.set(key, made);

  return made;
}

const DAY_PARTS = new Set<Intl.DateTimeFormatPartTypes>(['weekday', 'day', 'month', 'year']);

// A date stays together on one line; a line may still break between the date and the time.
function dateText(format: Intl.DateTimeFormat, moment: Date): string {
  const parts = format.formatToParts(moment);
  const isDay = parts.map((part) => DAY_PARTS.has(part.type));
  const dateParts = parts.slice(isDay.indexOf(true), isDay.lastIndexOf(true) + 1);
  const date = dateParts.map((part) => part.value).join('');

  return format.format(moment).replace(date, unbroken(date));
}

function relativeFormat(locale: string): Intl.RelativeTimeFormat {
  const cached = relativeFormats.get(locale);

  if (cached)
    return cached;

  const made = new Intl.RelativeTimeFormat(locale, { numeric: 'auto' });

  relativeFormats.set(locale, made);

  return made;
}

// The moment a value means, or null when it is empty or unreadable.
export function toMoment(value: TimeValue): Date | null {
  if (value === null || value === undefined || value === '')
    return null;

  const moment = new Date(value);

  return Number.isNaN(moment.getTime())
    ? null
    : moment;
}

// "in 2 days", "3 minutes ago": the largest whole unit, past or future, in the reader's language.
function relativeText(moment: Date, now: Date, locale: string): string {
  const delta = (moment.getTime() - now.getTime()) / 1000;
  const [unit, size] = RELATIVE_UNITS.find(([, seconds]) => Math.abs(delta) >= seconds) ??
    RELATIVE_UNITS[6];

  return relativeFormat(locale).format(Math.trunc(delta / size) || 0, unit);
}

// A length as a digital clock: "1:02:03", or "2:03" under an hour. Only full seconds count, as on a player.
export function clockLength(seconds: number): string {
  const total = Math.max(0, Math.floor(seconds));
  const hours = Math.floor(total / 3600);
  const rest = `${twoDigits(Math.floor((total % 3600) / 60))}:${twoDigits(total % 60)}`;

  return hours === 0
    ? rest.replace(/^0/, '')
    : `${hours}:${rest}`;
}

function lengthText(value: TimeValue, variant: 'duration' | 'durationClock', locale: string): string {
  if (typeof value !== 'number' || !Number.isFinite(value))
    return '';

  return variant === 'duration'
    ? hoursMinutes(value, locale)
    : clockLength(value);
}

// One entry for every time on screen, in the locale the person chose (the i18n locale, never the browser's).
// Empty text means the value was empty or unreadable; the caller shows its dash.
export function formatTime(
  value: TimeValue,
  variant: TimeVariant,
  locale: string,
  now: Date = new Date(),
): string {
  if (variant === 'duration' || variant === 'durationClock')
    return lengthText(value, variant, locale);

  const moment = toMoment(value);

  if (!moment)
    return '';

  if (variant === 'iso')
    return moment.toISOString();

  if (variant === 'relative')
    return relativeText(moment, now, locale);

  return dateText(dateFormat(locale, variant), moment);
}

const SPAN_STEPS = [
  ['hour', 3_600_000],
  ['minute', 60_000],
  ['second', 1000],
  ['millisecond', 1],
] as const satisfies readonly (readonly [Intl.NumberFormatOptions['unit'], number])[];

// "30 min", "1.5 min": the biggest unit in which the span is at least one. Nothing reads "0 min", not "0 ms".
export function formatSpan(milliseconds: number, locale: string): string {
  const [unit, size] = milliseconds === 0
    ? SPAN_STEPS[1]
    : SPAN_STEPS.find(([, stepSize]) => milliseconds >= stepSize) ?? SPAN_STEPS[3];

  return new Intl.NumberFormat(locale, {
    style: 'unit',
    unit,
    unitDisplay: 'short',
    maximumFractionDigits: 1,
  }).format(milliseconds / size);
}
