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

import { defineStore } from 'pinia';
import { ref } from 'vue';

import { newId } from '@/lib/id';

// The change a failed save tried to make, in words: a key under frame.inbox.what and its values.
export type SaveWhat = {
  key: string;
  params?: Record<string, string>;
};

// A failed call with the server's own sentence; a store holds no API types, so only what it reads.
type Refusal = Error & { detail?: string };

export type SaveError = {
  id: string;
  titleKey: string;
  messageKey: string;
  // Stoney 2026-10-14: "it does not tell me what and where so this is kinda useless".
  what: SaveWhat | null;
  // The page the change was made on, so the inbox can name it and lead back to it.
  where: string;
  // The refusal the server explained; its words are shown in place of the message.
  refusal?: Refusal;
  detectedAt: string;
  // How many times this same change failed on this same page; the inbox lists it once with the count.
  count: number;
};

// Saves that failed in this browser. The error inbox lists them beside the items the server reports.
export const useSaveErrorsStore = defineStore('saveErrors', () => {
  const items = ref<SaveError[]>([]);

  function report(
    titleKey: string,
    messageKey: string,
    what: SaveWhat | null = null,
    where = `${location.pathname}${location.search}`,
    refusal?: Refusal,
  ): void {
    const same = items.value.find((item) =>
      item.titleKey === titleKey &&
      item.messageKey === messageKey &&
      item.where === where &&
      item.refusal?.message === refusal?.message &&
      JSON.stringify(item.what) === JSON.stringify(what));

    if (same) {
      same.count += 1;
      same.detectedAt = new Date().toISOString();

      return;
    }

    items.value.push({
      id: newId(),
      titleKey,
      messageKey,
      what,
      where,
      refusal,
      detectedAt: new Date().toISOString(),
      count: 1,
    });
  }

  function dismiss(id: string): void {
    items.value = items.value.filter((item) => item.id !== id);
  }

  return {
    items,
    report,
    dismiss,
  };
});
