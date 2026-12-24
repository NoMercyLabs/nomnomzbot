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

// The chat message box, measured on a touch phone and with a mouse. The keyboard is simulated by making the
// page shorter, as Chrome on Android does with interactive-widget=resizes-content.
import { devices, expect, type Locator, type Page, test } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/chat-composer.html';
const HEIGHT = 844;
const HEIGHT_WITH_KEYBOARD = 500;
const WIDTHS = [360, 390] as const;

test.use({
  headless: true,
  hasTouch: true,
  isMobile: true,
  // The Android user agent: the editor handles Enter differently for an Android keyboard.
  userAgent: devices['Pixel 5'].userAgent,
});

async function openChat(page: Page, width: number, query = ''): Promise<void> {
  await page.setViewportSize({
    width,
    height: HEIGHT,
  });

  await page.goto(`${PAGE_URL}${query}`, { timeout: 300_000 });
  await page.locator('body[data-ready="true"]').waitFor({ timeout: 120_000 });
  await page.locator('[data-composer]').waitFor();
}

async function openKeyboard(page: Page, width: number): Promise<void> {
  await composer(page).tap();

  await page.setViewportSize({
    width,
    height: HEIGHT_WITH_KEYBOARD,
  });
}

async function closeKeyboard(page: Page, width: number): Promise<void> {
  await page.setViewportSize({
    width,
    height: HEIGHT,
  });
}

function composer(page: Page): Locator {
  return page.locator('[data-composer]');
}

function sendButton(page: Page): Locator {
  return page.locator('form:has([data-composer]) button[type="submit"]');
}

function emoteButton(page: Page): Locator {
  return page.locator('[data-emote-picker]');
}

function bottomBar(page: Page): Locator {
  return page.locator('[data-slot="bottom-bar"]');
}

function linesWith(page: Page, text: string): Locator {
  return page.locator('[data-line-id]', { hasText: text });
}

type Box = NonNullable<Awaited<ReturnType<Locator['boundingBox']>>>;

async function boxOf(locator: Locator): Promise<Box> {
  const box = await locator.boundingBox();

  if (box === null)
    throw new Error('not on screen');

  return box;
}

// The field's corner against the Send circle: the outer radius is the inner radius plus the gap between them.
function corners(): { field: number; concentric: number } {
  const field = document.querySelector('[data-composer-box]') as HTMLElement;
  const send = field.querySelector('button[type="submit"]') as HTMLElement;
  const outer = field.getBoundingClientRect();
  const inner = send.getBoundingClientRect();

  const radiusOf = (element: HTMLElement, height: number): number => {
    const drawn = Number.parseFloat(getComputedStyle(element).borderTopRightRadius);

    return Math.min(drawn, height / 2);
  };

  return {
    field: radiusOf(field, outer.height),
    concentric: radiusOf(send, inner.height) + (outer.right - inner.right),
  };
}

// Types until the box holds five lines or more, the way a long message arrives from a keyboard.
async function typeFiveLines(page: Page): Promise<void> {
  const box = composer(page);

  await box.click();

  for (let i = 0; i < 40; i++) {
    const height = await box.evaluate((element) =>
      element.scrollHeight);

    if (height >= 5 * 28) return;

    await page.keyboard.insertText('a long chat message ');
  }

  throw new Error('the box never reached five lines');
}

// The category pictures that the strip shows only in part. The button's own padding may be cut.
function cutIcons(rail: Element): number {
  const view = rail.getBoundingClientRect();

  return [...rail.querySelectorAll('button > *')].filter((picture) => {
    const icon = picture.getBoundingClientRect();
    const shown = Math.min(icon.right, view.right) - Math.max(icon.left, view.left);

    return shown > 0.5 && shown < icon.width - 0.5;
  }).length;
}

// Where an element's first letter is drawn, its padding left out.
function textLeft(element: Element): number {
  const range = document.createRange();

  range.selectNodeContents(element);

  return range.getBoundingClientRect().left;
}

