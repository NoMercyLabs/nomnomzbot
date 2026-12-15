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

import type { Category } from '@/api/stream';
import type { Timer, TimerCategory, TimerChange } from '@/api/timers';
import {
  deliveryOf,
  deliveryToSave,
  sameDelivery,
  type ReplyDelivery,
  type ReplyMode,
} from '@/components/layout/replyMode';
import { merge } from '@/lib/array';
import { boundTarget, sameTarget, targetToWire, type PickedTarget } from '@/lib/bindingTarget';

// What the editor form holds. The messages are one text, one message per line. The mode says which
// of the lines and the target answers: a timer answers with its lines or with what it runs, never both.
export interface TimerDraft {
  mode: ReplyMode;
  name: string;
  messages: string;
  intervalMinutes: number;
  minChatActivity: number;
  fireOnce: boolean;
  speakWithTts: boolean;
  replyDelivery: ReplyDelivery;
  target: PickedTarget | null;
  // The categories the timer is limited to; empty means every category.
  categories: readonly TimerCategory[];
}

// Only Twitch has a category search today, so a picked category belongs to Twitch.
const pickedPlatform = 'twitch';

const sameCategory = (left: TimerCategory, right: TimerCategory): boolean =>
  left.platform === right.platform && left.categoryId === right.categoryId;

// A picked category joins the list once; picking it again changes nothing.
export function withCategory(
  list: readonly TimerCategory[],
  picked: Category,
): readonly TimerCategory[] {
  const added = {
    platform: pickedPlatform,
    categoryId: picked.id,
    name: picked.name,
  } as const satisfies TimerCategory;

  return list.some((category): boolean => sameCategory(category, added))
    ? list
    : merge(list, [added]);
}

export function withoutCategory(
  list: readonly TimerCategory[],
  removed: TimerCategory,
): readonly TimerCategory[] {
  return list.filter((category): boolean => !sameCategory(category, removed));
}

// The saved list is compared as the bot stores it: same entries in the same order.
function sameCategories(left: readonly TimerCategory[], right: readonly TimerCategory[]): boolean {
  return (
    left.length === right.length &&
    left.every((category, index): boolean => sameCategory(category, right[index]!))
  );
}

// The bot's own limits and the interval a new timer starts at.
export const defaultMinutes = 30;

// A new timer needs no chat lines: it posts on the interval alone.
export const defaultChatLines = 0;

export const timerLimits = {
  minMinutes: 1,
  maxMinutes: 1440,
  maxActivity: 10000,
} as const;

export type TimerProblem = 'interval' | 'activity';

// The first field the bot would refuse, so the form says so before it sends.
export function problemOf(draft: TimerDraft): TimerProblem | null {
  const minutes = draft.intervalMinutes;
  const lines = draft.minChatActivity;

  if (
    !Number.isInteger(minutes) ||
    minutes < timerLimits.minMinutes ||
    minutes > timerLimits.maxMinutes
  )
    return 'interval';

  if (!Number.isInteger(lines) || lines < 0 || lines > timerLimits.maxActivity)
    return 'activity';

  return null;
}

// The bot stores a list; the form edits it as lines. Blank lines are not messages.
export function messagesOf(lines: string): string[] {
  return lines
    .split('\n')
    .map((line): string => line.trim())
    .filter((line): boolean => line !== '');
}

export function draftOf(timer: Timer) {
  const target = boundTarget(timer.target, timer.pipelineId);

  return {
    mode: target === null
      ? 'simple'
      : 'full',
    name: timer.name,
    messages: timer.messages.join('\n'),
    intervalMinutes: Number(timer.intervalMinutes),
    minChatActivity: Number(timer.minChatActivity),
    fireOnce: timer.fireOnce,
    speakWithTts: timer.speakWithTts ?? false,
    replyDelivery: deliveryOf(timer.replyDelivery),
    target,
    categories: timer.categories ?? [],
  } as const satisfies TimerDraft;
}

export function sameDraft(left: TimerDraft, right: TimerDraft): boolean {
  return JSON.stringify(left) === JSON.stringify(right);
}

// Only the fields that differ from the saved timer travel to the bot.
export function changeOf(draft: TimerDraft, timer: Timer): TimerChange {
  const saved = draftOf(timer);
  const change: TimerChange = {};

  if (draft.name !== saved.name) {
    change.name = draft.name;
  }

  const lines = messagesOf(draft.messages);

  // A timer that turns into a pipeline stops posting its lines; one that opens with both keeps them.
  if (draft.mode === 'full' && saved.mode === 'simple') {
    change.messages = [];
  } else if (draft.mode === 'simple' && lines.join('\n') !== messagesOf(saved.messages).join('\n')) {
    change.messages = lines;
  }

  if (draft.intervalMinutes !== saved.intervalMinutes) {
    change.intervalMinutes = draft.intervalMinutes;
  }

  if (draft.minChatActivity !== saved.minChatActivity) {
    change.minChatActivity = draft.minChatActivity;
  }

  if (draft.fireOnce !== saved.fireOnce) {
    change.fireOnce = draft.fireOnce;
  }

  if (draft.speakWithTts !== saved.speakWithTts) {
    change.speakWithTts = draft.speakWithTts;
  }

  // Going back to plain Twitch chat travels as chat itself: the bot reads no delivery as "unchanged".
  if (!sameDelivery(draft.replyDelivery, saved.replyDelivery)) {
    change.replyDelivery = deliveryToSave(draft.replyDelivery);
  }

  // The bot reads no list as "unchanged", so removing the last category sends the empty list.
  if (!sameCategories(draft.categories, saved.categories)) {
    change.categories = [...draft.categories];
  }

  // A cleared binding is sent as the empty target; a left-alone one is not sent at all.
  const target = draft.mode === 'full'
    ? draft.target
    : null;

  if (!sameTarget(target, saved.target)) {
    change.target = targetToWire(target);
  }

  return change;
}
