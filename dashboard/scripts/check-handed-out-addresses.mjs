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

// Opens every address with a key that the bot hands out (overlay, OBS bridge, voice listener) in a real browser and
// proves that the page finds the key and sends it. On 2026-12-27 the OBS bridge shipped with a page that never found
// the key in its own address: the unit test used a stand-in for URLSearchParams that was kinder than a browser.
//
//   node scripts/check-handed-out-addresses.mjs http://localhost:5080
//
// The addresses are read from the server source, so a new one is checked without a change here. Everything a page
// sends is caught in the browser: the check changes nothing on the bot it runs against.
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import process from 'node:process';
import { fileURLToPath } from 'node:url';

import { chromium } from 'playwright';

const base = (process.argv[2] ?? 'http://localhost:5080').replace(/\/$/, '');
const source = fileURLToPath(new URL('../../server/src', import.meta.url));
const KEY = 'c0ffee00-1111-4222-8333-444455556666';
const SOME_ID = '01a00000-0000-7000-8000-000000000001';
// SignalR ends every message with this character, and a page speaks only after the bot answered its greeting.
const END = String.fromCharCode(30);
// An address that OBS opens must stay small: a stream PC loads every browser source at once.
const MOST_REQUESTS = 40;
const FEWEST_ADDRESSES = 3;
// The files a browser fetches in the background after each release, on every address of the bot.
const MOST_AHEAD = 20;

function sourceFiles(folder) {
  return readdirSync(folder, { withFileTypes: true }).flatMap((entry) => {
    if (entry.isDirectory())
      return ['bin', 'obj', 'Migrations'].includes(entry.name) ? [] : sourceFiles(join(folder, entry.name));

    return entry.name.endsWith('.cs') ? [join(folder, entry.name)] : [];
  });
}

// $"{origin}/overlay?widgetId={widgetId}&token={...}" becomes <base>/overlay?widgetId=<an id>&token=<the key>.
function handedOutAddresses() {
  const template = /\$"\{[^}"]*\}(\/[a-z][^"]*[?&#]token=\{[^"]*\})"/g;

  return sourceFiles(source).flatMap((file) =>
    [...readFileSync(file, 'utf8').matchAll(template)].map((match) =>
      base + match[1].replace(/token=\{.*\}$/, `token=${KEY}`).replace(/\{[^}]*\}/g, SOME_ID)));
}

// A key in the query (?token=) is read by the bot, so its answer must differ from the answer without the key. A key
// in the fragment (#token=) never reaches the bot: only the page can prove that it found it.
async function botReadsKey(address) {
  if (address.includes('#'))
    return false;

  const bodies = [address, address.replace(KEY, '')].map(async (one) => {
    const answer = await fetch(one);
    const body = await answer.text();

    return body.replace(/nonce[-=]"?[\w+/=]+"?/g, '');
  });
  const [withKey, without] = await Promise.all(bodies);

  return withKey !== without;
}

async function faultsOf(browser, address) {
  const page = await browser.newPage({ serviceWorkers: 'block' });
  const said = [];
  let requests = 0;
  let foundKey = () => {};
  const sentKey = new Promise((resolve) => {
    foundKey = () => resolve(true);
  });

  page.on('console', (line) => {
    if (line.type() === 'error') {
      said.push(line.text());
    }
  });
  page.on('pageerror', (error) => said.push(error.message));

  await page.routeWebSocket(/.*/, (socket) => {
    if (socket.url().includes(KEY)) foundKey();

    socket.onMessage((message) => {
      if (String(message).includes(KEY)) foundKey();
      if (String(message).includes('"protocol"')) socket.send(`{}${END}`);
    });
  });
  await page.route('**/*', async (route) => {
    const request = route.request();
    // The browser names the address itself as the referer, so that is no proof that the page read the key.
    const headers = { ...request.headers(), referer: '' };
    const sent = [request.url(), JSON.stringify(headers), request.postData() ?? ''].join(' ');

    requests += 1;
    if (!request.isNavigationRequest() && sent.includes(KEY)) foundKey();

    await (request.method() === 'GET' ? route.continue() : route.abort());
  });

  const answer = await page.goto(address, { waitUntil: 'load', timeout: 30_000 });
  const found = await botReadsKey(address) ||
    await Promise.race([sentKey, page.waitForTimeout(8_000).then(() => false)]);

  await page.close();

  const faults = [];

  if (!answer?.ok()) faults.push(`answered ${answer?.status()}`);
  if (!found) faults.push(`never used its key. The page said: ${said.join(' | ') || 'nothing'}`);
  if (requests > MOST_REQUESTS) faults.push(`made ${requests} requests, ${MOST_REQUESTS} at most`);

  return { requests, faults };
}

// The service worker of the dashboard names those files in a list; on 2026-12-27 it held every page file (586).
async function filesFetchedAhead() {
  const answer = await fetch(`${base}/sw.js`);
  const worker = await answer.text();

  return [...worker.matchAll(/\{url:"[^"]+",revision:/g)].length;
}

const addresses = handedOutAddresses();
const browser = await chromium.launch();
let bad = 0;

for (const address of addresses) {
  const { requests, faults } = await faultsOf(browser, address);
  const shown = address.replace(KEY, '<key>');

  bad += faults.length;
  console.log(faults.length === 0
    ? `ok    ${shown} (${requests} requests)`
    : `FAIL  ${shown}: ${faults.join('; ')}`);
}

await browser.close();

const ahead = await filesFetchedAhead();

// None at all means that the list was not found, so the count proves nothing.
if (ahead === 0 || ahead > MOST_AHEAD) {
  console.log(`FAIL  a release makes a browser fetch ${ahead} files ahead, 1 to ${MOST_AHEAD} expected`);
  bad += 1;
} else {
  console.log(`ok    a release makes a browser fetch ${ahead} files ahead`);
}

if (addresses.length < FEWEST_ADDRESSES) {
  console.log(`FAIL  found ${addresses.length} addresses in the source, ${FEWEST_ADDRESSES} at least`);
  bad += 1;
}

process.exitCode = bad === 0 ? 0 : 1;
