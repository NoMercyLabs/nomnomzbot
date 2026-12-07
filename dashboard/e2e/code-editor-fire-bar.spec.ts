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

// The fire bar of the widget preview and the event data tabs. Ported from the server editor's E2E tests
// (EditorFireBarTests, and EditorPreviewErrorTests' optional-chained subscription). Each case reads what the
// widget received inside the frame, the tab text, the markers or the files the save callback got. The samples
// and widgets are made up; every request to another host is refused.
import { readFileSync } from 'node:fs';
import { expect, test, type Page } from '@playwright/test';
import type { EditorFiles } from '@/composables/useEditorBridge';
import type { JsonObject } from '@/lib/json';
import { serveLikeTheBot, widgetFrame } from './preview-frame';

const PAGE_URL = '/e2e/fixtures/code-editor-window.html';
const BUILD_TIMEOUT = { timeout: 60_000 } as const;
// The server's widget event table: every event the overlay can deliver, read from the source.
const REGISTRY_URL = new URL('../../server/src/NomNomzBot.Api/Hubs/Broadcasters/WidgetEventPayloadRegistry.cs', import.meta.url);
const REGISTRY_EVENT = /new\("([^"]+)"/g;

type FireBarPayload = {
  samples: JsonObject;
  declared: string[];
  samplesError?: string;
  source?: string;
  settings?: JsonObject;
};

// Records every event it receives, by type, with the data as JSON.
const RECORDING_WIDGET = [
  '<!doctype html>',
  '<html><head></head><body><p id="ready">ready</p><ol id="got"></ol>',
  '<script>',
  'NomNomz.onAny(function (type, data) {',
  '    var li = document.createElement(\'li\');',
  '    li.dataset.type = type;',
  '    li.textContent = JSON.stringify(data);',
  '    document.getElementById(\'got\').appendChild(li);',
  '});',
  '</script></body></html>',
].join('\n');

// Listens to cheer and raid from a list, so no text search can read the names. The call in the comment, the other
// object's `on` and the handler taken off again subscribe to nothing.
const LIST_WIDGET = [
  '<!doctype html>',
  '<html><head></head><body><p id="ready">ready</p>',
  '<script>',
  '// NomNomz.on(\'follow\', function () {});',
  'var socket = { on: function () {} };',
  'socket.on(\'connect\', function () {});',
  '[\'raid\', \'cheer\'].forEach(function (type) { NomNomz.on(type, function () {}); });',
  'function gone() {}',
  'NomNomz.on(\'subscription\', gone);',
  'NomNomz.off(\'subscription\', gone);',
  '</script></body></html>',
].join('\n');

const LATE_WIDGET = '<!doctype html><html><head></head><body><p id="ready">ready</p><script>setTimeout(function () { NomNomz.on(\'raid\', function () {}); }, 300);</script></body></html>';

const SILENT_WIDGET = '<!doctype html><html><head></head><body><p id="ready">ready</p></body></html>';

// Acts only on its own reward; #last shows the id each event carried, so a fire that was filtered out still shows.
const FILTERING_WIDGET = [
  '<!doctype html>',
  '<html><head></head><body><p id="ready">ready</p><p id="hit"></p><p id="last"></p>',
  '<script>',
  'NomNomz.on(\'reward_redeemed\', function (event) {',
  '    document.getElementById(\'last\').textContent = event.rewardId;',
  '    if (event.rewardId !== window.WIDGET_SETTINGS.rewardId) return;',
  '    document.getElementById(\'hit\').textContent = \'matched \' + event.rewardId;',
  '});',
  '</script></body></html>',
].join('\n');

const OPTIONAL_CHAINED_WIDGET = '<!doctype html><html><head></head><body><p id="ready">ready</p><script>const nnz = window.NomNomz; nnz?.on?.(\'reward_redeemed\', () => {});</script></body></html>';

test.use({ headless: true });
test.describe.configure({ timeout: 90_000 });

test.beforeEach(async ({ page }) => {
  await page.route((url) => url.hostname !== 'localhost', (route) =>
    route.abort());

  await serveLikeTheBot(page, PAGE_URL);
});

function catalogEventNames(): string[] {
  const registry = readFileSync(REGISTRY_URL, 'utf8');

  return [...new Set([...registry.matchAll(REGISTRY_EVENT)].map((match) => match[1] ?? ''))];
}

