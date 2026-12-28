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

import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, describe, expect, it } from 'vitest';
import { defineComponent, h } from 'vue';

import FormDialog from '@/components/layout/FormDialog.vue';
import ReadOnlyScope from '@/components/layout/ReadOnlyScope.vue';
import { joinPendingSaves } from '@/composables/usePendingSaves';
import { i18n } from '@/i18n';

let mounted: VueWrapper | null = null;

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function dialog(extra: Record<string, unknown> = {}): Promise<VueWrapper> {
  mounted = mount(FormDialog, {
    props: {
      open: true,
      title: 'New command',
      action: 'Create command',
      ...extra,
    },
    slots: {
      default: () => [
        h('input', { 'data-testid': 'name', name: 'name' }),
        h('input', { 'data-testid': 'response', name: 'response' }),
      ],
    },
    attachTo: document.body,
    global: { plugins: [i18n] },
  });

  await flushPromises();

  return mounted;
}

function primary(): HTMLButtonElement {
  return document.body.querySelector('[data-form-action]') as HTMLButtonElement;
}

function field(name: string): HTMLInputElement {
  return document.body.querySelector(`[data-testid="${name}"]`) as HTMLInputElement;
}

function press(target: Element, key: string): void {
  target.dispatchEvent(
    new KeyboardEvent('keydown', {
      key,
      bubbles: true,
      cancelable: true,
    }),
  );
}