function drawnInRed(element: Element): boolean {
  const probe = document.createElement('i');

  probe.style.color = 'var(--destructive)';
  element.after(probe);

  const red = getComputedStyle(probe).color;

  probe.remove();

  return getComputedStyle(element).color === red;
}

function sideways(): number {
  return document.documentElement.scrollWidth - document.documentElement.clientWidth;
}

for (const width of WIDTHS) {
  test.describe(`at ${width}`, () => {
    test('the box, the emote button and Send are one rounded field', async ({ page }) => {
      await openChat(page, width);
      await composer(page).fill('hello');

      const field = page.locator('[data-composer-box]');
      const outer = await boxOf(field);
      const send = await boxOf(sendButton(page));
      const emote = await boxOf(emoteButton(page));
      const form = await boxOf(page.locator('form:has([data-composer])'));

      expect(outer.width).toBeGreaterThanOrEqual(form.width - 1);
      await expect(field.locator('button[type="submit"]')).toHaveCount(1);
      await expect(field.locator('[data-emote-picker]')).toHaveCount(1);
      await expect(field).toHaveCSS('border-top-style', 'solid');
      // The box draws no frame of its own; the field around it does.
      await expect(composer(page)).toHaveCSS('border-left-width', '0px');
      await expect(composer(page)).toHaveCSS('font-size', '16px');
      await expect(sendButton(page)).toHaveAccessibleName('Send');
      await expect(sendButton(page)).toHaveText('');
      expect(Math.min(send.width, send.height)).toBeGreaterThanOrEqual(44);
      expect(Math.min(emote.width, emote.height)).toBeGreaterThanOrEqual(44);

      const radius = await page.evaluate(corners);

      expect(Math.abs(radius.field - radius.concentric)).toBeLessThanOrEqual(1);

      // The two buttons in the field have one shape, also while the emote button shows its pressed state.
      const round = await sendButton(page).evaluate((button) =>
        getComputedStyle(button).borderTopRightRadius);

      await expect(emoteButton(page)).toHaveCSS('border-top-right-radius', round);
    });

    test('Send appears only with text and the text stays where it is', async ({ page }) => {
      await openChat(page, width);

      await expect(sendButton(page)).toHaveCount(0);

      const empty = await boxOf(composer(page));

      await composer(page).fill('hello');
      await expect(sendButton(page)).toBeVisible();

      const typed = await boxOf(composer(page));

      expect(typed.x).toBe(empty.x);
      expect(typed.y).toBe(empty.y);
      await expect(composer(page)).toHaveAttribute('enterkeyhint', 'send');
    });

    test('long text grows the field and the buttons stay at its bottom', async ({ page }) => {
      await openChat(page, width);
      await composer(page).fill('a long chat message '.repeat(20));

      const field = await boxOf(page.locator('[data-composer-box]'));
      const send = await boxOf(sendButton(page));

      expect(field.height).toBeGreaterThan(100);
      expect(field.height).toBeLessThanOrEqual(140);
      expect(field.y + field.height - (send.y + send.height)).toBeLessThanOrEqual(6);
      expect(await page.evaluate(sideways)).toBe(0);
    });

    test('a growing field keeps the newest message in view', async ({ page }) => {
      await openChat(page, width);

      await expect(page.locator('[data-line-id]').last()).toBeInViewport({ ratio: 1 });

      await typeFiveLines(page);

      await expect(page.locator('[data-line-id]').last()).toBeInViewport({ ratio: 1 });
    });

    test('long text keeps its bottom padding at the end of the scroll', async ({ page }) => {
      await openChat(page, width);
      await typeFiveLines(page);
      await typeFiveLines(page);
      await page.keyboard.insertText('the end');

      const box = await boxOf(composer(page));
      const text = await boxOf(composer(page).locator('p').last());

      expect(box.y + box.height - (text.y + text.height)).toBeGreaterThanOrEqual(7);
    });

    test('the emote tray clears the focus ring and cuts no category icon', async ({ page }) => {
      await openChat(page, width);
      await composer(page).tap();
      await emoteButton(page).tap();

      const tray = page.locator('[data-picker]');

      await expect(tray).toBeVisible();
      const field = await boxOf(page.locator('[data-composer-box]'));
      const rail = tray.locator('[data-picker-rail] nav');

      // The ring is 3px outside the field. Polled: the tray slides into place.
      await expect.poll(async () => {
        const box = await boxOf(tray);

        return field.y - (box.y + box.height);
      }).toBeGreaterThanOrEqual(3);

      await expect.poll(() =>
        rail.evaluate(cutIcons)).toBe(0);

      await rail.evaluate((element) =>
        element.scrollTo({ left: element.scrollWidth }));

      await expect.poll(() =>
        rail.evaluate(cutIcons)).toBe(0);
    });

    test('the open emote tray leaves the newest line above it', async ({ page }) => {
      await openChat(page, width);
      await composer(page).tap();

      const tray = page.locator('[data-picker]');
      const newest = page.locator('[data-line-id]').last();

      await expect(newest).toBeInViewport({ ratio: 1 });
      const line = await boxOf(newest);

      await emoteButton(page).tap();
      await expect(tray).toBeVisible();

      await expect.poll(async () => {
        const lifted = await boxOf(newest);
        const { y } = await boxOf(tray);

        return y - (lifted.y + lifted.height);
      }).toBeGreaterThanOrEqual(0);

      await expect(newest).toBeInViewport({ ratio: 1 });

      const field = await boxOf(page.locator('[data-composer-box]'));

      await emoteButton(page).tap();
      await expect(tray).toBeHidden();

      // The room goes with the tray and the field never moved.
      expect(await boxOf(page.locator('[data-composer-box]'))).toEqual(field);

      // The newest line is back where it was before the tray.
      await expect.poll(() =>
        boxOf(newest)).toEqual(line);
    });

    test('Enter sends a command whose user list is open with nothing chosen', async ({ page }) => {
      await openChat(page, width);
      await openKeyboard(page, width);
      await composer(page).pressSequentially('!hug ');

      await expect(page.locator('[data-suggestion]').first()).toBeVisible();

      // Android asks for a new line instead of sending an Enter key.
      await composer(page).evaluate((box) =>
        box.dispatchEvent(new InputEvent('beforeinput', {
          inputType: 'insertParagraph',
          bubbles: true,
          cancelable: true,
        })));

      await expect(linesWith(page, '!hug')).toHaveCount(1);
      await expect(composer(page)).toHaveText('');
    });

    test('an exclamation mark alone lists every command, and the arrows keep the chosen one in sight', async ({ page }) => {
      await openChat(page, width);
      await openKeyboard(page, width);
      await composer(page).pressSequentially('!');

      const rows = page.locator('[data-suggestion]');

      await expect(rows).toHaveCount(33);
      await expect(rows.first()).toBeInViewport({ ratio: 1 });
      await expect(rows.last()).not.toBeInViewport();

      await composer(page).press('ArrowUp');
      await expect(rows.last()).toHaveAttribute('aria-selected', 'true');
      await expect(rows.last()).toBeInViewport({ ratio: 1 });
      await expect(page.locator('[data-composer-box]')).toBeInViewport({ ratio: 1 });
    });

    // Stoney 2026-12-24: "when raiding someone i want full autocomplete on live people matching my terms".
    test('a raid lists the live channels, and a tap puts the channel in the box', async ({ page }) => {
      await openChat(page, width);
      await openKeyboard(page, width);
      await composer(page).pressSequentially('!raid crumb');

      const rows = page.locator('[data-suggestion]');

      await expect(rows).toHaveCount(3);

      const list = await boxOf(page.locator('[data-suggestions]'));
      const viewers = await boxOf(rows.first().getByText(/12[.,]345/u));

      expect(viewers.x + viewers.width).toBeLessThanOrEqual(list.x + list.width);
      expect(await page.evaluate(sideways)).toBe(0);

      await rows.nth(1).tap();
      await expect(composer(page)).toHaveText('!raid crumbly ');
      await expect(rows).toHaveCount(0);

      await composer(page).fill('!raid nobody');
      await expect(page.locator('[data-argument-hint]')).toContainText('nobody');
    });

    test('the argument hint and the count both stand above the field', async ({ page }) => {
      await openChat(page, width);
      await composer(page).fill(`!sr ${'a long chat message '.repeat(22)}`);

      // Back to the word after the command: the count and the hint show together only there.
      await composer(page).locator('p').evaluate((line) =>
        getSelection()?.collapse(line.firstChild, '!sr '.length));

      const hint = page.locator('[data-argument-hint]');

      await expect(hint).toBeVisible();

      const line = await boxOf(hint);
      const count = await boxOf(page.locator('[data-composer-count]'));
      const field = await boxOf(page.locator('[data-composer-box]'));
      const form = await boxOf(page.locator('form:has([data-composer])'));

      expect(line.y + line.height).toBeLessThanOrEqual(count.y);
      expect(count.y + count.height).toBeLessThanOrEqual(field.y);
      expect(field.width).toBeGreaterThanOrEqual(form.width - 1);
      expect(await page.evaluate(sideways)).toBe(0);

      // The hint starts where the typed text starts.
      const textStart = await composer(page).locator('p').evaluate(textLeft);

      expect(Math.abs(await hint.evaluate(textLeft) - textStart)).toBeLessThanOrEqual(1);
      await expect(page.locator('[data-line-id]').last()).toBeInViewport({ ratio: 1 });
    });

    test('the open keyboard puts the field on it and keeps the newest line', async ({ page }) => {
      await openChat(page, width);
      await expect(bottomBar(page)).toBeVisible();

      await openKeyboard(page, width);

      await expect(bottomBar(page)).toBeHidden();
      await expect(page.locator('[data-line-id]').last()).toBeInViewport();

      const field = await boxOf(page.locator('[data-composer-box]'));

      expect(HEIGHT_WITH_KEYBOARD - (field.y + field.height)).toBeLessThanOrEqual(16);

      await closeKeyboard(page, width);

      await expect(bottomBar(page)).toBeVisible();
    });

    test('a send by the keyboard key is learned and hides Send while the keyboard is open', async ({ page }) => {
      await openChat(page, width);
      await openKeyboard(page, width);
      await composer(page).pressSequentially('first one');
      await page.keyboard.press('Enter');

      await expect(linesWith(page, 'first one')).toHaveCount(1);
      await expect(composer(page)).toHaveText('');
      await expect(composer(page)).toBeFocused();

      await composer(page).pressSequentially('second one');

      await expect(sendButton(page)).toHaveCount(0);

      await closeKeyboard(page, width);

      await expect(sendButton(page)).toBeVisible();

      expect(await page.evaluate(() =>
        localStorage.getItem('nnz.chat.keyboard-send'))).toBe('true');
    });

    test('a send without the on-screen keyboard, or by the button, proves nothing', async ({ page }) => {
      await openChat(page, width);
      await composer(page).pressSequentially('by a real keyboard');
      await page.keyboard.press('Enter');
      await openKeyboard(page, width);
      await composer(page).pressSequentially('by the button');
      await sendButton(page).tap();

      await expect(linesWith(page, 'by the button')).toHaveCount(1);

      await composer(page).pressSequentially('still here');

      await expect(sendButton(page)).toBeVisible();
    });

    test('tapping Send or the emote button keeps the keyboard', async ({ page }) => {
      await openChat(page, width);
      await openKeyboard(page, width);
      await composer(page).pressSequentially('kept');
      await sendButton(page).tap();

      await expect(composer(page)).toBeFocused();
      await expect(linesWith(page, 'kept')).toHaveCount(1);

      await emoteButton(page).tap();
      await expect(page.locator('[data-picker]')).toBeVisible();

      await expect(composer(page)).toBeFocused();
    });

    // Android sends Enter while the word is still being composed: key code 229 and an insertParagraph.
    test('Enter during a composed word sends the whole word once', async ({ page }) => {
      await openChat(page, width);
      await openKeyboard(page, width);
      await composer(page).pressSequentially('hello ');

      const session = await page.context().newCDPSession(page);

      await session.send('Input.imeSetComposition', {
        text: 'wonderful',
        selectionStart: 9,
        selectionEnd: 9,
      });

      await session.send('Input.dispatchKeyEvent', {
        type: 'keyDown',
        windowsVirtualKeyCode: 229,
        key: 'Enter',
        text: '\r',
      });

      await session.send('Input.dispatchKeyEvent', {
        type: 'keyUp',
        windowsVirtualKeyCode: 13,
        key: 'Enter',
      });

      await expect(linesWith(page, 'hello wonderful')).toHaveCount(1);
      await expect(composer(page)).toHaveText('');
      await expect(composer(page).locator('p')).toHaveCount(1);
    });

    // The hardest Android case: the word is committed and the line broken in one go, before the editor has read
    // either.
    test('a word committed together with the new line is not lost', async ({ page }) => {
      await openChat(page, width);
      await openKeyboard(page, width);
      await composer(page).pressSequentially('hello ');

      await composer(page).evaluate((box) => {
        box.dispatchEvent(new KeyboardEvent('keydown', { keyCode: 229, bubbles: true }));
        document.execCommand('insertText', false, 'wonderful');

        // execCommand fires no beforeinput, so it is sent here; a refused one breaks no line.
        const breaking = new InputEvent('beforeinput', {
          inputType: 'insertParagraph',
          bubbles: true,
          cancelable: true,
        });

        if (box.dispatchEvent(breaking)) {
          document.execCommand('insertParagraph');
        }
      });

      await expect(linesWith(page, 'hello wonderful')).toHaveCount(1);
      await expect(composer(page)).toHaveText('');
      await expect(composer(page).locator('p')).toHaveCount(1);
    });

    test('a reply from the menu keeps the cursor in the box after the menu is gone', async ({ page }) => {
      await openChat(page, width);
      await page.locator('[data-line-id]').last().tap();
      await page.locator('[role="menu"] [data-line-action="reply"]').tap();
      await expect(page.locator('[role="menu"]')).toHaveCount(0);
      await expect(composer(page)).toBeFocused();

      // The closed menu hands the focus back on its own timer, so the typing starts after that moment.
      await page.evaluate(() =>
        new Promise<void>((done) => {
          requestAnimationFrame(() => {
            setTimeout(done, 50);
          });
        }));

      await page.keyboard.type('hello');

      await expect(composer(page)).toHaveText('hello');
    });

    test('the reply and the count leave the field its full width', async ({ page }) => {
      await openChat(page, width);
      await page.locator('[data-line-id]').last().tap();
      await page.locator('[role="menu"] [data-line-action="reply"]').tap();
      await composer(page).fill('a long chat message '.repeat(23));

      await expect(page.locator('[data-reply-banner]')).toBeVisible();
      await expect(page.locator('[data-composer-count]')).toBeVisible();

      const field = await boxOf(page.locator('[data-composer-box]'));
      const form = await boxOf(page.locator('form:has([data-composer])'));

      expect(field.width).toBeGreaterThanOrEqual(form.width - 1);
      expect(await page.evaluate(sideways)).toBe(0);
    });
  });
}

