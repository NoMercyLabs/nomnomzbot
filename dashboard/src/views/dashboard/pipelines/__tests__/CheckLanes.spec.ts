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

import { mount } from '@vue/test-utils';
import { beforeEach, describe, expect, it } from 'vitest';

import type { PipelineStep } from '@/api/pipelines';
import { i18n } from '@/i18n';

import CheckLanes, { type ShownLane } from '../components/CheckLanes.vue';
import en from '../i18n/en.json';
import type { StepLane } from '../components/stepTree';
import { laneTitle, type Words } from '../components/stepWords';

beforeEach(() => {
  i18n.global.mergeLocaleMessage('en', en);
});

const words = {
  t: (key, named) =>
    i18n.global.t(key, named ?? {}),
  te: (key) =>
    i18n.global.te(key),
} as const satisfies Words;

function caseLane(match: string): ShownLane {
  const lane = {
    kind: 'case',
    head: {
      ...head('case'),
      block_kind: 'switch_case',
      block_config: { match },
    },
    nodes: [],
    parentId: 'case',
    branch: null,
    share: null,
  } as const satisfies StepLane;

  return {
    lane,
    title: laneTitle(lane, 0, words),
    meaning: null,
  };
}

function head(id: string): PipelineStep {
  return {
    id,
    parent_step_id: 'block',
    branch: null,
    block_kind: 'random_case',
    block_config: { weight: 1 },
    order: 0,
    action: { type: 'block' },
    condition: null,
    continue_on_error: false,
    stop_on_match: false,
  };
}

function pathLane(id: string, share: number): ShownLane {
  const lane = {
    kind: 'path',
    head: head(id),
    nodes: [],
    parentId: id,
    branch: null,
    share,
  } as const satisfies StepLane;

  return {
    lane,
    title: `Path ${id}, ${share}%`,
    meaning: null,
  };
}

function mountLanes(lanes: ShownLane[], over: { readOnly?: boolean; canAddPath?: boolean } = {}) {
  return mount(CheckLanes, {
    props: {
      lanes,
      readOnly: false,
      canAddPath: true,
      ...over,
    },
    global: { plugins: [i18n] },
  });
}

describe('CheckLanes cases', () => {
  it('gives a case without a value a finished title and a plain add button', () => {
    const wrapper = mountLanes([caseLane('')], { canAddPath: false });

    expect(wrapper.get('[data-lane-open], [data-lane-kind="case"]').text()).toContain('Not filled in yet');
    expect(wrapper.get('[data-lane-add]').text()).toBe('Add a step here');
  });

  it('names a case with a value in its title and on its add button', () => {
    const wrapper = mountLanes([caseLane('red')], { canAddPath: false });

    expect(wrapper.get('[data-lane-add]').text()).toBe('Add a step to When it is red');
  });
});

describe('CheckLanes paths', () => {
  it('asks for a new path from the one button under the lanes', async () => {
    const wrapper = mountLanes([pathLane('a', 50), pathLane('b', 50)]);

    await wrapper.get('[data-path-add]').trigger('click');

    expect(wrapper.emitted('addPath')).toEqual([[]]);
  });

  it('asks to remove the path of the button that was clicked, and names it', async () => {
    const wrapper = mountLanes([pathLane('a', 50), pathLane('b', 50)]);
    const buttons = wrapper.findAll('[data-path-remove]');

    expect(buttons.map((button) =>
      button.attributes('aria-label'))).toEqual(['Remove Path a, 50%', 'Remove Path b, 50%']);

    await buttons[1]?.trigger('click');

    expect(wrapper.emitted('removePath')).toHaveLength(1);
    expect(wrapper.emitted('removePath')?.[0]?.[0]).toMatchObject({ parentId: 'b' });
  });

  it('keeps the last path: one path has no remove button', () => {
    const wrapper = mountLanes([pathLane('a', 100)]);

    expect(wrapper.find('[data-path-remove]').exists()).toBe(false);
    expect(wrapper.find('[data-path-add]').exists()).toBe(true);
  });

  it('shows no path buttons to a viewer, and none on a check without paths', () => {
    const viewer = mountLanes([pathLane('a', 50), pathLane('b', 50)], { readOnly: true });
    const check = mountLanes([pathLane('a', 50), pathLane('b', 50)], { canAddPath: false });

    expect(viewer.find('[data-path-add], [data-path-remove]').exists()).toBe(false);
    expect(check.find('[data-path-add], [data-path-remove]').exists()).toBe(false);
  });
});
