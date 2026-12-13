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

// The data of a test event, edited as a JSON tab (`events/<type>.json`) in the main editor (server
// event-data-tabs.js and editor.js openEventTab, collectSamples). A tab is not a code file: its text is the
// widget's edited sample for that event, saved with the widget. The sample's own shape is the tab's schema.
import * as monaco from 'monaco-editor/editor/editor.api.js';
import { onScopeDispose, ref, shallowRef } from 'vue';
import type { JsonObject, JsonValue } from '@/lib/json';
import { setJsonSchemas } from '../monaco/json-language';
import { eventPathOf, eventTypeOf, formatSample, parseSampleObject, type EventSamples } from './event-sample-files';
import { sampleSchemaOf } from './event-sample-schema';
import { stockSampleOf, widgetSampleOf, withSettingIds } from './fire-sample';

export type EventTabsOptions = {
  // Read at every use, so a sample built from live data follows the data.
  stock: () => JsonObject;
  saved: EventSamples;
  settings: JsonObject;
};

export type ParsedTab = { ok: true; value: JsonValue } | { ok: false };

type EventTab = {
  type: string;
  model: monaco.editor.ITextModel;
  schema: ReturnType<typeof sampleSchemaOf>;
};

const SCHEMA_URI_ROOT = 'nnz://event-schema/';
const JSON_INDENT = 2;

function parseTab(text: string) {
  try {
    const value: JsonValue = JSON.parse(text);

    return { ok: true, value } as const satisfies ParsedTab;
  } catch {
    return { ok: false } as const satisfies ParsedTab;
  }
}

export function useEventTabs(options: EventTabsOptions) {
  const tabs = new Map<string, EventTab>();
  // The open tab paths, in the order they were opened; the tab bar and the problems list follow it.
  const paths = shallowRef<readonly string[]>([]);
  // Bumped on every edit of a tab, so what reads a tab's text (Fire enabled) follows it.
  const revision = ref<number>(0);
  let edited: Record<string, JsonObject> = { ...options.saved };

  function defaultOf(type: string): JsonValue {
    const stock = stockSampleOf(options.stock(), type);

    return withSettingIds(stock, options.settings);
  }

  function shownOf(type: string): JsonValue {
    return widgetSampleOf(type, options.stock(), edited, options.settings);
  }

  function registerSchemas(): void {
    setJsonSchemas([...tabs.values()].map((tab) => ({
      uri: `${SCHEMA_URI_ROOT}${tab.type}`,
      fileMatch: [tab.model.uri.toString()],
      schema: tab.schema,
    })));
  }

  /** Opens the tab of an event; an event that already has one keeps what the author typed there. */
  function open(type: string): string {
    const path = eventPathOf(type);

    if (tabs.has(path))
      return path;

    const shown = shownOf(type);
    const model = monaco.editor.createModel(formatSample(shown), 'json', monaco.Uri.file(`/${path}`));

    model.updateOptions({ tabSize: JSON_INDENT, insertSpaces: true });

    model.onDidChangeContent(() => {
      revision.value += 1;
    });

    tabs.set(path, {
      type,
      model,
      schema: sampleSchemaOf(shown, type in options.stock()),
    });

    paths.value = [...paths.value, path];
    registerSchemas();

    return path;
  }

  // A text that is not a JSON object keeps the sample the type had before; the text equal to the default
  // sample is no edit at all.
  function foldTab(tab: EventTab): void {
    const sample = parseSampleObject(tab.model.getValue());

    if (sample === null) return;

    if (JSON.stringify(sample) === JSON.stringify(defaultOf(tab.type))) {
      const { [tab.type]: _removed, ...rest } = edited;

      edited = rest;
    } else {
      edited = { ...edited, [tab.type]: sample };
    }
  }

  function close(path: string): void {
    const tab = tabs.get(path);

    if (!tab) return;

    foldTab(tab);
    tabs.delete(path);
    paths.value = paths.value.filter((open) => open !== path);
    registerSchemas();
    tab.model.dispose();
  }

  function reset(path: string): void {
    const tab = tabs.get(path);

    if (!tab) return;

    const text = formatSample(defaultOf(tab.type));

    tab.model.setValue(text);
  }

  function parse(path: string) {
    const model = tabs.get(path)?.model;

    return model
      ? parseTab(model.getValue())
      : { ok: false } as const satisfies ParsedTab;
  }

  /** The edited samples with every open tab folded in: what Save sends as `events/<type>.json`. */
  function samples(): EventSamples {
    tabs.forEach(foldTab);

    return edited;
  }

  /** Makes these the edited samples (a restored draft); an open tab shows its new text. */
  function replace(samples: EventSamples): void {
    edited = { ...samples };

    for (const tab of tabs.values()) {
      const text = formatSample(shownOf(tab.type));

      tab.model.setValue(text);
    }
  }

  /** The event types whose tab text is not a JSON object: Save stops on them. */
  function invalidTypes(): string[] {
    return [...tabs.values()]
      .filter((tab) => parseSampleObject(tab.model.getValue()) === null)
      .map((tab) => tab.type);
  }

  /** What the fire bar sends: the tab's text as it is now when it is an object, else the saved sample. */
  function sampleToFire(type: string): JsonValue {
    const tab = tabs.get(eventPathOf(type));
    const typed = tab
      ? parseSampleObject(tab.model.getValue())
      : null;

    return typed ?? shownOf(type);
  }

  onScopeDispose(() => {
    tabs.forEach((tab) => tab.model.dispose());
    tabs.clear();
    registerSchemas();
  });

  return {
    paths,
    revision,
    has: (path: string) => tabs.has(path),
    typeOf: (path: string) => eventTypeOf(path),
    modelOf: (path: string) => tabs.get(path)?.model,
    open,
    close,
    reset,
    parse,
    samples,
    replace,
    invalidTypes,
    sampleToFire,
  } as const;
}

export type EventTabs = ReturnType<typeof useEventTabs>;