async function openWidget(page: Page, payload: FireBarPayload): Promise<void> {
  await page.goto(PAGE_URL);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  const files: EditorFiles = { 'index.html': payload.source ?? RECORDING_WIDGET };

  await page.evaluate((next) => window.prepareWindow(next), {
    title: 'Fire bar',
    files,
    entry: 'index.html',
    language: 'vanilla-js',
    fireSamples: payload.samples,
    fireSamplesError: payload.samplesError,
    eventSubscriptions: payload.declared,
    widget: {
      id: 'w-1',
      name: 'Alerts',
      settings: payload.settings ?? {},
    },
  });

  await page.locator('#opener').click();
  // The frame must be rendered with the SDK before a fired event has a handler to reach.
  await expect(frame(page).locator('#ready')).toHaveText('ready', BUILD_TIMEOUT);
}

const frame = widgetFrame;
const received = (page: Page, type: string) => frame(page).locator(`#got li[data-type="${type}"]`);
const fireRow = (page: Page, type: string) => page.locator(`[data-fire-row][data-type="${type}"]`);
const fireButton = (page: Page, type: string) => fireRow(page, type).locator('[data-fire-button]');
const editButton = (page: Page, type: string) => fireRow(page, type).locator('[data-fire-edit]');
const eventFire = (page: Page) => page.locator('[data-event-fire]');
const problems = (page: Page) => page.locator('[data-editor-problem]');
const logRows = (page: Page) => page.locator('[data-preview-log-row]');

function activeModel(page: Page) {
  return page.evaluate(() => {
    const model = window.monaco.editor.getEditors()[0]?.getModel();

    return {
      language: model?.getLanguageId(),
      uri: model?.uri.toString(),
      text: model?.getValue(),
    };
  });
}

async function setActiveText(page: Page, text: string): Promise<void> {
  await page.evaluate((next) => {
    const model = window.monaco.editor.getEditors()[0]?.getModel();

    model?.setValue(next);
  }, text);
}

async function pressInEditor(page: Page, keys: string): Promise<void> {
  await page.locator('[data-editor-host] textarea').first().focus();
  await page.keyboard.press(keys);
}

function markerMessagesOf(page: Page, uri: string) {
  return page.evaluate((resource) => {
    const target = window.monaco.Uri.parse(resource);
    const markers = window.monaco.editor.getModelMarkers({ resource: target });

    return markers.map((marker) => marker.message);
  }, uri);
}

