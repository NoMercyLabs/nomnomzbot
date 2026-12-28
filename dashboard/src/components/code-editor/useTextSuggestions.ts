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

// Inside a text that goes to the bot, the editor lists what the bot really has: the jars, rewards or scenes of an
// action setting, and the template helpers after a "{". A value or a helper the bot does not know gets a warning.
import { useDebounceFn } from '@vueuse/core';
import * as monaco from 'monaco-editor/editor/editor.api.js';
import { onScopeDispose, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import {
  findPipelineOptions,
  PARENT_PICKS,
  PICKER_KINDS,
  usePipelineCatalog,
  type OptionContext,
  type PickerKind,
  type PipelineActionField,
} from '@/api/pipelines';
import { useTemplateHelpers, type TemplateHelper } from '@/api/templates';
import { braced, openPlaceholder, unknownPlaceholders } from '@/components/layout/templatePlaceholders';
import { useHelperText } from '@/components/layout/useHelperText';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { ensureWords, schemaWords } from '@/i18n';
import { oneOf } from '@/lib/array';
import type { SdkText } from './monaco/sdk-texts';
import type { LanguageServices } from './workspace-language';

type CodeFiles = {
  services: Promise<LanguageServices>;
  models: () => readonly monaco.editor.ITextModel[];
  revision: () => number;
};

const LANGUAGES = ['vue', 'typescript', 'javascript'] as const satisfies string[];
const MARKER_OWNER = 'nnz-texts';

// The kinds where a value must already exist. The others also take a new name (a counter, a viewer data key).
const MUST_EXIST = [
  'savings_jar',
  'store_item',
  'giveaway',
  'reward',
  'twitch_reward',
  'widget',
  'sound_clip',
  'pick_list',
  'discord_server',
  'discord_channel',
  'discord_role',
  'script',
  'pipeline',
  'pipeline_name',
  'webhook_endpoint',
  'timer',
  'chat_trigger',
  'voice_trigger',
  'builtin_command',
  'feature',
] as const satisfies PickerKind[];

// The rest of a helper after the cursor, up to its closing brace.
const REST_OF_HELPER = /^[\w.<>:|-]*\}/;

// "{args.<n>}" goes in with <n> selected, ready to type over. An optional part stays out.
export function helperSnippet(key: string): string {
  let stop = 0;

  return braced(key
    .replaceAll(/\[[^\]]*\]/g, '')
    .replaceAll(/<([^>]*)>/g, (_whole, name: string) =>
      `\${${++stop}:${name.replaceAll(/[$}\\]/g, '')}}`));
}

function inQuotes(value: string, quote: string): string {
  return value.replaceAll('\\', '\\\\').replaceAll(quote, `\\${quote}`);
}

function rangeOf(model: monaco.editor.ITextModel, start: number, end: number): monaco.Range {
  return monaco.Range.fromPositions(model.getPositionAt(start), model.getPositionAt(end));
}

