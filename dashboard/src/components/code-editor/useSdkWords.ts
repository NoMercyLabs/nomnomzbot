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

import { computed, ref, type ComputedRef, type Ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { useTemplateHelpers } from '@/api/templates';
import { ensureWords, schemaWords } from '@/i18n';
import { humanize } from '@/lib/text';
import type { SdkEntry, SdkField } from './sdk-catalog';

/** An entry with the words the panel shows and searches. */
export type SdkItem = SdkEntry & {
  title: string;
  searchText: string;
};

const ROOT_PREFIX = /^(?:NomNomz|nnz\.api|nnz)\./;
// A helper name without arguments, such as stream.title.
const PLAIN_HELPER = /^[\w.]+$/;

function snakeCase(key: string): string {
  return key
    .replaceAll(/([a-z])([A-Z])/g, '$1_$2')
    .replaceAll('.', '_')
    .toLowerCase();
}

/**
 * Gives each SDK entry its plain name and description. An action has the words of the pipeline pages, so it reads
 * the same here as there.
 */
export function useSdkWords(entries: Readonly<Ref<readonly SdkEntry[]>>): ComputedRef<SdkItem[]> {
  const { t, te } = useI18n();
  const helpers = useTemplateHelpers('pipeline');
  const helperKeys = computed(() =>
    new Map((helpers.data.value ?? []).map((helper) => [helper.key, helper.descriptionKey])));
  // The translation lookup does not notify a render; the words arriving flips this flag.
  const wordsReady = ref<boolean>(false);

  void ensureWords(schemaWords).then(() => {
    wordsReady.value = true;
  });

  function wordsFor(key: string, fallback: string): string {
    return te(key)
      ? t(key)
      : fallback;
  }

  function titleOf(entry: SdkEntry): string {
    const { group, name } = entry;

    if (group === 'events')
      return wordsFor(`codeEditor.sdk.events.${name.replaceAll('.', '_')}`, humanize(name));

    if (group === 'actions')
      return wordsFor(`pipelineBlock.${name}`, humanize(name));

    return name.replace(ROOT_PREFIX, '');
  }

  // The bot's helper list names the text of each helper. One that belongs to a single event is not in the list;
  // its text then goes by the helper's own name.
  function helperDoc(entry: SdkEntry): string {
    const key = entry.name.slice(1, -1);
    const listed = helperKeys.value.get(key);

    if (listed)
      return wordsFor(listed, entry.doc);

    return PLAIN_HELPER.test(key)
      ? wordsFor(`template.helper.${snakeCase(key)}`, entry.doc)
      : entry.doc;
  }

  function docOf(entry: SdkEntry): string {
    if (entry.group === 'actions')
      return wordsFor(`pipeline.${entry.name}.description`, '');

    return entry.group === 'helpers'
      ? helperDoc(entry)
      : entry.doc;
  }

  function actionField(action: string, field: SdkField) {
    return { ...field, doc: wordsFor(`pipeline.${action}.${field.name}.help`, '') } as const satisfies SdkField;
  }

  function itemOf(entry: SdkEntry) {
    const isAction = entry.group === 'actions';
    const title = titleOf(entry);
    const doc = docOf(entry);
    const fields = isAction
      ? entry.fields.map((field) => actionField(entry.name, field))
      : entry.fields;
    const fieldNames = fields.map((field) => field.name);

    return {
      ...entry,
      title,
      doc,
      fields,
      searchText: [title, entry.name, doc, ...fieldNames].join(' ').toLowerCase(),
    } as const satisfies SdkItem;
  }

  return computed<SdkItem[]>(() => {
    void wordsReady.value;

    return entries.value.map(itemOf);
  });
}

/** The entries that hold every word of the search; one whose name holds them comes first. */
export function searchSdk(items: readonly SdkItem[], search: string): SdkItem[] {
  const words = search.toLowerCase().split(/\s+/).filter(Boolean);

  function inName(item: SdkItem): boolean {
    const name = `${item.title} ${item.name}`.toLowerCase();

    return words.every((word) => name.includes(word));
  }

  const found = items.filter((item) => words.every((word) => item.searchText.includes(word)));
  const named = found.filter(inName);
  const rest = found.filter((item) => !inName(item));

  return [named, rest].flat();
}
