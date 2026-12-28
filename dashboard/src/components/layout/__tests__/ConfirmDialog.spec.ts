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

import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import ReadOnlyScope from '@/components/layout/ReadOnlyScope.vue';
import { i18n } from '@/i18n';

let mounted: VueWrapper | null = null;

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function dialog(extra: Record<string, unknown> = {}): Promise<VueWrapper> {
  mounted = mount(ConfirmDialog, {
    props: {
      open: true,
      title: 'Delete !so?',
      description: 'This command ran 333 times.',
      action: 'Delete command',
      consequences: ['Chat stops answering !so.', 'The history stays.'],
      ...extra,
    },
    attachTo: document.body,
    global: { plugins: [i18n] },
  });

  await flushPromises();

  return mounted;
}

function actionButton(): HTMLButtonElement {
  return document.body.querySelector('[data-confirm-action]') as HTMLButtonElement;
}

describe('the confirm dialog', () => {
  it('shows the title, the description and every consequence in the blast box', async () => {
    await dialog();

    expect(document.body.querySelector('[role="alertdialog"]')?.textContent).toContain(
      'Delete !so?',
    );

    expect(document.body.textContent).toContain('This command ran 333 times.');
    const items: string[] = Array.from(
      document.body.querySelectorAll('[data-slot="blast-list"] li'),
    ).map((li) => li.textContent ?? '');

    expect(items).toEqual(['Chat stops answering !so.', 'The history stays.']);

    expect(document.body.querySelector('[data-slot="blast-list"]')?.textContent).toContain(
      'What happens',
    );
  });

  it('leaves the blast box out when there are no consequences', async () => {
    await dialog({ consequences: [] });

    expect(document.body.querySelector('[role="alertdialog"]')).not.toBeNull();
    expect(document.body.querySelector('[data-slot="blast-list"]')).toBeNull();
  });

  it('names the action on the red button and puts Cancel before it', async () => {
    await dialog();

    expect(actionButton().textContent).toContain('Delete command');
    const buttons: HTMLButtonElement[] = Array.from(
      document.body.querySelectorAll('[data-slot="alert-dialog-footer"] button'),
    );

    expect(buttons.map((b) => b.textContent?.trim())).toEqual([
      'Cancel',
      'Delete command',
    ]);
  });

  it('emits confirm once when the action is pressed', async () => {
    const wrapper = await dialog();

    actionButton().click();
    await flushPromises();

    expect(wrapper.emitted('confirm')).toHaveLength(1);
  });

  it('closes without confirm on Cancel', async () => {
    const wrapper = await dialog();

    const cancel = document.body.querySelector(
      '[data-slot="alert-dialog-cancel"]',
    ) as HTMLButtonElement;

    cancel.click();
    await flushPromises();

    expect(wrapper.emitted('confirm')).toBeUndefined();
    expect(wrapper.emitted('update:open')?.at(-1)).toEqual([false]);
  });

  it('closes without confirm on Escape', async () => {
    const wrapper = await dialog();

    document.body
      .querySelector('[role="alertdialog"]')
      ?.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));

    await flushPromises();

    expect(wrapper.emitted('confirm')).toBeUndefined();
    expect(wrapper.emitted('update:open')?.at(-1)).toEqual([false]);
  });

  it('disables the action and shows a spinner while pending, so a second press cannot fire', async () => {
    const wrapper: VueWrapper = await dialog({ pending: true });

    expect(actionButton().disabled).toBe(true);
    expect(actionButton().querySelector('[data-slot="button-spinner"]')).not.toBeNull();
    actionButton().click();
    await flushPromises();

    expect(wrapper.emitted('confirm')).toBeUndefined();
  });

  it('disables the action inside a locked scope, so a press cannot confirm', async () => {
    mounted = mount(
      defineComponent({
        render: () =>
          h(ReadOnlyScope, { readOnly: true }, () =>
            h(ConfirmDialog, {
              open: true,
              title: 'Delete !so?',
              action: 'Delete command',
            }),
          ),
      }),
      { attachTo: document.body, global: { plugins: [i18n] } },
    );

    await flushPromises();
    actionButton().click();
    await flushPromises();

    expect(actionButton().disabled).toBe(true);
    expect(mounted.findComponent(ConfirmDialog).emitted('confirm')).toBeUndefined();
  });

  it('shows the failure on one error line and stays open, so the person can try again', async () => {
    const wrapper = await dialog({ error: 'Twitch refused the ad break.' });
    const line = document.body.querySelector('[data-confirm-error]');

    expect(line?.textContent).toContain('Twitch refused the ad break.');
    expect(line?.getAttribute('role')).toBe('alert');
    expect(document.body.querySelector('[role="alertdialog"]')).not.toBeNull();
    expect(wrapper.emitted('update:open')).toBeUndefined();
    expect(actionButton().disabled).toBe(false);
  });

  it('shows no error line when there is no error', async () => {
    await dialog();

    expect(document.body.querySelector('[data-confirm-error]')).toBeNull();
  });

  it('shows no spinner when not pending', async () => {
    await dialog();

    expect(actionButton().disabled).toBe(false);
    expect(actionButton().querySelector('[data-slot="button-spinner"]')).toBeNull();
  });
});
