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

import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { defineComponent, h, ref, type Ref } from 'vue';

import HelperPanel from '@/components/layout/HelperPanel.vue';
import TemplateField from '@/components/layout/TemplateField.vue';
import { i18n } from '@/i18n';
import { lookup } from '@/lib/array';

let mounted: VueWrapper | null = null;
let text: Ref<string>;

// The fetch stand-in answers like the bot: the helper list for a context, wrapped in { data }.
// It is set before the shared client is created, because the client keeps the fetch it finds then.
type Bot = {
  seen: string[];
  channelHeaders: (string | null)[];
  // The names of the pick lists after the first one, which the bot sends on a second page.
  secondPage: string[];
};

const bot: Bot = vi.hoisted(() => {
  const state: Bot = {
    seen: [],
    channelHeaders: [],
    secondPage: [],
  };
  const data = [
    {
      key: 'user',
      descriptionKey: 'template.helper.user',
      sample: 'DukaSoft',
    },
    {
      key: 'user.name',
      descriptionKey: 'template.helper.user_name',
      sample: 'DukaSoft',
    },
    {
      key: 'channel',
      descriptionKey: 'template.helper.channel',
      sample: 'stoney_eagle',
    },
    {
      key: 'args.<n>',
      descriptionKey: 'template.helper.args',
      sample: 'hello',
    },
    {
      key: 'list.pick.<name>',
      descriptionKey: 'template.helper.list_pick',
      sample: 'a pun',
    },
  ];

  const answers = {
    '/api/v1/templates/helpers': data,
    '/api/v1/auth/me': {
      id: 'user-1',
      username: 'moss_mod',
      displayName: 'Moss_Mod',
    },
    '/api/v1/channels': [{
      id: 'channel-1',
      login: 'sunny',
      displayName: 'Sunny',
      role: 'broadcaster',
    }],
    '/api/v1/channels/moderated': [],
    '/api/v1/picklists': [{
      id: 'list-1',
      name: 'live-message',
      items: ['We are live'],
    }],
  } as const satisfies Record<string, unknown>;

  globalThis.fetch = (async (request: Request) => {
    const url = new URL(request.url);

    if (url.pathname === '/api/v1/templates/helpers') {
      state.seen.push(url.pathname + url.search);
      state.channelHeaders.push(request.headers.get('X-Channel-Id'));
    }

    if (url.pathname === '/api/v1/picklists' && url.searchParams.get('Page') === '2') {
      const later = state.secondPage.map((name) => ({
        id: name,
        name,
        items: ['Hello'],
      }));

      return new Response(JSON.stringify({ data: later, hasMore: false }), { status: 200 });
    }

    const body = JSON.stringify({
      data: lookup(answers, url.pathname) ?? [],
      hasMore: url.pathname === '/api/v1/picklists' && state.secondPage.length > 0,
    });

    return new Response(body, { status: 200 });
  }) as typeof fetch;

  return state;
});