test.describe('Code editor fire bar', () => {
  test('every catalog event can be fired and the widget receives its sample', async ({ page }) => {
    test.setTimeout(180_000);
    const types = catalogEventNames();

    expect(types.length, `the catalog parse found only ${types.length} events`).toBeGreaterThanOrEqual(40);

    const samples: JsonObject = Object.fromEntries(types.map((type) => [type, { marker: `sample-of-${type}` }]));

    await openWidget(page, { samples, declared: types });

    for (const type of types) {
      await fireButton(page, type).click();

      await expect(received(page, type)).toHaveCount(1);
      await expect(received(page, type)).toHaveText(`{"marker":"sample-of-${type}"}`);
    }
  });

  test('edit opens the sample as a formatted json tab in the main editor', async ({ page }) => {
    await openWidget(page, { samples: { follow: { user_name: 'kitte', total: 3 } }, declared: ['follow'] });

    await editButton(page, 'follow').click();

    await expect(page.locator('[role="tab"][title="events/follow.json"]')).toHaveAttribute('aria-selected', 'true');

    expect(await activeModel(page)).toEqual({
      language: 'json',
      uri: 'file:///events/follow.json',
      text: '{\n  "user_name": "kitte",\n  "total": 3\n}',
    });

    await expect(page.locator('[data-event-title]')).toHaveText('Data for follow');
    await expect(fireRow(page, 'follow')).toHaveAttribute('data-editing', 'true');
  });

  test('fire sends the edited data from the button and from ctrl enter', async ({ page }) => {
    await openWidget(page, { samples: { follow: { user_name: 'kitte' } }, declared: ['follow'] });
    await editButton(page, 'follow').click();

    await setActiveText(page, '{"user_name":"edited","extra":7}');
    await eventFire(page).click();

    await expect(received(page, 'follow')).toHaveText('{"user_name":"edited","extra":7}');
    await expect(logRows(page)).toHaveText(['Fired follow']);

    await setActiveText(page, '{"user_name":"second"}');
    await pressInEditor(page, 'Control+Enter');

    await expect(received(page, 'follow')).toHaveCount(2);
    await expect(received(page, 'follow').last()).toHaveText('{"user_name":"second"}');

    // The fire bar sends the tab's text as it is now, not the sample the widget opened with.
    await fireButton(page, 'follow').click();
    await expect(received(page, 'follow').last()).toHaveText('{"user_name":"second"}');
  });

  test('invalid json disables fire and lands in the problems list until it is fixed', async ({ page }) => {
    await openWidget(page, { samples: { follow: { user_name: 'kitte' } }, declared: ['follow'] });
    await editButton(page, 'follow').click();

    await setActiveText(page, '{"user_name": ');

    await expect(eventFire(page)).toBeDisabled();
    await expect(problems(page).first()).toContainText('events/follow.json');
    await pressInEditor(page, 'Control+Enter');
    await expect(logRows(page)).toHaveCount(0);
    await expect(received(page, 'follow')).toHaveCount(0);

    await setActiveText(page, '{"user_name":"fixed"}');

    await expect(eventFire(page)).toBeEnabled();
    await expect(problems(page)).toHaveCount(0);
    await pressInEditor(page, 'Control+Enter');
    await expect(received(page, 'follow')).toHaveText('{"user_name":"fixed"}');
  });

  test('a wrong type or an unknown key is underlined from the samples own shape', async ({ page }) => {
    await openWidget(page, { samples: { follow: { user_name: 'kitte', total: 3 } }, declared: ['follow'] });
    await editButton(page, 'follow').click();

    await setActiveText(page, '{"user_name":5,"total":3,"bogus":1}');

    await expect(problems(page)).toHaveCount(2);
    await expect(page.locator('[data-code-editor-workspace] section').filter({ has: problems(page) })).toContainText('bogus');
    await expect(problems(page).filter({ hasText: 'string' })).toHaveCount(1);
    expect((await markerMessagesOf(page, 'file:///events/follow.json'))).toHaveLength(2);
    // The underline itself is drawn in the code.
    await expect(page.locator('[data-editor-host] .squiggly-warning')).toHaveCount(2);
    await expect(page.locator('[data-editor-host] .squiggly-warning').first()).toBeVisible();
    // Schema problems are advice: the author may still fire data of another shape.
    await expect(eventFire(page)).toBeEnabled();
  });

  test('an edited event sample is saved with the widget and counts as an unsaved edit', async ({ page }) => {
    await openWidget(page, { samples: { follow: { user_name: 'kitte' } }, declared: ['follow'] });

    // The host does not accept this compile, so the edit stays unsaved.
    await page.evaluate(() => {
      window.nextFeedback = { ok: false, message: 'Not compiled' };
    });

    await editButton(page, 'follow').click();
    await setActiveText(page, '{"user_name":"edited"}');

    await pressInEditor(page, 'Control+s');

    await expect.poll(() => page.evaluate(() => window.savedFiles.length)).toBe(1);
    const saved = await page.evaluate(() => window.savedFiles[0]);

    expect(Object.keys(saved ?? {})).toEqual(['index.html', 'events/follow.json']);
    expect(saved?.['events/follow.json']).toBe('{\n  "user_name": "edited"\n}');

    await page.locator('[data-event-close]').click();
    await expect(page.locator('[role="tab"][title="events/follow.json"]')).toHaveCount(0);
    await page.locator('[data-editor-close]').click();
    await expect(page.getByRole('alertdialog')).toBeVisible();
    expect(await page.evaluate(() => window.closes)).toBe(0);
  });

  test('a failed sample fetch is shown and no event can be fired', async ({ page }) => {
    await openWidget(page, {
      samples: {},
      declared: ['follow'],
      samplesError: 'The test events could not be loaded.',
    });

    await expect(page.locator('[data-fire-samples-error]')).toHaveText(/^The test events could not be loaded/);
    await expect(fireButton(page, 'follow')).toBeDisabled();
    await expect(editButton(page, 'follow')).toBeDisabled();
    await fireButton(page, 'follow').click({ force: true });
    await expect(received(page, 'follow')).toHaveCount(0);
    await expect(logRows(page)).toHaveCount(0);
  });

  test('the list holds only the events the widget listens to and search narrows it', async ({ page }) => {
    await openWidget(page, {
      samples: {
        cheer: { bits: 1 },
        follow: { user_name: 'a' },
        raid: { viewers: 3 },
        reward_redeemed: { rewardId: 'r' },
        _default: {},
      },
      // Saved by an older version of the code, which no longer listens to it.
      declared: ['reward_redeemed'],
      source: LIST_WIDGET,
    });

    // What the running widget registered, as the live overlay reports it to the bot.
    await expect(page.locator('[data-fire-button]')).toHaveText(['cheer', 'raid']);
    await expect(page.locator('[data-fire-none]')).toBeHidden();

    await page.locator('[data-fire-search] input').fill('rai');

    await expect(page.locator('[data-fire-button]:visible')).toHaveText(['raid']);

    await page.locator('[data-fire-search] input').fill('nothing-like-this');

    await expect(page.locator('[data-fire-button]')).toHaveCount(0);
    await expect(page.locator('[data-fire-empty]')).toBeVisible();
  });

  test('Esc in the event search leaves the search and keeps the editor open', async ({ page }) => {
    await openWidget(page, { samples: { raid: { viewers: 3 }, _default: {} }, declared: ['raid'] });

    await page.locator('[data-fire-search] input').fill('rai');
    await page.locator('[data-fire-search] input').press('Escape');

    await expect(page.locator('[data-code-editor-window]')).toHaveCount(1);
    expect(await page.evaluate(() => window.closes)).toBe(0);

    // The same Esc in the code still closes the editor.
    await page.locator('[data-editor-host] .view-line').first().click();
    await page.keyboard.press('Escape');

    await expect(page.locator('[data-code-editor-window]')).toHaveCount(0);
  });

  test('an event the widget starts listening to later joins the list', async ({ page }) => {
    await openWidget(page, {
      samples: { raid: { viewers: 3 } },
      declared: [],
      source: LATE_WIDGET,
    });

    await expect(page.locator('[data-fire-button]')).toHaveText(['raid']);
  });

  test('a widget that listens to every event can be sent every event', async ({ page }) => {
    await openWidget(page, { samples: {
      follow: {},
      raid: {},
      _default: {},
    }, declared: [] });

    await expect(page.locator('[data-fire-button]')).toHaveText(['follow', 'raid']);
  });

  test('a widget that listens to nothing says how to listen instead of listing events', async ({ page }) => {
    await openWidget(page, {
      samples: { follow: { user_name: 'a' }, raid: { viewers: 3 } },
      declared: ['follow'],
      source: SILENT_WIDGET,
    });

    await expect(page.locator('[data-fire-button]')).toHaveCount(0);
    await expect(page.locator('[data-fire-none]')).toBeVisible();
    await expect(page.locator('[data-fire-empty]')).toBeHidden();
  });

  test('a fired sample carries the reward id of the widgets own setting', async ({ page }) => {
    await openWidget(page, {
      samples: { reward_redeemed: { rewardId: 'test-reward', user_name: 'kitte' } },
      declared: ['reward_redeemed'],
      source: FILTERING_WIDGET,
      settings: { rewardId: 'abc' },
    });

    await fireButton(page, 'reward_redeemed').click();

    await expect(frame(page).locator('#hit')).toHaveText('matched abc');
    await editButton(page, 'reward_redeemed').click();
    expect((await activeModel(page)).text).toBe('{\n  "rewardId": "abc",\n  "user_name": "kitte"\n}');
  });

  test('a reward id edited in the event tab wins over the setting', async ({ page }) => {
    await openWidget(page, {
      samples: { reward_redeemed: { rewardId: 'test-reward' } },
      declared: ['reward_redeemed'],
      source: FILTERING_WIDGET,
      settings: { rewardId: 'abc' },
    });

    await editButton(page, 'reward_redeemed').click();

    await setActiveText(page, '{"rewardId":"typed"}');
    await eventFire(page).click();

    await expect(frame(page).locator('#last')).toHaveText('typed');
    await expect(frame(page).locator('#hit')).toHaveText('');

    // The fire bar sends the edited id too.
    await setActiveText(page, '{"rewardId":"typed-again"}');
    await fireButton(page, 'reward_redeemed').click();
    await expect(frame(page).locator('#last')).toHaveText('typed-again');
    await expect(frame(page).locator('#hit')).toHaveText('');
  });

  test('an optional chained subscription still shows its event in the fire bar', async ({ page }) => {
    await openWidget(page, {
      samples: { reward_redeemed: { rewardId: 'r' } },
      declared: [],
      source: OPTIONAL_CHAINED_WIDGET,
    });

    await expect(page.locator('[data-fire-button]')).toHaveText(['reward_redeemed']);
    await fireButton(page, 'reward_redeemed').click();
    await expect(logRows(page)).toHaveText(['Fired reward_redeemed']);
  });
});
