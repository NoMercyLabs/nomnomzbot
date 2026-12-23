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

// The web addresses in a chat message: which words open as links, and which previews the server fetched.
import type { ChatLine } from '@/api/chat';
import { splitLinks } from '@/lib/text';

import { splitMentions, type MentionPart } from './chatDisplay';

type ChatFragment = ChatLine['fragments'][number];

export type ChatLinkPreview = NonNullable<ChatFragment['linkPreview']>;

// A piece of a message's words: href is set when the piece is a web address to open.
export type TextPart = MentionPart & { href: string | null };

// A preview card under a message: the address it opens and what the server read from that page.
export type ShownPreview = {
  href: string;
  preview: ChatLinkPreview;
};

// Only http and https open; javascript:, data: and every other scheme stay text.
export function isWebAddress(value: string): boolean {
  if (!URL.canParse(value))
    return false;

  const { protocol } = new URL(value);

  return protocol === 'https:' || protocol === 'http:';
}

export function linkHost(href: string): string {
  return new URL(href).host;
}

function wordParts(text: string, me: string | null): TextPart[] {
  return splitMentions(text, me).map((part) => ({
    ...part,
    href: null,
  }));
}

function addressPart(address: string): TextPart {
  return {
    text: address,
    href: address,
    mention: false,
    at: false,
  };
}

// A message text cut at every @name, every mention of me and, when links are on, every web address.
export function textParts(text: string, me: string | null, links: boolean): TextPart[] {
  if (!links)
    return wordParts(text, me);

  return splitLinks(text).flatMap((part) =>
    part.kind !== 'text' && isWebAddress(part.value)
      ? [addressPart(part.value)]
      : wordParts(part.value, me));
}

// One card per address the server previewed, in message order; an address shared twice shows once.
export function linkPreviews(fragments: ChatLine['fragments']): ShownPreview[] {
  const shown = new Map<string, ShownPreview>();

  for (const fragment of fragments) {
    const href = fragment.linkUrl;

    if (href && fragment.linkPreview && isWebAddress(href) && !shown.has(href)) {
      shown.set(href, {
        href,
        preview: fragment.linkPreview,
      });
    }
  }

  return [...shown.values()];
}

// Opens a page in a window of its own; that page gets no handle on the dashboard and no referrer.
export function openLinkWindow(href: string): void {
  window.open(href, '_blank', 'popup,noopener,noreferrer,width=1100,height=800');
}

// OBS adds " OBS/<version>" to its browser's user agent. A dock there opens a new-tab link in an OBS
// window, never in the person's own browser, so the dock offers a copy of the address beside it.
export function inObsBrowser(): boolean {
  return navigator.userAgent.includes(' OBS/');
}
