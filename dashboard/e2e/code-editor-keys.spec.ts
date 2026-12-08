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

// The keys a VS Code user presses without thinking work in the code editor too.
import { expect, test, type Page } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/code-editor-window.html';

test.use({ headless: true });
test.describe.configure({ timeout: 60_000 });

async function openCode(page: Page, code: string, entry = 'index.js'): Promise<void> {
  await page.goto(PAGE_URL);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((payload) => window.prepareWindow(payload), {
    title: 'Chat greeter',
    files: { [entry]: code },
    entry,
  });

  await page.locator('#opener').click();
  await page.locator('[data-editor-host] .view-line').first().click();
  await page.keyboard.press('Control+Home');
}

function lines(page: Page) {
  return page.locator('[data-editor-host] .view-lines .view-line');
}

const EDITS = [
  ['Control+Backspace deletes the word before the cursor', ['End', 'Control+Backspace'], ['one two ', 'four']],
  ['Control+Delete deletes the word after the cursor', ['Control+Delete'], [' two three', 'four']],
  ['Control+ArrowRight jumps over a word', ['Control+ArrowRight', 'x'], ['onex two three', 'four']],
  ['Control+L selects the line', ['Control+l', 'Delete'], ['four']],
  ['Control+U takes the last cursor move back', ['End', 'Control+u', 'x'], ['xone two three', 'four']],
  ['Alt+ArrowDown moves the line', ['Alt+ArrowDown'], ['four', 'one two three']],
  ['Control+Shift+K deletes the line', ['Control+Shift+K'], ['four']],
  ['Control+/ comments the line', ['Control+/'], ['// one two three', 'four']],
] as const;

for (const [name, keys, expected] of EDITS) {
  test(name, async ({ page }) => {
    await openCode(page, 'one two three\nfour');

    for (const key of keys) {
      await page.keyboard.press(key);
    }

    await expect(lines(page)).toHaveText([...expected]);
  });
}

test('Control+ArrowRight moves every cursor over a word', async ({ page }) => {
  await openCode(page, 'one two\nfour five');
  await page.keyboard.press('Control+Alt+ArrowDown');
  await page.keyboard.press('Control+ArrowRight');
  await page.keyboard.type('x');

  await expect(lines(page)).toHaveText(['onex two', 'fourx five']);
});

// Stoney 2026-12-08: "control+d is not supposed to target functions when doing it on a variable"
for (const [name, keys] of [
  ['Control+D', ['Control+d', 'Control+d']],
  ['Control+Shift+L', ['Control+Shift+L']],
] as const) {
  test(`${name} on a selected word takes that exact word only`, async ({ page }) => {
    await openCode(page, 'time;\nTime();\nstarttime();\ntimeout;\ntime;\ntime;');
    await lines(page).first().dblclick({ position: { x: 12, y: 8 } });

    for (const key of keys) {
      await page.keyboard.press(key);
    }

    await page.keyboard.type('x');
    await expect(lines(page)).toHaveText(['x;', 'Time();', 'starttime();', 'timeout;', 'x;', 'x;']);
  });
}

test('a double click and Control+F finds that word', async ({ page }) => {
  await openCode(page, `speed\ncolor\n${'color\n'.repeat(80)}`);
  await lines(page).nth(1).dblclick({ position: { x: 12, y: 8 } });
  await page.keyboard.press('Control+f');

  const find = page.locator('[data-editor-host] .find-widget');

  await expect(find.locator('textarea').first()).toHaveValue('color');
  await expect(find.locator('.matchesCount')).toHaveText(/of 81/);
  await expect(lines(page).first()).toHaveText('speed');
});