test.describe('with a mouse at 1280', () => {
  test.use({
    hasTouch: false,
    isMobile: false,
    userAgent: devices['Desktop Chrome'].userAgent,
  });

  test('a growing box keeps the newest message in view', async ({ page }) => {
    await openChat(page, 1280);

    await expect(page.locator('[data-line-id]').last()).toBeInViewport({ ratio: 1 });

    await typeFiveLines(page);

    await expect(page.locator('[data-line-id]').last()).toBeInViewport({ ratio: 1 });
  });

  test('a tall box keeps the row on one bottom line, 36px each', async ({ page }) => {
    await openChat(page, 1280);
    await typeFiveLines(page);
    await typeFiveLines(page);
    await page.keyboard.insertText('a long chat message '.repeat(20));

    await expect(page.locator('[data-line-id]').last()).toBeInViewport({ ratio: 1 });

    const box = await boxOf(composer(page));
    const controls = [
      page.locator('[data-composer-count]'),
      emoteButton(page),
      sendButton(page),
    ];

    for (const control of controls) {
      const drawn = await boxOf(control);

      expect(drawn.height).toBe(36);
      expect(Math.abs(drawn.y + drawn.height - (box.y + box.height))).toBeLessThanOrEqual(1);
    }
  });

  // Even for a broadcaster with their own bot account nothing stands before the box.
  test('the list starts at the box and the hint at the typed text', async ({ page }) => {
    await openChat(page, 1280, '?bot');
    await composer(page).pressSequentially('!hu');

    const box = await boxOf(composer(page));
    const form = await boxOf(page.locator('form:has([data-composer])'));
    const rows = await boxOf(page.getByRole('listbox'));

    expect(box.x).toBe(form.x);
    expect(Math.abs(rows.x - box.x)).toBeLessThanOrEqual(1);

    await composer(page).fill('!sr ');

    const hint = page.locator('[data-argument-hint]');

    await expect(hint).toBeVisible();

    const textStart = await composer(page).locator('p').evaluate(textLeft);

    expect(Math.abs(await hint.evaluate(textLeft) - textStart)).toBeLessThanOrEqual(1);
  });
});

