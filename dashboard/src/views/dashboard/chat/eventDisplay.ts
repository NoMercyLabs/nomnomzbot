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

// Which events the chat draws as event lines, kept on this device. A group switched off draws its lines
// the way the chat did before events stood out; a line only the hub's event made leaves the feed.
import { useLocalStorage, type RemovableRef } from '@vueuse/core';

import type { ChatLine } from '@/api/chat';

import { chatEventOf, type ChatEvent, type EventGroup } from './chatEvents';

export type ChatEventDisplay = {
  show: boolean;
  hidden: readonly EventGroup[];
};

export const chatEventDisplayDefaults = {
  show: true,
  hidden: [],
} as const satisfies ChatEventDisplay;

export function useChatEventDisplay(): RemovableRef<ChatEventDisplay> {
  return useLocalStorage<ChatEventDisplay>('nnz.chat.events', { ...chatEventDisplayDefaults }, {
    mergeDefaults: true,
  });
}

// The event a line draws under these choices, or null when it draws as a normal line.
export function shownEvent(line: ChatLine, display: ChatEventDisplay): ChatEvent | null {
  if (!display.show)
    return null;

  const event = chatEventOf(line);

  return event && !display.hidden.includes(event.group)
    ? event
    : null;
}

// A line the hub made from a channel event exists only as an event line; every other line stays.
export function keepsLine(line: ChatLine, display: ChatEventDisplay): boolean {
  return !line.event || shownEvent(line, display) !== null;
}
