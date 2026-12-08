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
import { flushPromises } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { effectScope, shallowRef, type EffectScope } from 'vue';

import { ApiError } from '@/api/errors';
import type { WidgetProject } from '@/api/widgetCode';
import type { WidgetSettingsSchema } from '@/api/widgets';

import { useDraftSchema } from '../components/useDraftSchema';

const bot = vi.hoisted(() => ({
  asked: [] as string[],
  answer: undefined as undefined | (() => Promise<WidgetSettingsSchema>),
}));

vi.mock('@/api/widgetCode', () => ({
  fetchDraftWidgetSchema: (_channel: string, _widget: string, project: WidgetProject) => {
    bot.asked.push(project.files['App.vue'] ?? '');

    return bot.answer?.();
  },
}));

const form = (name: string) => ({
  widgetKey: 'custom',
  name,
  fields: [],
  eventSubscriptions: [],
}) as object as WidgetSettingsSchema;

const typed = (code: string, style = '') => ({
  files: { 'App.vue': code, 'style.css': style },
  manifest: {},
}) as object as WidgetProject;

let scope: EffectScope;

beforeEach(() => {
  bot.asked = [];
  scope = effectScope();
});

afterEach(() => {
  scope.stop();
});

function follow(first?: WidgetProject) {
  const project = shallowRef<WidgetProject | undefined>(first);
  const draft = scope.run(() => useDraftSchema('c1', 'w1', project));

  if (!draft)
    throw new Error('the scope is stopped');

  return { project, draft };
}

describe('the settings form of typed code', () => {
  it('asks the bot only when a file that declares settings changed', async () => {
    bot.answer = async () => form('one');

    const { project, draft } = follow();

    await flushPromises();
    expect(bot.asked).toEqual([]);

    project.value = typed('defineSettings({ a: 1 })');
    await flushPromises();
    project.value = typed('defineSettings({ a: 1 })', 'b { color: red }');
    await flushPromises();

    expect(bot.asked).toEqual(['defineSettings({ a: 1 })']);
    expect(draft.schema.value).toEqual(form('one'));
  });

  it('keeps the last form and says why while the code cannot be read', async () => {
    bot.answer = async () => form('good');

    const { project, draft } = follow(typed('defineSettings({ a: 1 })'));

    await flushPromises();

    bot.answer = () => Promise.reject(new ApiError('widget settings', 400, { detail: 'Line 3 is not finished.' }));
    project.value = typed('defineSettings({ a:');
    await flushPromises();

    expect(draft.schema.value).toEqual(form('good'));
    expect(draft.problem.value).toBe('Line 3 is not finished.');
  });

  it('says nothing when the bot is too old to answer', async () => {
    bot.answer = () => Promise.reject(new ApiError('widget settings', 405));

    const { draft } = follow(typed('defineSettings({ a: 1 })'));

    await flushPromises();

    expect(draft.schema.value).toBeNull();
    expect(draft.problem.value).toBe('');
  });

  it('drops a slow answer for older code', async () => {
    let answerSlowly: (schema: WidgetSettingsSchema) => void = () => {};
    const slow = new Promise<WidgetSettingsSchema>((resolve) => {
      answerSlowly = resolve;
    });

    bot.answer = () => slow;

    const { project, draft } = follow(typed('defineSettings({ a: 1 })'));

    bot.answer = async () => form('new');
    project.value = typed('defineSettings({ b: 1 })');
    await flushPromises();
    answerSlowly(form('old'));
    await flushPromises();

    expect(draft.schema.value).toEqual(form('new'));
  });
});