export function useTextSuggestions(files: CodeFiles): void {
  const { t } = useI18n();
  const { channelId } = useCurrentChannel();
  const { describe } = useHelperText();
  const catalog = usePipelineCatalog(channelId);
  const helpers = useTemplateHelpers('pipeline');

  async function textsOf(model: monaco.editor.ITextModel): Promise<readonly SdkText[]> {
    const services = await files.services;

    return await services.sdkTexts?.(model.uri) ?? [];
  }

  function fieldsOf(text: SdkText): PipelineActionField[] {
    return catalog.data.value?.actions.find((action) => action.type === text.action)?.fields ?? [];
  }

  function fieldOf(text: SdkText): PipelineActionField | undefined {
    return fieldsOf(text).find((field) => field.name === text.field);
  }

  // The settings a list narrows by: a closed choice (provider = youtube) and a parent in OBS (scene = Gameplay).
  function contextOf(text: SdkText): OptionContext {
    const narrowing = fieldsOf(text).filter((field) =>
      field.name !== text.field && (field.kind === 'enum' || oneOf(PARENT_PICKS, field.kind)));

    return Object.fromEntries(narrowing
      .map((field) => [field.name, text.settings[field.name] ?? ''])
      .filter(([, value]) => value !== ''));
  }

  function isTemplate(text: SdkText): boolean {
    return text.action === null || fieldOf(text)?.templated === true;
  }

  function helperItem(helper: TemplateHelper, range: monaco.IRange, index: number) {
    return {
      label: { label: braced(helper.key), description: helper.sample },
      kind: monaco.languages.CompletionItemKind.Variable,
      documentation: describe(helper),
      filterText: braced(helper.key),
      sortText: String(index).padStart(5, '0'),
      insertText: helperSnippet(helper.key),
      insertTextRules: monaco.languages.CompletionItemInsertTextRule.InsertAsSnippet,
      range,
    } as const satisfies monaco.languages.CompletionItem;
  }

  function helperItems(model: monaco.editor.ITextModel, text: SdkText, offset: number) {
    const code = model.getValue();
    const open = openPlaceholder(code.slice(text.start, offset), offset - text.start);

    if (!open)
      return null;

    const rest = REST_OF_HELPER.exec(code.slice(offset, text.end))?.[0].length ?? 0;
    const range = rangeOf(model, text.start + open.from, offset + rest);
    const own = (text.names ?? []).map((key) => ({
      key,
      descriptionKey: '',
      sample: '',
    }));

    return [own, helpers.data.value ?? []].flat()
      .map((helper, index) => helperItem(helper, range, index));
  }

  async function optionItems(model: monaco.editor.ITextModel, text: SdkText, offset: number) {
    const kind = oneOf(PICKER_KINDS, fieldOf(text)?.kind);

    if (!kind || !text.whole || channelId.value === null)
      return [];

    const code = model.getValue();
    const typed = code.slice(text.start, offset);
    const context = contextOf(text);
    const matching = await findPipelineOptions(channelId.value, kind, { search: typed, context });
    // The text already holds a full value: list everything, to pick another.
    const { items } = matching.items.length > 0
      ? matching
      : await findPipelineOptions(channelId.value, kind, { context });
    const quote = code.charAt(text.start - 1);
    const range = rangeOf(model, text.start, text.end);

    return items.map((option) => ({
      label: { label: option.label, description: option.secondaryText ?? '' },
      kind: monaco.languages.CompletionItemKind.Value,
      detail: option.value,
      // The bot did the search, so every item passes the editor's own filter.
      filterText: typed,
      insertText: inQuotes(option.value, quote),
      range,
    }) as const satisfies monaco.languages.CompletionItem);
  }

  const provider = monaco.languages.registerCompletionItemProvider([...LANGUAGES], {
    triggerCharacters: ['\'', '"', '`', '{', '.'],
    async provideCompletionItems(model, position) {
      const offset = model.getOffsetAt(position);
      const text = (await textsOf(model)).find((one) => one.start <= offset && offset <= one.end);

      if (!text || model.isDisposed())
        return { suggestions: [] };

      const suggestions = helperItems(model, text, offset) ??
        await optionItems(model, text, offset);

      return { suggestions, incomplete: true };
    },
  });

  function warning(range: monaco.IRange, message: string) {
    return {
      ...range,
      message,
      severity: monaco.MarkerSeverity.Warning,
    } as const satisfies monaco.editor.IMarkerData;
  }

  function unknownHelpers(value: string, text: SdkText): string[] {
    const known = helpers.data.value ?? [];

    // Names the code fills in elsewhere cannot be checked.
    if (text.names === null || known.length === 0 || !isTemplate(text))
      return [];

    const own = text.names.map(braced);

    return unknownPlaceholders(value, known).filter((name) => !own.includes(name));
  }

  // An action also takes the name of a thing, not only its id.
  async function isMissing(value: string, text: SdkText): Promise<boolean> {
    const kind = oneOf(MUST_EXIST, fieldOf(text)?.kind);

    if (!kind || !text.whole || value === '' || value.includes('{') || channelId.value === null)
      return false;

    const exact = await findPipelineOptions(channelId.value, kind, { value });

    if (!exact.sourceAvailable || exact.items.length > 0)
      return false;

    const named = await findPipelineOptions(channelId.value, kind, { search: value });

    return !named.items.some((option) => option.label.toLowerCase() === value.toLowerCase());
  }

  async function markersOf(model: monaco.editor.ITextModel, text: SdkText) {
    const range = rangeOf(model, text.start, text.end);
    const value = model.getValueInRange(range);
    const names = unknownHelpers(value, text);

    if (names.length > 0)
      return [warning(range, t('template.field.unknown', { names: names.join(' ') }))];

    // A bot that cannot be reached says nothing about the value.
    return await isMissing(value, text).catch(() => false)
      ? [warning(range, t('codeEditor.labels.unknownValue', { value }))]
      : [];
  }

  async function check(model: monaco.editor.ITextModel): Promise<void> {
    const version = model.getVersionId();
    const texts = await textsOf(model);

    if (model.isDisposed() || model.getVersionId() !== version) return;

    const markers = await Promise.all(texts.map((text) => markersOf(model, text)));

    if (model.isDisposed() || model.getVersionId() !== version) return;

    monaco.editor.setModelMarkers(model, MARKER_OWNER, markers.flat());
  }

  const checkAll = useDebounceFn(() => {
    files.models()
      .filter((model) => oneOf(LANGUAGES, model.getLanguageId()))
      .forEach((model) => void check(model));
  }, 600);

  watch(
    [files.revision, catalog.data, helpers.data, channelId],
    () => void checkAll(),
    { immediate: true },
  );

  // The words that describe a helper load apart from the editor's own.
  void ensureWords(schemaWords);
  onScopeDispose(() => provider.dispose());
}
