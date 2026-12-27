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

import { mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, describe, expect, it } from 'vitest';

import { BLOCK_KINDS, type PipelineStep } from '@/api/pipelines';
import { i18n } from '@/i18n';
import { merge } from '@/lib/array';

import StepInspector from '../components/StepInspector.vue';
import { ADDABLE_BLOCKS, newBlock } from '../components/newSteps';
import type { StepPatch } from '../components/stepEdits';
import en from '../i18n/en.json';
import nl from '../i18n/nl.json';

type HelpTexts = Record<string, { what?: string; example?: string }>;

const helpOf = (messages: typeof en): HelpTexts =>
  messages.dashboard.pipelines.workbench.inspector.blockHelp;

i18n.global.mergeLocaleMessage('en', en);

let mounted: VueWrapper | null = null;

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

describe('StepInspector block help', () => {
  it('shows what a random block does and an example once the section is opened', async () => {
    const step: PipelineStep = newBlock('random_branch', () => 'r1')[0]!;

    mounted = mount(StepInspector, {
      attachTo: document.body,
      props: {
        step,
        number: '1',
        descriptor: undefined,
        readOnly: false,
      },
      global: { plugins: [i18n] },
    });

    await mounted.get('[data-block-help] button').trigger('click');

    const help = helpOf(en).random_branch!;

    expect(document.body.querySelector('[data-block-help-what]')?.textContent?.trim()).toBe(help.what);
    expect(document.body.querySelector('[data-block-help-example]')?.textContent?.trim()).toBe(help.example);
  });

  // A sheet around the details is open too, so the chevron may only follow its own button.
  it('turns the help chevron with its own section, not with the panel around it', () => {
    mounted = mount(StepInspector, {
      attachTo: document.body,
      props: {
        step: newBlock('random_branch', () => 'r1')[0]!,
        number: '1',
        descriptor: undefined,
        readOnly: false,
      },
      global: { plugins: [i18n] },
    });

    const trigger = mounted.get('[data-block-help] button');

    expect(trigger.classes()).toContain('group');
    expect(trigger.get('svg').classes()).toContain('group-data-[state=open]:rotate-180');
    expect(trigger.get('svg').classes()).not.toContain('in-data-[state=open]:rotate-180');
  });

  it('shows no help section for an action step', () => {
    const step: PipelineStep = {
      id: 'a1',
      parent_step_id: null,
      branch: null,
      block_kind: null,
      block_config: null,
      order: 0,
      action: { type: 'send_chat_message' },
      condition: null,
      continue_on_error: false,
      stop_on_match: false,
    };

    mounted = mount(StepInspector, {
      attachTo: document.body,
      props: {
        step,
        number: '1',
        descriptor: undefined,
        readOnly: false,
      },
      global: { plugins: [i18n] },
    });

    expect(mounted.find('[data-block-help]').exists()).toBe(false);
  });

  it('edits the check of a new If and offers it neither step switch', async () => {
    const step: PipelineStep = newBlock('if', () => 'if1')[0]!;

    mounted = mount(StepInspector, {
      attachTo: document.body,
      props: {
        step,
        number: '1',
        descriptor: undefined,
        readOnly: false,
      },
      global: { plugins: [i18n] },
    });

    expect(mounted.find('[data-check-editor]').exists()).toBe(true);
    expect(mounted.find('[data-check-empty]').exists()).toBe(true);

    await mounted.get('[data-check-add]').trigger('click');

    const patches = mounted.emitted<[StepPatch]>('patch') ?? [];

    expect(patches.at(-1)![0].condition).toEqual({
      type: 'group',
      match: 'all',
      rules: [{ type: 'user_role', min_role: 'moderator' }],
    });

    await mounted.setProps({ step: { ...step, condition: patches.at(-1)![0].condition } });

    expect(mounted.find('[data-check-empty]').exists()).toBe(false);
    expect(mounted.find('[data-step-field="stop_on_match"]').exists()).toBe(false);
    expect(mounted.find('[data-step-field="continue_on_error"]').exists()).toBe(false);
  });

  it('adds a check to a plain step that has none', async () => {
    const step: PipelineStep = {
      ...newBlock('if', () => 'a1')[0]!,
      block_kind: null,
      action: { type: 'send_chat_message' },
      condition: null,
    };

    mounted = mount(StepInspector, {
      attachTo: document.body,
      props: {
        step,
        number: '1',
        descriptor: undefined,
        readOnly: false,
      },
      global: { plugins: [i18n] },
    });

    await mounted.get('[data-check-start]').trigger('click');

    expect(mounted.emitted<[StepPatch]>('patch')?.at(-1)![0].condition).toEqual({
      type: 'group',
      match: 'all',
      rules: [],
    });
  });

  it.each([['en', en], ['nl', nl]])('has what and example for every block kind in %s', (_name, messages) => {
    const help = helpOf(messages);

    for (const kind of merge(BLOCK_KINDS, ADDABLE_BLOCKS)) {
      expect(help[kind]?.what, `${kind}.what`).toBeTruthy();
      expect(help[kind]?.example, `${kind}.example`).toBeTruthy();
    }
  });
});