describe('the form dialog', () => {
  it('puts focus on the first field when it opens', async () => {
    await dialog();

    expect(document.activeElement).toBe(field('name'));
  });

  it('submits once when Enter is pressed in a field', async () => {
    const wrapper = await dialog();

    press(field('name'), 'Enter');
    await flushPromises();

    expect(wrapper.emitted('submit')).toHaveLength(1);
  });

  it('submits once when the primary button is pressed', async () => {
    const wrapper = await dialog();

    primary().click();
    await flushPromises();

    expect(wrapper.emitted('submit')).toHaveLength(1);
  });

  // Cancel after the work is done reads as undoing it, so the owner can name the way out Close or leave it out.
  it.each([
    [undefined, ['Cancel', 'Create command']],
    ['close', ['Close', 'Create command']],
    ['none', ['Create command']],
  ])('with dismiss %s the footer reads %j', async (dismiss, words) => {
    await dialog({ dismiss });

    const buttons = document.body.querySelectorAll('[data-slot="dialog-footer"] button');

    expect(Array.from(buttons, (button) =>
      button.textContent?.trim())).toEqual(words);
  });

  it('blocks a second submit while pending, from Enter and from the button', async () => {
    const wrapper: VueWrapper = await dialog({ pending: true });

    expect(primary().disabled).toBe(true);
    expect(primary().querySelector('[data-slot="button-spinner"]')).not.toBeNull();
    primary().click();
    press(field('name'), 'Enter');
    await flushPromises();

    expect(wrapper.emitted('submit')).toBeUndefined();
  });

  it('blocks closing by Escape and Cancel while pending', async () => {
    const wrapper: VueWrapper = await dialog({ pending: true });

    press(document.body.querySelector('[role="dialog"]') as Element, 'Escape');
    const cancel = document.body.querySelector('[data-form-cancel]') as HTMLButtonElement;

    expect(cancel.disabled).toBe(true);
    cancel.click();
    await flushPromises();

    expect(wrapper.emitted('update:open')).toBeUndefined();
  });

  it('closes on Escape and on Cancel when not pending, without submitting', async () => {
    const wrapper = await dialog();

    press(document.body.querySelector('[role="dialog"]') as Element, 'Escape');
    await flushPromises();

    expect(wrapper.emitted('update:open')?.at(-1)).toEqual([false]);

    (document.body.querySelector('[data-form-cancel]') as HTMLButtonElement).click();
    await flushPromises();
    expect(wrapper.emitted('update:open')).toHaveLength(2);
    expect(wrapper.emitted('submit')).toBeUndefined();
  });

  it('shows a server error above the footer and keeps the typed values', async () => {
    const wrapper = await dialog();

    field('name').value = 'so';
    field('response').value = 'Go follow them';

    await wrapper.setProps({ error: 'That name is already taken.' });
    await flushPromises();

    const alert = document.body.querySelector('[data-form-error]') as Element;

    expect(alert.textContent).toContain('That name is already taken.');
    expect(alert.getAttribute('data-tone')).toBe('error');
    expect(alert.getAttribute('role')).toBe('alert');
    const footer = document.body.querySelector('[data-slot="dialog-footer"]') as Element;

    expect(alert.compareDocumentPosition(footer) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(field('name').value).toBe('so');
    expect(field('response').value).toBe('Go follow them');
  });

  it('disables the fields and the submit inside a locked scope, so nothing can fire', async () => {
    const wrapper = mount(
      defineComponent({
        render: () =>
          h(ReadOnlyScope, { readOnly: true }, () =>
            h(FormDialog, {
              open: true,
              title: 'New command',
              action: 'Create command',
            }, () => [
              h('input', { 'data-testid': 'name', name: 'name' }),
            ]),
          ),
      }),
      { attachTo: document.body, global: { plugins: [i18n] } },
    );

    mounted = wrapper;
    await flushPromises();

    const submits: Event[] = [];

    document.body.addEventListener('submit', (event: Event) =>
      submits.push(event));

    primary().click();
    press(field('name'), 'Enter');
    await flushPromises();

    expect(primary().disabled).toBe(true);
    expect(field('name').matches(':disabled')).toBe(true);
    expect(submits).toHaveLength(0);
    expect(wrapper.findComponent(FormDialog).emitted('submit')).toBeUndefined();
  });

  it('saves a changed part of the form first, and submits only when that worked', async () => {
    const saved: string[] = [];
    let works = false;

    // A part of the form that keeps its own thing (the steps of a picked pipeline), as the step list joins.
    const Part = defineComponent({
      setup() {
        joinPendingSaves({
          dirty: () => true,
          save: async () => {
            saved.push('steps');

            return works;
          },
          discard: () => undefined,
        });

        return () => h('input', { 'data-testid': 'name', name: 'name' });
      },
    });

    mounted = mount(FormDialog, {
      props: {
        open: true,
        title: 'New command',
        action: 'Create command',
      },
      slots: { default: () => [h(Part)] },
      attachTo: document.body,
      global: { plugins: [i18n] },
    });

    await flushPromises();

    primary().click();
    await flushPromises();

    expect(saved).toEqual(['steps']);
    expect(mounted.emitted('submit')).toBeUndefined();

    works = true;
    primary().click();
    await flushPromises();

    expect(saved).toEqual(['steps', 'steps']);
    expect(mounted.emitted('submit')).toHaveLength(1);
  });

  it('sends one submit for a double press while a part of the form still saves', async () => {
    let finish: (works: boolean) => void = () => undefined;
    let saves = 0;

    const SlowPart = defineComponent({
      setup() {
        joinPendingSaves({
          dirty: () => true,
          save: () => {
            saves += 1;

            return new Promise<boolean>((resolve) => {
              finish = resolve;
            });
          },
          discard: () => undefined,
        });

        return () => h('input', { 'data-testid': 'name', name: 'name' });
      },
    });

    mounted = mount(FormDialog, {
      props: {
        open: true,
        title: 'New command',
        action: 'Create command',
      },
      slots: { default: () => [h(SlowPart)] },
      attachTo: document.body,
      global: { plugins: [i18n] },
    });

    await flushPromises();
    primary().click();
    press(field('name'), 'Enter');
    await flushPromises();

    expect(primary().getAttribute('aria-busy')).toBe('true');
    expect(saves).toBe(1);

    finish(true);
    await flushPromises();

    expect(mounted.emitted('submit')).toHaveLength(1);
  });

  it('shows no error area when there is no error', async () => {
    await dialog();

    expect(document.body.querySelector('[data-form-error]')).toBeNull();
  });

  it('has a 36px close X named Close that asks the owner to close', async () => {
    const wrapper = await dialog();
    const close = document.body.querySelector('[data-form-close]') as HTMLButtonElement;

    expect(close).not.toBeNull();
    expect(close.getAttribute('aria-label')).toBe('Close');
    expect(close.classList.contains('size-9')).toBe(true);
    expect(close.querySelector('svg')?.classList.contains('size-5')).toBe(true);

    close.click();
    await flushPromises();

    expect(wrapper.findComponent(FormDialog).emitted('update:open')).toEqual([[false]]);
  });

  it('keeps the dialog open when the close X is pressed while pending', async () => {
    const wrapper = await dialog({ pending: true });

    const close = document.body.querySelector('[data-form-close]') as HTMLButtonElement;

    close.click();
    await flushPromises();

    expect(close.disabled).toBe(true);
    expect(wrapper.findComponent(FormDialog).emitted('update:open')).toBeUndefined();
  });
});
