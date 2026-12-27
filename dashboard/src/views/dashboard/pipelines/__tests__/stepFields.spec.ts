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

import { describe, expect, it } from 'vitest';

import type { PipelineActionDescriptor, PipelineActionField, PipelineStep } from '@/api/pipelines';
import { lookup } from '@/lib/array';

import {
  actionRows,
  blockRows,
  chancePercent,
  choiceContext,
  type FieldRow,
  itemText,
  listItem,
  settingsAfter,
  stepProblems,
} from '../components/stepFields';

function step(over: Partial<PipelineStep>): PipelineStep {
  return {
    id: 's1',
    parent_step_id: null,
    branch: null,
    block_kind: null,
    block_config: null,
    order: 0,
    action: { type: 'block' },
    condition: null,
    continue_on_error: false,
    stop_on_match: false,
    ...over,
  };
}

function field(over: Partial<PipelineActionField>): PipelineActionField {
  return {
    name: 'message',
    kind: 'text',
    required: false,
    repeatable: false,
    description: null,
    templated: false,
    declaresVariable: false,
    ...over,
  };
}

const labels = { 'pipelineField.message': 'Message' } as const satisfies Record<string, string>;
const words = {
  t: (key: string) =>
    lookup(labels, key) ?? key,
  te: (key: string) =>
    key in labels,
  text: (_text: unknown, fallback: string) =>
    fallback,
};

const brief = (rows: FieldRow[]): string[] =>
  rows.map((row) =>
    `${row.name}:${row.control}:${String(row.value)}`);

describe('the choices a picker narrows by', () => {
  it('holds the closed choices that are set, and nothing else', () => {
    const rows = actionRows(
      step({
        action: {
          type: 'playlist_add',
          provider: 'youtube',
          playlist_id: 'PL1',
          track_uri: 'x',
        },
      }),
      {
        type: 'playlist_add',
        fields: [
          field({
            name: 'provider',
            kind: 'enum',
            options: ['spotify', 'youtube'],
          }),
          field({ name: 'playlist_id', kind: 'music_playlist' }),
          field({ name: 'track_uri', kind: 'text' }),
        ],
      } as unknown as PipelineActionDescriptor,
      words,
    );

    expect(choiceContext(rows)).toEqual({ provider: 'youtube' });
  });

  it('leaves out a choice that is not set, so the bot uses its active service', () => {
    const rows = actionRows(
      step({ action: { type: 'playlist_add', playlist_id: 'PL1' } }),
      {
        type: 'playlist_add',
        fields: [field({
          name: 'provider',
          kind: 'enum',
          options: ['spotify', 'youtube'],
        })],
      } as unknown as PipelineActionDescriptor,
      words,
    );

    expect(choiceContext(rows)).toEqual({});
  });
});

describe('the nested scene action form', () => {
  const nestedDescriptor = {
    type: 'obs_show_nested_scene',
    fields: [
      field({
        name: 'scene',
        kind: 'obs_nested_scene',
        required: true,
      }),
      field({ name: 'visible', kind: 'boolean' }),
      field({
        name: 'target',
        kind: 'enum',
        options: ['program', 'preview'],
      }),
    ],
  } as unknown as PipelineActionDescriptor;

  it('picks the scene from the nested scenes and offers program or preview as a closed choice', () => {
    const rows = actionRows(
      step({ action: {
        type: 'obs_show_nested_scene',
        scene: 'Ending',
        target: 'preview',
      } }),
      nestedDescriptor,
      words,
    );

    expect(brief(rows)).toEqual(['scene:pick:Ending', 'visible:switch:false', 'target:choice:preview']);
    expect(rows[0]?.kind).toBe('obs_nested_scene');

    expect(rows[2]?.choices.map((choice) =>
      choice.value)).toEqual(['program', 'preview']);
  });
});

describe('the picks a picker narrows by', () => {
  const obsDescriptor = {
    type: 'obs_filter',
    fields: [
      field({ name: 'scene', kind: 'obs_scene' }),
      field({ name: 'source', kind: 'obs_scene_item' }),
      field({ name: 'filter', kind: 'obs_filter' }),
      field({ name: 'code_script_id', kind: 'script' }),
    ],
  } as unknown as PipelineActionDescriptor;

  it('gives the pickers of OBS names a pick control', () => {
    const rows = actionRows(step({ action: { type: 'obs_filter' } }), obsDescriptor, words);

    expect(rows.map((row) =>
      row.control)).toEqual(['pick', 'pick', 'pick', 'pick']);
  });

  it('holds the saved scene and source, so the source list narrows by the scene and the filter list by the source', () => {
    const rows = actionRows(
      step({
        action: {
          type: 'obs_filter',
          scene: 'Gameplay',
          source: 'Webcam',
          filter: 'Chroma Key',
          code_script_id: 'abc',
        },
      }),
      obsDescriptor,
      words,
    );

    expect(choiceContext(rows)).toEqual({ scene: 'Gameplay', source: 'Webcam' });
  });

  it('leaves out a parent that is not saved yet, so the list shows everything it can', () => {
    const rows = actionRows(step({ action: { type: 'obs_filter', source: '' } }), obsDescriptor, words);

    expect(choiceContext(rows)).toEqual({});
  });
});