beforeEach(() => {
  bot.seen.length = 0;
  bot.channelHeaders.length = 0;
  bot.secondPage.length = 0;
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function host(
  initial: string = '',
  withPanel: boolean = false,
  localNames: string[] = [],
): Promise<HTMLTextAreaElement> {
  text = ref(initial);
  const fieldRef = ref<InstanceType<typeof TemplateField> | null>(null);
  const Host = defineComponent({
    setup: () => () =>
      h('div', [
        h(TemplateField, {
          ref: fieldRef,
          modelValue: text.value,
          'onUpdate:modelValue': (value: string) => (text.value = value),
          label: 'Reply',
          context: 'command',
          localNames,
        }),
        withPanel
          ? h(HelperPanel, { target: fieldRef.value, context: 'command' })
          : null,
      ]),
  });

  mounted = mount(Host, {
    attachTo: document.body,
    global: {
      plugins: [
        i18n,
        [
          VueQueryPlugin,
          { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) },
        ],
      ],
    },
  });

  await flushPromises();

  return document.body.querySelector('textarea') as HTMLTextAreaElement;
}

async function type(
  area: HTMLTextAreaElement,
  value: string,
  caret: number = value.length,
): Promise<void> {
  area.focus();
  area.value = value;
  area.setSelectionRange(caret, caret);
  area.dispatchEvent(new Event('input', { bubbles: true }));
  await flushPromises();
}

async function press(area: HTMLTextAreaElement, key: string): Promise<void> {
  area.dispatchEvent(
    new KeyboardEvent('keydown', {
      key,
      bubbles: true,
      cancelable: true,
    }),
  );

  await flushPromises();
}

function options(): string[] {
  return [...document.body.querySelectorAll('[role="option"]')].map(
    (option) => option.getAttribute('data-helper') ?? '',
  );
}

describe('the template field', () => {
  it('asks the bot for the helpers of its context', async () => {
    await host();

    expect(new Set(bot.seen)).toEqual(new Set(['/api/v1/templates/helpers?context=command']));
  });

  it('asks as the current channel, so the examples show that channel and the signed-in user', async () => {
    await host();

    // The first ask may leave before the channel list arrives; the last one carries the channel.
    expect(bot.channelHeaders.at(-1)).toBe('channel-1');
  });

  it('opens the helper suggestions when a brace is typed', async () => {
    const area = await host();

    expect(options()).toEqual([]);

    await type(area, 'Hi {');

    expect(options()).toEqual(['user', 'user.name', 'channel', 'args.<n>', 'list.pick.<name>', 'list.pick.live-message']);
    expect(document.activeElement).toBe(area);
  });

  // Stoney 2026-12-10: "this should also autocomplete the list options like the code editor".
  it('suggests each pick list of the channel by its name', async () => {
    const area = await host();

    await type(area, 'Hi {list.pick.l');

    expect(options()).toEqual(['list.pick.live-message']);
  });

  it('finds a pick list that comes after the first page of the bot', async () => {
    bot.secondPage.push('zebra-facts');
    const area = await host();

    await type(area, 'Hi {list.pick.z');

    await vi.waitFor(() => expect(options()).toEqual(['list.pick.zebra-facts']));
  });

  it('narrows the suggestions as the person keeps typing', async () => {
    const area = await host();

    await type(area, 'Hi {us');

    expect(options()).toEqual(['user', 'user.name']);
  });

  it('inserts the chosen helper in braces and puts the caret after it', async () => {
    const area = await host();

    await type(area, 'Hi {us there', 6);

    await press(area, 'ArrowDown');
    await press(area, 'Enter');

    expect(text.value).toBe('Hi {user.name} there');
    expect(area.value).toBe('Hi {user.name} there');
    expect(area.selectionStart).toBe('Hi {user.name}'.length);
    expect(area.selectionEnd).toBe('Hi {user.name}'.length);
    expect(options()).toEqual([]);
    expect(document.activeElement).toBe(area);
  });

  it('inserts with Tab as well, and leaves the text alone for a plain Enter when nothing is open', async () => {
    const area = await host();

    await type(area, '{ch');
    await press(area, 'Tab');
    expect(text.value).toBe('{channel}');

    await type(area, 'done');
    const enter: KeyboardEvent = new KeyboardEvent('keydown', {
      key: 'Enter',
      bubbles: true,
      cancelable: true,
    });

    area.dispatchEvent(enter);
    expect(enter.defaultPrevented).toBe(false);
  });

  it('closes the suggestions on Escape and keeps the text', async () => {
    const area = await host();

    await type(area, 'Hi {us');

    await press(area, 'Escape');

    expect(options()).toEqual([]);
    expect(text.value).toBe('Hi {us');
    expect(area.value).toBe('Hi {us');
    expect(document.activeElement).toBe(area);
  });

  it('warns quietly about a placeholder the bot does not know', async () => {
    const area = await host();

    await type(area, 'Hi {user} {nope} {args.2}');

    const warning = document.body.querySelector('[data-template-warning]') as HTMLElement;

    expect(warning.textContent).toBe(i18n.global.t('template.field.unknown', { names: '{nope}' }));
    expect(area.getAttribute('aria-invalid')).not.toBe('true');
  });

  it('shows no warning when every placeholder is known', async () => {
    const area = await host();

    await type(area, 'Hi {user} {args.2}');

    expect(document.body.querySelector('[data-template-warning]')).toBeNull();
  });
});

describe('the variables of the place', () => {
  const rowText = (name: string): string =>
    document.body.querySelector(`[data-helper="${name}"]`)?.textContent ?? '';

  it('lists the variable names beside the bot helpers, labeled as variables', async () => {
    const area = await host('', false, ['greeting', 'tally']);

    await type(area, 'Hi {');

    expect(options()).toEqual(['user', 'user.name', 'channel', 'args.<n>', 'list.pick.<name>', 'list.pick.live-message', 'greeting', 'tally']);
    expect(rowText('greeting')).toContain('{greeting}');
    expect(rowText('greeting')).toContain(i18n.global.t('template.field.variable'));
    expect(rowText('user')).not.toContain(i18n.global.t('template.field.variable'));
  });

  it('narrows the variables as the person types and inserts the chosen one as {name}', async () => {
    const area = await host('', false, ['greeting', 'tally']);

    await type(area, 'Say {gr');

    expect(options()).toEqual(['greeting']);

    await press(area, 'Enter');

    expect(text.value).toBe('Say {greeting}');
    expect(area.selectionStart).toBe('Say {greeting}'.length);
  });

  it('lists a name once when a variable has the name of a bot helper', async () => {
    const area = await host('', false, ['channel']);

    await type(area, '{ch');

    expect(options()).toEqual(['channel']);
  });
});

// The panel keeps every group collapsed; a press on each header opens them all.
async function openGroups(): Promise<void> {
  for (const trigger of document.body.querySelectorAll<HTMLElement>('[data-helper-group-trigger]')) {
    trigger.click();
  }

  await flushPromises();
}

describe('the helper panel', () => {
  it('lists every helper with its description and sample', async () => {
    await host('', true);
    await openGroups();

    const row = document.body.querySelector('[data-helper-row="user.name"]') as HTMLElement;

    expect(row.textContent).toContain('{user.name}');
    expect(row.textContent).toContain(i18n.global.t('template.helper.user_name'));
    expect(row.textContent).toContain('DukaSoft');
  });

  it('inserts at the caret the field remembered, even after focus moved away', async () => {
    const area: HTMLTextAreaElement = await host('ab cd', true);

    await type(area, 'ab cd', 2);

    area.blur();
    await openGroups();

    (document.body.querySelector('[data-helper-row="user"]') as HTMLElement).click();
    await flushPromises();

    expect(text.value).toBe('ab{user} cd');
    expect(area.selectionStart).toBe('ab{user}'.length);
    expect(document.activeElement).toBe(area);
  });

  it('shows the helper toggle at rest as a 36px control, not only while the field has focus', async () => {
    await host('ab cd');

    const toggle = document.body.querySelector<HTMLElement>('[data-helper-toggle]')!;

    expect(toggle.className).not.toContain('opacity-0');
    expect(toggle.className).not.toContain('h-6');
    expect(toggle.className).toContain('h-9');
    expect(toggle.className).not.toContain('text-xs');
  });

  it('opens its own full helper panel and inserts the pressed helper at the caret', async () => {
    const area: HTMLTextAreaElement = await host('ab cd');

    expect(document.body.querySelector('[data-template-panel]')).toBeNull();

    await type(area, 'ab cd', 2);

    (document.body.querySelector('[data-helper-toggle]') as HTMLElement).click();
    await flushPromises();
    await openGroups();

    const rows: string[] = [...document.body.querySelectorAll('[data-template-panel] [data-helper-row]')]
      .map((row) => row.getAttribute('data-helper-row') ?? '');

    expect(rows).toEqual([
      'user',
      'user.name',
      'channel',
      'args.<n>',
      'list.pick.<name>',
      'list.pick.live-message',
    ]);

    (document.body.querySelector('[data-helper-row="user.name"]') as HTMLElement).click();
    await flushPromises();

    expect(text.value).toBe('ab{user.name} cd');
  });

  it('replaces the selected text when something is selected', async () => {
    const area: HTMLTextAreaElement = await host('ab cd', true);

    await type(area, 'ab cd', 0);
    area.setSelectionRange(0, 2);

    area.dispatchEvent(new Event('select', { bubbles: true }));
    await openGroups();

    (document.body.querySelector('[data-helper-row="channel"]') as HTMLElement).click();
    await flushPromises();

    expect(text.value).toBe('{channel} cd');
  });
});
