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
import {
  afterEach,
  beforeEach,
  describe,
  expect,
  it,
  vi,
} from 'vitest';
import { defineComponent, h, ref } from 'vue';
import { toast } from 'vue-sonner';

import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogScrollContent,
  DialogTitle,
} from '@/components/ui/dialog';
import {
  Drawer,
  DrawerContent,
  DrawerDescription,
  DrawerTitle,
} from '@/components/ui/drawer';
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetTitle,
} from '@/components/ui/sheet';
import { Toaster } from '@/components/ui/sonner';
import { toastWithUndo } from '@/composables/useActionToast';
import { i18n } from '@/i18n';

const open = ref(true);

function opened(isOpen: boolean): void {
  open.value = isOpen;
}

const dialog = () =>
  h(Dialog, { open: open.value, 'onUpdate:open': opened }, () =>
    h(DialogContent, null, () => [
      h(DialogTitle, null, () => 'Viewer'),
      h(DialogDescription, null, () => 'What this person may do.'),
    ]));

const scrollDialog = () =>
  h(Dialog, { open: open.value, 'onUpdate:open': opened }, () =>
    h(DialogScrollContent, null, () => [
      h(DialogTitle, null, () => 'Viewer'),
      h(DialogDescription, null, () => 'What this person may do.'),
    ]));

const sheet = () =>
  h(Sheet, { open: open.value, 'onUpdate:open': opened }, () =>
    h(SheetContent, null, () => [
      h(SheetTitle, null, () => 'Viewer'),
      h(SheetDescription, null, () => 'What this person may do.'),
    ]));

const drawer = () =>
  h(Drawer, { open: open.value, 'onUpdate:open': opened }, () =>
    h(DrawerContent, null, () => [
      h(DrawerTitle, null, () => 'Viewer'),
      h(DrawerDescription, null, () => 'What this person may do.'),
    ]));

let mounted: VueWrapper | null = null;

// The test browser has no pointer capture, which a toast takes on every press (to follow a swipe).
beforeEach(() => {
  Element.prototype.setPointerCapture = (): void => undefined;
});

afterEach(() => {
  toast.dismiss();
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

// The dialog starts to listen for outside presses on a timer after it opens.
async function settle(): Promise<void> {
  await flushPromises();
  await new Promise((resolve) => setTimeout(resolve, 0));
  await flushPromises();
}

async function press(element: HTMLElement): Promise<void> {
  element.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true, pointerType: 'mouse' }));
  element.focus();
  element.click();
  await settle();
}

describe.each([
  { name: 'dialog', overlay: dialog },
  { name: 'scrolling dialog', overlay: scrollDialog },
  { name: 'sheet', overlay: sheet },
  { name: 'drawer', overlay: drawer },
])('a toast over an open $name', ({ overlay }) => {
  async function show(): Promise<void> {
    open.value = true;

    mounted = mount(defineComponent({
      setup: () => () => [h(Toaster), h('p', { 'data-page': '' }, 'Page'), overlay()],
    }), { attachTo: document.body, global: { plugins: [i18n] } });

    await settle();
  }

  it('runs its Undo and leaves the overlay open', async () => {
    const undo = vi.fn<() => void>();

    await show();
    toastWithUndo('Timed out for 10 minutes', undo);
    await settle();
    await press(document.querySelector<HTMLElement>('[data-sonner-toast] [data-action]')!);

    expect(undo).toHaveBeenCalledOnce();
    expect(open.value).toBe(true);
  });

  it('still closes on a press on the page behind it', async () => {
    await show();
    await press(document.querySelector<HTMLElement>('[data-page]')!);

    expect(open.value).toBe(false);
  });
});