describe('the Discord server a channel list narrows by', () => {
  const discordDescriptor = {
    type: 'send_discord_message',
    fields: [
      field({ name: 'server', kind: 'discord_server' }),
      field({ name: 'channel', kind: 'discord_channel' }),
    ],
  } as unknown as PipelineActionDescriptor;

  it('holds the saved server, so the channel list shows only that server', () => {
    const rows = actionRows(
      step({ action: {
        type: 'send_discord_message',
        server: 'conn-1',
        channel: '42',
      } }),
      discordDescriptor,
      words,
    );

    expect(choiceContext(rows)).toEqual({ server: 'conn-1' });
  });
});

describe('the settings an edit writes', () => {
  const descriptor = {
    type: 'playlist_add',
    fields: [
      field({
        name: 'provider',
        kind: 'enum',
        options: ['spotify', 'youtube'],
      }),
      field({ name: 'playlist_id', kind: 'music_playlist' }),
      field({ name: 'track_uri', kind: 'text' }),
    ],
  } as unknown as PipelineActionDescriptor;
  const rows = actionRows(
    step({
      action: {
        type: 'playlist_add',
        provider: 'spotify',
        playlist_id: 'PL1',
        track_uri: 'x',
      },
    }),
    descriptor,
    words,
  );
  const named = (name: string): FieldRow =>
    rows.find((row) =>
      row.name === name) as FieldRow;

  it('clears the saved playlist when the provider changes', () => {
    const written = settingsAfter(rows, named('provider'), 'youtube');

    expect(written).toEqual({ provider: 'youtube', playlist_id: undefined });
    expect('playlist_id' in written).toBe(true);
    expect('track_uri' in written).toBe(false);
  });

  it('keeps the playlist when the provider is set to what it already is', () => {
    expect(settingsAfter(rows, named('provider'), 'spotify')).toEqual({ provider: 'spotify' });
  });

  it('writes only the edited setting for a non-choice edit', () => {
    expect(settingsAfter(rows, named('track_uri'), 'y')).toEqual({ track_uri: 'y' });
  });
});

