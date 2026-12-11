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

import { VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, RouterLinkStub, type VueWrapper } from '@vue/test-utils';
import { createPinia } from 'pinia';
import { afterEach, describe, expect, it, vi } from 'vitest';

import words from '../i18n/en.json';

const replace = vi.hoisted(() => vi.fn<(to: string) => Promise<void>>());

vi.mock('vue-router', () => ({
  useRouter: () => ({ replace }),
  useRoute: () => ({ query: {} }),
}));

type Step = {
  key: string;
  title: string;
  description: string;
  required: boolean;
  complete: boolean;
  status: string;
  instructions: string[];
  action: {
    type: string;
    method: string;
    endpoint: string;
    pollEndpoint: string | null;
  };
  fields: Array<{
    key: string;
    label: string;
    type: string;
    required: boolean;
    help: string | null;
  }>;
  useSharedAction: null;
};

function step(key: string, over: Partial<Step>): Step {
  return {
    key,
    title: `${key} title`,
    description: `${key} description`,
    required: false,
    complete: false,
    status: 'x',
    instructions: [],
    action: {
      type: 'save_credentials',
      method: 'PUT',
      endpoint: '/x',
      pollEndpoint: null,
    },
    fields: [],
    useSharedAction: null,
    ...over,
  };
}

const idField = {
  key: 'clientId',
  label: 'Client ID',
  type: 'text',
  required: true,
  help: null,
};

function stubBot(steps: Step[]): string[] {
  const calls: string[] = [];

  vi.stubGlobal(
    'fetch',
    vi.fn(async (request: Request) => {
      const path = new URL(request.url).pathname;

      calls.push(`${request.method} ${path}`);

      if (path.endsWith('/system/setup/wizard'))
        return Response.json({ data: { complete: false, steps } });

      return Response.json({ data: {} });
    }),
  );

  return calls;
}

async function mountWizard(): Promise<VueWrapper> {
  vi.resetModules();
  const { i18n } = await import('@/i18n');

  i18n.global.mergeLocaleMessage('en', words);
  const { queryClient } = await import('@/api/queryClient');
  const SetupView = (await import('../SetupView.vue')).default;
  const wrapper: VueWrapper = mount(SetupView, {
    global: {
      plugins: [createPinia(), [VueQueryPlugin, { queryClient }], i18n],
      stubs: { RouterLink: RouterLinkStub },
    },
  });

  await flushPromises();

  return wrapper;
}

function button(wrapper: VueWrapper, label: string) {
  return wrapper.findAll('button').find((b) => b.text() === label);
}

afterEach(() => {
  vi.unstubAllGlobals();
  replace.mockReset();
});