test('the buttons of the find bar sit on one line, in the middle of the bar', async ({ page }) => {
  await openCode(page, 'one two');
  await page.keyboard.press('Control+f');

  const find = page.locator('[data-editor-host] .find-widget.visible');

  await expect(find).toBeVisible();
  await page.waitForTimeout(400);

  const middles = await find.evaluate((bar) => {
    const parts = [...bar.querySelectorAll('.monaco-inputbox, .button:not(.toggle)')];

    return parts
      .map((part) => part.getBoundingClientRect())
      .filter((box) => box.height > 0)
      .map((box) => box.top + (box.height / 2) - bar.getBoundingClientRect().top);
  });

  await page.screenshot({ path: 'test-results/find-bar.png' });
  expect(middles.length).toBeGreaterThanOrEqual(4);
  expect(Math.max(...middles) - Math.min(...middles)).toBeLessThanOrEqual(1.5);

  // Monaco draws the icon in ::before. The dashboard's wider click area used the same ::before and stretched it,
  // so the icon sat too high in a button that was in the right place.
  const iconHeights = await find.locator('.button:not(.toggle):visible').evaluateAll((buttons) =>
    buttons.map((button) => getComputedStyle(button, '::before').height),
  );

  expect(new Set(iconHeights)).toEqual(new Set(['16px']));
});

for (const key of ['F1', 'Control+g']) {
  test(`${key} opens its list, and Escape closes only that list`, async ({ page }) => {
    await openCode(page, 'function hello() {\n  return 1;\n}\n');

    const list = page.locator('.quick-input-widget');

    await page.keyboard.press(key);
    await expect(list).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(list).toBeHidden();
    await expect(lines(page).first()).toBeVisible();
  });
}

for (const [entry, down, code, wrapped] of [
  ['App.vue', 1, '<template>\n<b v-for="a in one" />\n</template>', '<b v-for="a in (one)" />'],
  ['App.vue', 1, '<script setup lang="ts">\nlet a = one;\n</script>', 'let a = (one);'],
  ['App.vue', 1, '<style>\nb { top: one; }\n</style>', 'b { top: (one); }'],
  ['index.ts', 0, 'let a = one;', 'let a = (one);'],
  ['index.js', 0, 'let a = one;', 'let a = (one);'],
  ['index.html', 0, '<b title="one"></b>', '<b title="(one)"></b>'],
  ['index.css', 0, 'b { top: one; }', 'b { top: (one); }'],
] as const) {
  test(`a typed ( goes around the selection in ${entry}: ${wrapped}`, async ({ page }) => {
    await openCode(page, code, entry);

    const line = lines(page).nth(down);
    const start = code.split('\n')[down]!.indexOf('one');

    for (let i = 0; i < down; i += 1) {
      await page.keyboard.press('ArrowDown');
    }

    await page.keyboard.press('Home');

    for (let i = 0; i < start; i += 1) {
      await page.keyboard.press('ArrowRight');
    }

    for (let i = 0; i < 'one'.length; i += 1) {
      await page.keyboard.press('Shift+ArrowRight');
    }

    await page.keyboard.type('(');
    await expect(line).toHaveText(wrapped);
  });
}

test('Control+/ in a Vue file writes the comment of the part the cursor is in', async ({ page }) => {
  await openCode(page, [
    '<script setup lang="ts">',
    'let a = 1;',
    '</script>',
    '<template>',
    '<b />',
    '</template>',
    '<style>',
    'b {}',
    '</style>',
  ].join('\n'), 'App.vue');

  for (const down of [1, 3, 3]) {
    for (let i = 0; i < down; i += 1) {
      await page.keyboard.press('ArrowDown');
    }

    await page.keyboard.press('Control+/');
  }

  await expect(lines(page).nth(1)).toHaveText('// let a = 1;');
  await expect(lines(page).nth(4)).toHaveText('<!-- <b /> -->');
  await expect(lines(page).nth(7)).toHaveText('/* b {} */');
});

test('Alt+Z turns word wrap on and off, with the cursor in the code or outside it', async ({ page }) => {
  await openCode(page, `const text = '${'word '.repeat(120)}';`);
  await expect(lines(page)).toHaveCount(1);

  await page.keyboard.press('Alt+z');
  await expect.poll(() => lines(page).count()).toBeGreaterThan(1);

  await page.locator('[data-editor-settings-open]').focus();
  await page.keyboard.press('Alt+z');
  await expect(lines(page)).toHaveCount(1);
});

test('the head of a long function stays in view while its body scrolls', async ({ page }) => {
  await openCode(page, `function longOne() {\n${'  hello();\n'.repeat(200)}}\n`);
  await page.locator('[data-editor-host] .view-lines').hover();
  await page.mouse.wheel(0, 1500);

  await expect(page.locator('[data-editor-host] .sticky-widget')).toContainText('longOne');
});
