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
import type { AcceptableValue } from 'reka-ui';
import type { Component } from 'vue';
import { createI18n, type LocaleMessageValue, type VueMessageType } from 'vue-i18n';

import en from './locales/en.json';

type Words = Record<string, LocaleMessageValue<VueMessageType>>;
type Messages = { default: Words };
type PageModule = { default: Component };
type WordsLoader = (locale: string) => Promise<Messages>;

// A new file in ./locales is a new language. Only the file names are read here; no words load.
const localeFiles = import.meta.glob('./locales/*.json');

export const locales = Object.keys(localeFiles).map((path) =>
  path.slice('./locales/'.length, -'.json'.length));

function isLocale(value: string): boolean {
  return locales.includes(value);
}

function browserLocale(): string {
  const match: string | undefined = navigator.languages
    .map((tag) => tag.split('-')[0]!)
    .find((tag) => isLocale(tag));

  return match ?? 'en';
}

const chosenLocale = useLocalStorage<string>('nnz.locale', browserLocale());

// Only the shared words load up front; each page brings its own file (V10, V17).
// Messages are open: other languages and every page's words arrive later (loadWords).
const startMessages: Record<string, Words> = { en };

// How many words files a shared component is loading right now (ensureWords).
let loading = 0;

export const i18n = createI18n({
  legacy: false,
  locale: 'en',
  fallbackLocale: ['en'],
  messages: startMessages,
  // A key without words shows as itself, so a gap is seen; while its words load it shows nothing.
  missing: (_locale, key) =>
    loading > 0
      ? ''
      : key,
});

const sharedWords: WordsLoader = (locale) => import(`./locales/${locale}.json`);
// Every page opened so far: a language switch reloads their words too.
const openedPages = new Set<WordsLoader>([sharedWords]);
// The language being switched to. A page that opens mid-switch loads this one, not the one still shown.
let targetLocale: string = 'en';

// English loads first for every language: a page without a file for this language yet, and a key its file
// lacks, both show the English words (fallbackLocale) instead of the raw key.
async function loadWords(loader: WordsLoader, locale: string): Promise<void> {
  if (locale !== 'en') {
    await loadWords(loader, 'en');
  }

  try {
    i18n.global.mergeLocaleMessage(locale, (await loader(locale)).default);
  } catch (missing) {
    if (locale === 'en')
      throw missing;
  }
}

export async function setLocale(locale: string): Promise<void> {
  targetLocale = locale;
  await Promise.all([...openedPages].map((loader) => loadWords(loader, locale)));

  // A later pick came in while these words loaded: that pick sets the language, this one must not undo it.
  if (targetLocale !== locale) return;

  i18n.global.locale.value = locale;
  chosenLocale.value = locale;
  document.documentElement.lang = locale;
}

// Each language is named in its own language, so a reader finds theirs without reading the current one.
export function ownLanguageName(tag: string): string {
  return new Intl.DisplayNames([tag], { type: 'language' }).of(tag) ?? tag;
}

// A picker hands over a value it did not check; only a known language switches.
export function chooseLocale(value: AcceptableValue): void {
  if (typeof value === 'string' && isLocale(value)) {
    void setLocale(value);
  }
}

// Runs before the first render, so the first page already opens in the chosen language.
export function startLocale(): Promise<void> {
  return setLocale(isLocale(chosenLocale.value)
    ? chosenLocale.value
    : 'en');
}

// The labels the bot sends as keys (pipeline actions, widget settings), generated from the KMP strings
// by scripts/gen-schema-words.mjs. A page that shows them loads this beside its own words.
export const schemaWords: WordsLoader = (locale) => import(`./schema/${locale}.json`);

// A shared component that needs a words file the page may not have loaded (the picker lists the bot's actions
// by their schema labels): it loads them here, and a language switch reloads them with the pages' words.
// One load per file and language, however many of the component are on the page.
const ensured = new Map<WordsLoader, { locale: string; done: Promise<void> }>();

export function ensureWords(loader: WordsLoader): Promise<void> {
  const known = ensured.get(loader);

  if (known?.locale === targetLocale)
    return known.done;

  const done = loadAndShow(loader);

  openedPages.add(loader);
  ensured.set(loader, { locale: targetLocale, done });

  return done;
}

async function loadAndShow(loader: WordsLoader): Promise<void> {
  loading += 1;

  try {
    await loadWords(loader, targetLocale);
  } catch (failure) {
    ensured.delete(loader);
    throw failure;
  } finally {
    loading -= 1;
    // Merged words do not notify the screen. Every translation follows this list, so a new one draws them again.
    i18n.global.fallbackLocale.value = ['en'];
  }
}

// A route's lazy component: the page code and the page's words for the current language, in parallel.
export async function loadPage(
  view: () => Promise<PageModule>,
  ...messages: WordsLoader[]
): Promise<PageModule> {
  for (const loader of messages) {
    openedPages.add(loader);
  }

  const [page] = await Promise.all([
    view(),
    ...messages.map((loader) => loadWords(loader, targetLocale)),
  ]);

  return page;
}