describe('the setup wizard', () => {
  it('draws one step per step the server lists, then the finish step', async () => {
    stubBot([
      step('twitch_app', { required: true, fields: [idField] }),
      step('platform_bot', { action: {
        type: 'oauth_redirect',
        method: 'GET',
        endpoint: '/b',
        pollEndpoint: '/s',
      } }),
    ]);

    const wrapper = await mountWizard();

    expect(wrapper.text()).toContain('twitch_app title');
    expect(wrapper.text()).toContain('Step 1 of 3');
  });

  it('tells the owner plainly that self-host has every feature', async () => {
    stubBot([step('twitch_app', { required: true, fields: [idField] })]);
    const wrapper = await mountWizard();

    expect(wrapper.get('[data-everything-on]').text()).toBe(words.site.setup.everythingOn);
    expect(words.site.setup.everythingOn).toContain('every feature is on');
  });

  it('pins the page to the top while the steps show, so nothing moves between steps', async () => {
    stubBot([step('twitch_app', { required: true, fields: [idField] })]);
    const wrapper = await mountWizard();
    const classes = wrapper.get('main').classes();

    expect(classes).not.toContain('justify-center');
    expect(classes).toContain('justify-start');
  });

  it('centers the page only while it loads', async () => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => undefined)));
    const wrapper = await mountWizard();

    expect(wrapper.get('main').classes()).toContain('justify-center');
  });

  it('blocks Next while a required step is not complete', async () => {
    stubBot([step('twitch_app', { required: true, fields: [idField] })]);
    const wrapper = await mountWizard();

    expect(button(wrapper, 'Next')!.attributes('disabled')).toBeDefined();
  });

  it('lets the person skip the optional bot account step and reach the finish step', async () => {
    stubBot([
      step('twitch_app', {
        required: true,
        complete: true,
        fields: [idField],
      }),
      step('platform_bot', {
        title: 'Authorize the bot account (optional)',
        action: {
          type: 'oauth_redirect',
          method: 'GET',
          endpoint: '/b',
          pollEndpoint: '/s',
        },
      }),
    ]);

    const wrapper = await mountWizard();

    await button(wrapper, 'Next')!.trigger('click');

    expect(wrapper.text()).toContain('Authorize the bot account (optional)');

    const skip = button(wrapper, 'Skip');

    expect(skip).toBeDefined();
    expect(skip!.attributes('disabled')).toBeUndefined();
    expect(skip!.attributes('data-variant')).toBe('outline');

    await skip!.trigger('click');

    expect(wrapper.text()).toContain('Finish setup');
  });

  it('calls setup/complete from the finish step and then leaves for the dashboard', async () => {
    const calls = stubBot([step('twitch_app', {
      required: true,
      complete: true,
      fields: [idField],
    })]);
    const wrapper = await mountWizard();

    await button(wrapper, 'Next')!.trigger('click');
    await button(wrapper, 'Finish setup')!.trigger('click');
    await flushPromises();

    expect(calls).toContain('POST /api/v1/system/setup/complete');
    expect(replace).toHaveBeenCalledWith('/app');
  });

  it('has one h1, the current step title, and the brand is a link home', async () => {
    stubBot([
      step('twitch_app', { required: true, fields: [idField] }),
      step('platform_bot', {}),
    ]);

    const wrapper = await mountWizard();
    const headings = wrapper.findAll('h1');

    expect(headings).toHaveLength(1);
    expect(headings[0]!.text()).toBe('twitch_app title');
    expect(wrapper.find('[data-slot="task-brand"]').text()).toBe('NomNomzBot setup');
  });

  it('makes the finish title the h1 on the finish step', async () => {
    stubBot([step('twitch_app', {
      required: true,
      complete: true,
      fields: [idField],
    })]);

    const wrapper = await mountWizard();

    await button(wrapper, 'Next')!.trigger('click');

    expect(wrapper.findAll('h1')).toHaveLength(1);
    expect(wrapper.get('h1').text()).toBe('Finish setup');
  });

  it('draws the stepper and the card on one width grid: both fill the one wizard column', async () => {
    stubBot([step('twitch_app', { required: true, fields: [idField] })]);

    const wrapper = await mountWizard();
    const column = wrapper.get('[data-slot="task-column"]');
    const stepper = column.get(':scope > nav');
    const card = column.get(':scope > [data-slot="panel-card"]');

    // The column sets the width once; each child takes all of it, so the two edges line up.
    expect(column.classes()).toContain('max-w-xl');
    expect(stepper.classes()).toContain('w-full');
    expect(card.classes()).toContain('w-full');
  });

  it('puts Back left of Next in one row at the wizard width', async () => {
    stubBot([step('twitch_app', { required: true, fields: [idField] })]);

    const wrapper = await mountWizard();
    const row = wrapper.get('[data-slot="wizard-actions"]');
    const labels = row.findAll('button').map((b) => b.text());

    expect(labels).toEqual(['Back', 'Next']);
    expect(wrapper.get('[data-slot="task-column"]').classes()).toContain('max-w-xl');
  });

  it('shows the unknown step, not a form, for a step key the page does not know', async () => {
    stubBot([step('mystery_step', { required: true })]);

    const wrapper = await mountWizard();

    expect(wrapper.find('[data-slot="unknown-step"]').exists()).toBe(true);
    expect(wrapper.find('form, input').exists()).toBe(false);
    expect(wrapper.text()).toContain(words.site.setup.unknownStep.title);
  });

  it('keeps Next working for an optional unknown step and blocks it for a required one', async () => {
    stubBot([
      step('mystery_step', { required: false }),
      step('twitch_app', { required: true, fields: [idField] }),
    ]);

    const wrapper = await mountWizard();
    const skip = button(wrapper, 'Skip');

    expect(skip!.attributes('disabled')).toBeUndefined();

    await skip!.trigger('click');

    expect(wrapper.get('h1').text()).toBe('twitch_app title');
  });

  it('blocks Next on a required unknown step', async () => {
    stubBot([step('mystery_step', { required: true })]);

    const wrapper = await mountWizard();

    expect(button(wrapper, 'Next')!.attributes('disabled')).toBeDefined();
  });

  it('does not call setup/complete before the finish step', async () => {
    const calls = stubBot([step('twitch_app', {
      required: true,
      complete: true,
      fields: [idField],
    })]);

    await mountWizard();

    expect(calls).not.toContain('POST /api/v1/system/setup/complete');
  });
});
