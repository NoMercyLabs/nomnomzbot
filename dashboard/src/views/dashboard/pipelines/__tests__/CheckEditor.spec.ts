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

import type { PipelineCheckGroup, PipelineStep } from '@/api/pipelines';
import OptionSelect from '@/components/layout/OptionSelect.vue';
import { Checkbox } from '@/components/ui/checkbox';
import { i18n } from '@/i18n';

import CheckEditor from '../components/CheckEditor.vue';
import { CONDITION_FIELDS, emptyCheck, firstEmptyCheck } from '../components/checkRules';
import { newBlock } from '../components/newSteps';
import { conditionSentence } from '../components/stepWords';
import en from '../i18n/en.json';

i18n.global.mergeLocaleMessage('en', en);

const words = { t: i18n.global.t, te: i18n.global.te };

let mounted: VueWrapper | null = null;

afterEach(() => {
  mounted?.unmount();
  mounted = null;
});

function editor(check: PipelineCheckGroup) {
  mounted = mount(CheckEditor, {
    props: { check, variables: [] },
    global: { plugins: [i18n] },
  });

  return mounted;
}

function lastCheck(wrapper: VueWrapper): PipelineCheckGroup {
  const changes = wrapper.emitted<[PipelineCheckGroup]>('change') ?? [];

  return changes.at(-1)![0];
}

// Picks a choice in the n-th select of the editor, the way a person does through the list.
async function pick(wrapper: VueWrapper, hook: string, value: string, index = 0) {
  const select = wrapper.findAllComponents(OptionSelect).filter((found) =>
    Object.hasOwn(found.vm.$attrs, hook))[index]!;

  select.vm.$emit('update:modelValue', value);
  await wrapper.vm.$nextTick();
}

describe('CheckEditor', () => {
  it('builds "the viewer is a mod or more than 10 people" from three choices per rule', async () => {
    const wrapper = editor(emptyCheck());

    await wrapper.get('[data-check-add]').trigger('click');
    await wrapper.setProps({ check: lastCheck(wrapper) });
    await pick(wrapper, 'data-check-value', 'moderator');
    await wrapper.setProps({ check: lastCheck(wrapper) });

    await wrapper.get('[data-check-add]').trigger('click');
    await wrapper.setProps({ check: lastCheck(wrapper) });
    await pick(wrapper, 'data-check-subject', 'stream.viewers', 1);
    await wrapper.setProps({ check: lastCheck(wrapper) });
    await pick(wrapper, 'data-check-operator', 'gt');
    await wrapper.setProps({ check: lastCheck(wrapper) });
    await wrapper.get('[data-check-text]').setValue('10');
    await wrapper.setProps({ check: lastCheck(wrapper) });

    await pick(wrapper, 'data-check-match', 'any');

    expect(lastCheck(wrapper)).toEqual({
      type: 'group',
      match: 'any',
      rules: [
        { type: 'user_role', min_role: 'moderator' },
        {
          type: 'comparison',
          left: '{stream.viewers}',
          operator: 'gt',
          right: '10',
          negate: false,
        },
      ],
    });
  });

  it('says the check in plain words', () => {
    const check: PipelineCheckGroup = {
      type: 'group',
      match: 'any',
      rules: [
        { type: 'user_role', min_role: 'moderator' },
        {
          type: 'comparison',
          left: '{stream.viewers}',
          operator: 'gt',
          right: '10',
          negate: false,
        },
      ],
    };

    expect(conditionSentence(check, words)).toBe(
      'Only if the viewer\'s role is at least Moderator or viewers watching is more than 10',
    );
  });

  it('removes a rule and warns while the check has no rules', async () => {
    const wrapper = editor({
      type: 'group',
      match: 'all',
      rules: [{ type: 'random', percent: 25 }],
    });

    expect(wrapper.find('[data-check-empty]').exists()).toBe(false);

    await wrapper.get('[data-check-remove]').trigger('click');
    await wrapper.setProps({ check: lastCheck(wrapper) });

    expect(lastCheck(wrapper).rules).toEqual([]);
    expect(wrapper.find('[data-check-empty]').exists()).toBe(true);
  });
});

function fieldNames(wrapper: VueWrapper): string[] {
  return wrapper.findAll('[data-check-field]:not([data-check-field="subject"])').map((field) =>
    field.attributes('data-check-field')!);
}

function labelOf(wrapper: VueWrapper, name: string): string {
  return wrapper.get(`[data-check-field="${name}"] label`).text();
}

describe('the fields of each condition kind, named from the descriptors', () => {
  it('a role rule shows its one field, named', () => {
    const wrapper = editor({
      type: 'group',
      match: 'all',
      rules: [{ type: 'user_role', min_role: 'vip' }],
    });

    expect(fieldNames(wrapper)).toEqual(CONDITION_FIELDS.user_role.map((field) => field.name));
    expect(labelOf(wrapper, 'min_role')).toBe('Lowest role');
  });

  it('a chance rule shows its one field, named', () => {
    const wrapper = editor({
      type: 'group',
      match: 'all',
      rules: [{ type: 'random', percent: 25 }],
    });

    expect(fieldNames(wrapper)).toEqual(CONDITION_FIELDS.random.map((field) => field.name));
    expect(labelOf(wrapper, 'percent')).toBe('Chance in percent');
  });

  it('a comparison rule shows its four fields, named, and the last turns the rule around', async () => {
    const wrapper = editor({
      type: 'group',
      match: 'all',
      rules: [
        {
          type: 'comparison',
          left: '{stream.viewers}',
          operator: 'gt',
          right: '10',
          negate: false,
        },
      ],
    });

    expect(fieldNames(wrapper)).toEqual(CONDITION_FIELDS.comparison.map((field) => field.name));
    expect(labelOf(wrapper, 'subject')).toBe('What to check');
    expect(labelOf(wrapper, 'operator')).toBe('How it compares');
    expect(labelOf(wrapper, 'right')).toBe('Value');
    expect(labelOf(wrapper, 'negate')).toBe('Pass when this does not hold');

    wrapper.getComponent(Checkbox).vm.$emit('update:modelValue', true);
    await wrapper.vm.$nextTick();

    expect(lastCheck(wrapper).rules).toEqual([
      {
        type: 'comparison',
        left: '{stream.viewers}',
        operator: 'gt',
        right: '10',
        negate: true,
      },
    ]);
  });
});

describe('a new check', () => {
  it('starts empty on a new If, and the first empty check is the card to jump to', () => {
    const steps: PipelineStep[] = newBlock('if', () => 'if1');

    expect(steps[0]!.condition).toEqual({
      type: 'group',
      match: 'all',
      rules: [],
    });

    expect(firstEmptyCheck(steps)).toBe('if1');
  });

  it('lets an old If without a check through', () => {
    const steps = newBlock('if', () => 'if1').map((step) => ({ ...step, condition: null }));

    expect(firstEmptyCheck(steps)).toBeNull();
  });
});