describe('the step form rows', () => {
  it('shows Pick from list as a picker of saved lists that keeps the saved list name', () => {
    const descriptor: PipelineActionDescriptor = {
      type: 'pick_from_list',
      category: { key: 'pipeline.category.pick_lists' },
      description: { key: 'pipeline.pick_from_list.description' },
      fields: [field({
        name: 'list',
        kind: 'pick_list',
        required: true,
      })],
    };
    const rows = actionRows(step({ action: { type: 'pick_from_list', list: 'fight_moves' } }), descriptor, words);

    expect(brief(rows)).toEqual(['list:pick:fight_moves']);
    expect(rows[0]?.kind).toBe('pick_list');
  });

  it('gives each action field the control its kind needs, with its saved value', () => {
    const descriptor: PipelineActionDescriptor = {
      type: 'announce',
      category: { key: 'pipeline.category.chat' },
      description: { key: 'pipeline.announce.description' },
      fields: [
        field({ templated: true }),
        field({ name: 'reason' }),
        field({ name: 'seconds', kind: 'number' }),
        field({ name: 'quiet', kind: 'boolean' }),
        field({
          name: 'color',
          kind: 'enum',
          options: ['blue', 'dark_green'],
        }),
        field({ name: 'args', repeatable: true }),
        field({ name: 'headers', kind: 'key_value_map' }),
        field({ name: 'user_id', kind: 'twitch_user' }),
        field({ name: 'voice', kind: 'voice' }),
        field({ name: 'code_script_id', kind: 'resource_id' }),
      ],
    };
    const rows = actionRows(step({ action: {
      type: 'announce',
      message: 'hi',
      seconds: 3,
      color: 'blue',
    } }), descriptor, words);

    expect(brief(rows)).toEqual([
      'message:lines:hi',
      'reason:line:undefined',
      'seconds:number:3',
      'quiet:switch:false',
      'color:choice:blue',
      'args:list:undefined',
      'headers:map:undefined',
      'user_id:pick:undefined',
      'voice:pick:undefined',
      'code_script_id:line:undefined',
    ]);

    expect(rows[7]?.kind).toBe('twitch_user');
    expect(rows[0]?.label).toBe('Message');
    expect(rows[1]?.label).toBe('Reason');

    expect(rows[4]?.choices).toEqual([
      { value: 'blue', label: 'Blue' },
      { value: 'dark_green', label: 'Dark green' },
    ]);

    expect(rows.every((row) =>
      row.target === 'action')).toBe(true);
  });

  it('saves a list item as an object only when it is a whole JSON object', () => {
    expect(listItem('{"requestType":"GetVersion"}')).toEqual({ requestType: 'GetVersion' });
    expect(listItem('{user}')).toBe('{user}');
    expect(listItem('[1, 2]')).toBe('[1, 2]');
    expect(listItem('hi')).toBe('hi');

    expect(itemText({ requestType: 'GetVersion' })).toBe('{\n  "requestType": "GetVersion"\n}');
    expect(itemText(3)).toBe('3');
  });

  it('lets a case pick how it compares, from the comparisons the engine runs', () => {
    const rows = blockRows(step({
      block_kind: 'switch_case',
      block_config: {
        match: 'raid',
        operator: 'eq',
        is_default: false,
      },
    }), words);

    expect(brief(rows)).toEqual(['match:line:raid', 'operator:choice:eq', 'is_default:switch:false']);

    expect(rows[1]?.choices.map((choice) =>
      choice.value)).toEqual(['eq', 'ne', 'gt', 'lt', 'gte', 'lte', 'contains']);

    expect(rows.every((row) =>
      row.target === 'block_config')).toBe(true);
  });

  it('shows a repeat the settings of its mode only', () => {
    const repeat = blockRows(step({ block_kind: 'loop', block_config: { mode: 'repeat', count: 2 } }), words);
    const each = blockRows(step({ block_kind: 'loop', block_config: { mode: 'foreach' } }), words);

    expect(brief(repeat)).toEqual([
      'mode:choice:repeat',
      'count:number:2',
      'max_iterations:number:undefined',
      'max_loop_runtime_seconds:number:undefined',
    ]);

    expect(brief(each).slice(0, 2)).toEqual(['mode:choice:foreach', 'list_var:line:undefined']);
  });

  it('gives a switch its value, a path its weight, and a check none', () => {
    const choose = step({ block_kind: 'switch', block_config: { value: '{user}' } });
    const path = step({ block_kind: 'random_case', block_config: { weight: 1 } });

    expect(brief(blockRows(choose, words))).toEqual(['value:lines:{user}']);
    expect(brief(blockRows(path, words))).toEqual(['weight:number:1']);

    expect(blockRows(step({ block_kind: 'if' }), words)).toEqual([]);
  });

  it('turns the weights of the paths into a percent chance', () => {
    expect([0, 1, 2].map((position) =>
      chancePercent([1, 1, 2], position))).toEqual([25, 25, 50]);

    expect(chancePercent([0, 0], 0)).toBe(0);
    expect(chancePercent([], 0)).toBe(0);
  });

  // Three equal paths cannot each be a third of 100 in whole percents; the points left go to the first ones, so
  // the chances the fields show still add up to 100.
  it('gives the paths whole percents that add up to 100', () => {
    const weights = [1, 1, 1];
    const chances = weights.map((_weight, position) =>
      chancePercent(weights, position));

    expect(chances).toEqual([34, 33, 33]);

    expect(chances.reduce((sum, each) =>
      sum + each, 0)).toBe(100);
  });

  it('shows the chance of a path in its weight help', () => {
    const percents: Array<number | string> = [];
    const saying = {
      ...words,
      t: (key: string, named: Record<string, string | number> = {}) => {
        const { percent } = named;

        if (percent !== undefined) {
          percents.push(percent);
        }

        return key;
      },
    };
    const path = step({ block_kind: 'random_case', block_config: { weight: 1 } });

    expect(blockRows(path, saying, [1, 1, 1], 0)[0]?.help).toContain('weight.chance');
    expect(blockRows(path, saying, [1, 1, 1], 1)[0]?.help).toContain('weight.chance');
    expect(blockRows(path, saying, [1, 1, 1], 2)[0]?.help).toContain('weight.chance');
    expect(percents).toEqual([34, 33, 33]);

    expect(blockRows(path, words)[0]?.help).toBe('dashboard.pipelines.workbench.blockField.weight.help');
  });

  it('finds the position of a path by its weight when the position is not given', () => {
    const path = step({ block_kind: 'random_case', block_config: { weight: 2 } });

    expect(blockRows(path, words, [1, 1, 2])[0]?.help).toBe(
      'dashboard.pipelines.workbench.blockField.weight.chance dashboard.pipelines.workbench.blockField.weight.help',
    );
  });
});