test('the count turns red once the message is too long', async ({ page }) => {
  await openChat(page, 390);

  const count = page.locator('[data-composer-count]');

  await composer(page).fill('x'.repeat(500));
  await expect(count).toHaveText('500/500');
  expect(await count.evaluate(drawnInRed)).toBe(false);

  await composer(page).fill('x'.repeat(501));
  await expect(count).toHaveText('501/500');
  expect(await count.evaluate(drawnInRed)).toBe(true);
});

test('the popout window has the same field', async ({ page }) => {
  await openChat(page, 390, '?path=/popout/chat');
  await composer(page).fill('hello');

  await expect(page.locator('[data-composer-box] button[type="submit"]')).toHaveCount(1);
});

const VIEWER_CHATS = [
  {
    frame: 'dashboard',
    path: '/app/viewer-chat',
    bar: 'bottom-bar',
  },
  {
    frame: 'viewer',
    path: '/me/crumb_tv/chat',
    bar: 'viewer-nav',
  },
] as const;

for (const { frame, path, bar } of VIEWER_CHATS) {
  test(`the viewer chat in the ${frame} frame puts the field on the keyboard`, async ({ page }) => {
    await openChat(page, 390, `?chat=viewer&path=${path}`);
    await expect(page.locator(`[data-slot="${bar}"]`)).toBeVisible();

    await openKeyboard(page, 390);
    await composer(page).fill('hello');

    await expect(page.locator('[data-composer-box] button[type="submit"]')).toHaveCount(1);
    await expect(page.locator(`[data-slot="${bar}"]`)).toBeHidden();

    const field = await boxOf(page.locator('[data-composer-box]'));

    expect(HEIGHT_WITH_KEYBOARD - (field.y + field.height)).toBeLessThanOrEqual(16);
    expect(HEIGHT_WITH_KEYBOARD - (field.y + field.height)).toBeGreaterThanOrEqual(0);
  });
}