describe('the problems of a step', () => {
  const sayings = {
    ...labels,
    'dashboard.pipelines.workbench.problem.required.enter': 'Enter {field}',
    'dashboard.pipelines.workbench.problem.required.pick': 'Pick {field}',
    'dashboard.pipelines.workbench.problem.required.choose': 'Choose {field}',
    'dashboard.pipelines.workbench.problem.choice': 'Bad choice {field}',
    'dashboard.pipelines.workbench.problem.min': '{field} at least {min}',
    'dashboard.pipelines.workbench.problem.max': '{field} at most {max}',
  } as const satisfies Record<string, string>;
  const problemWords = {
    t: (key: string, named: Record<string, string | number> = {}) =>
      Object.entries(named).reduce(
        (said, [name, value]) => said.replace(`{${name}}`, String(value)),
        lookup(sayings, key) ?? key,
      ),
    te: (key: string) =>
      key in sayings,
  };
  const descriptor = {
    type: 'announce',
    fields: [
      field({
        name: 'message',
        kind: 'text',
        required: true,
      }),
      field({
        name: 'reward',
        kind: 'reward',
        required: true,
      }),
      field({
        name: 'level',
        kind: 'enum',
        options: ['low', 'high'],
      }),
      {
        ...field({ name: 'volume', kind: 'number' }),
        min: 1,
        max: 10,
      },
    ],
  } as unknown as PipelineActionDescriptor;
  const valid = {
    type: 'announce',
    message: 'Hi',
    reward: 'r1',
    level: 'low',
    volume: 5,
  };
  const problemsOf = (action: Record<string, string | number | undefined>) =>
    stepProblems(step({ action: { ...valid, ...action } as PipelineStep['action'] }), descriptor, problemWords);

  it('is empty for a valid step', () => {
    expect(problemsOf({})).toEqual([]);
  });

  it('names a required field left empty and how to fill it', () => {
    expect(problemsOf({ message: '' })).toEqual([{ field: 'message', message: 'Enter Message' }]);
    expect(problemsOf({ reward: undefined })).toEqual([{ field: 'reward', message: 'Pick Reward' }]);
    expect(problemsOf({ message: 'Hi' })).toEqual([]);
  });

  it('flags a number outside its bounds', () => {
    expect(problemsOf({ volume: 0 })).toEqual([{ field: 'volume', message: 'Volume at least 1' }]);
    expect(problemsOf({ volume: 11 })).toEqual([{ field: 'volume', message: 'Volume at most 10' }]);
    expect(problemsOf({ volume: 10 })).toEqual([]);
  });

  it('flags a choice that is not in the list', () => {
    expect(problemsOf({ level: 'medium' })).toEqual([{ field: 'level', message: 'Bad choice Level' }]);
    expect(problemsOf({ level: 'high' })).toEqual([]);
  });

  it('is empty when the step has no descriptor', () => {
    expect(stepProblems(step({}), undefined, problemWords)).toEqual([]);
  });
});

describe('a switch the bot reads as on until the step says otherwise', () => {
  const switches = [
    ['obs_input_mute', 'muted'],
    ['obs_filter', 'enabled'],
    ['run_pipeline', 'wait'],
    ['vts_set_expression', 'active'],
  ] as const;

  const shown = (type: string, name: string, stored: Record<string, boolean>): string[] => {
    const only = field({
      name,
      kind: 'boolean',
    });
    const action = {
      type,
      ...stored,
    };
    const descriptor = {
      type,
      fields: [only],
    } as unknown as PipelineActionDescriptor;
    const rows = actionRows(step({ action }), descriptor, words);

    return brief(rows);
  };

  it.each(switches)('shows the %s switch as on while the step stores nothing', (type, name) => {
    expect(shown(type, name, {})).toEqual([`${name}:switch:true`]);
  });

  it.each(switches)('shows a stored off of the %s switch as off', (type, name) => {
    expect(shown(type, name, { [name]: false })).toEqual([`${name}:switch:false`]);
  });

  it('leaves every other switch off while nothing is stored', () => {
    expect(shown('obs_show_nested_scene', 'visible', {})).toEqual(['visible:switch:false']);
  });
});
