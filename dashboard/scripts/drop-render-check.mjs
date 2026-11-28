// Renders the REAL drop_game.vue (compiled with the dashboard's Vue + Vite) on the REAL overlay-theme.css and the REAL
// shipped theme packs in headless Chromium, and checks the Coding Garden (seedlingdrop) type and the PixelPlush
// (parachute) type against the server frames.
//
//   cd dashboard
//   node scripts/drop-render-check.mjs            # exit code 1 when a rule fails
//
// Chromium: set PWEXE to a chrome(-headless-shell) executable when the default lookup finds none, e.g. (PowerShell):
//   $env:PWEXE="$env:LOCALAPPDATA\ms-playwright\chromium_headless_shell-1255\chrome-headless-shell-win64\chrome-headless-shell.exe"
// Screenshots go to SHOTS (default %TEMP%/drop-shots), never into the repo.
import { mkdtempSync, mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

import vue from '@vitejs/plugin-vue';
import { chromium } from 'playwright-core';
import { build } from 'vite';

const here = dirname(fileURLToPath(import.meta.url));
const dashboard = resolve(here, '..');
const serverAssets = resolve(dashboard, '../server/src/NomNomzBot.Infrastructure/Content/Widgets');
const dropGame = join(serverAssets, 'Assets/drop_game.vue');
const themeCss = readFileSync(join(serverAssets, 'Theme/overlay-theme.css'), 'utf8');
const shots = process.env.SHOTS ?? join(tmpdir(), 'drop-shots');
mkdirSync(shots, { recursive: true });

// Every file of the shipped packs, by "<id>/<file>", so the stub SDK serves what the server would.
const packs = {};
for (const id of readdirSync(join(serverAssets, 'DropPacks'))) {
  for (const file of readdirSync(join(serverAssets, 'DropPacks', id))) {
    packs[`${id}/${file}`] = readFileSync(join(serverAssets, 'DropPacks', id, file), 'utf8');
  }
}

const work = mkdtempSync(join(tmpdir(), 'drop-build-'));
const entry = join(work, 'entry.ts');
writeFileSync(
  entry,
  `import { createApp } from 'vue'
import Drop from ${JSON.stringify(dropGame.replaceAll('\\', '/'))}
const PACKS: Record<string, string> = ${JSON.stringify(packs)}
const handlers: Record<string, (d: unknown) => void> = {}
let settings: ((s: unknown) => void) | undefined
;(globalThis as any).NomNomz = {
  onSettings(cb: (s: unknown) => void) { settings = cb },
  on(e: string, f: (d: unknown) => void) { handlers[e] = f },
  off() {},
  image: (u: string) => u,
  reportError(m: string) { (globalThis as any).__errors.push(m) },
  data: {
    async dropPack(id: string) {
      const key = PACKS[id + '/pack.json'] ? id : 'parachute'
      return { manifest: JSON.parse(PACKS[key + '/pack.json']), url: 'http://pack.test/' + key + '/pack.json' }
    },
    async dropArt(url: string) {
      const m = /pack\\.test\\/([^/]+)\\/(.+)$/.exec(url)
      return m ? PACKS[m[1] + '/' + m[2]] ?? '' : ''
    },
  },
}
;(globalThis as any).__errors = []
;(globalThis as any).__apply = (s: unknown) => settings && settings(s)
;(globalThis as any).__frame = (kind: string, d: unknown) => handlers[kind] && handlers[kind](d)
createApp(Drop).mount('#app')
`,
);

await build({
  root: dashboard,
  logLevel: 'warn',
  configFile: false,
  plugins: [vue()],
  resolve: { alias: { vue: join(dashboard, 'node_modules/vue/dist/vue.runtime.esm-bundler.js') } },
  define: { 'process.env.NODE_ENV': '"production"', __VUE_OPTIONS_API__: 'true', __VUE_PROD_DEVTOOLS__: 'false' },
  build: {
    outDir: join(work, 'out'),
    emptyOutDir: true,
    cssCodeSplit: false,
    minify: false,
    lib: { entry, formats: ['iife'], name: 'DropHarness', fileName: () => 'bundle.js' },
  },
});
const outFiles = readdirSync(join(work, 'out'));
const js = readFileSync(join(work, 'out/bundle.js'), 'utf8');
const css = outFiles.filter((f) => f.endsWith('.css')).map((f) => readFileSync(join(work, 'out', f), 'utf8')).join('\n');

const html = `<!doctype html><html><head><meta charset="utf-8"><style>${themeCss}</style><style>${css}</style>
<style>html,body{margin:0;background:#2b2f36;overflow:hidden}</style></head><body><div id="app"></div>
<script>${js.replaceAll('</script', '<\\/script')}</script></body></html>`;

const exe = process.env.PWEXE;
const browser = await chromium.launch(exe ? { executablePath: exe } : {});
const failures = [];
const fail = (msg) => failures.push(msg);

const THEMES = ['sticker', 'ink', 'print', 'classic'];
const FLIGHT = 3000;

function dropFrame(id, player, spawnX, raw, landing, score, extra = {}) {
  const bumped = raw !== landing;
  return {
    kind: 'drop',
    dropId: `d${id}`,
    player,
    landed: score > 0,
    landingX: landing,
    rawLandingX: raw,
    distance: Math.abs(landing - 50),
    hit: score >= 50,
    score,
    seed: String(1000 + id),
    spawnX,
    bumped,
    flightMs: FLIGHT,
    path: bumped
      ? [{ t: 0, x: spawnX }, { t: 2250, x: raw }, { t: FLIGHT, x: landing }]
      : [{ t: 0, x: spawnX }, { t: FLIGHT, x: landing }],
    ...extra,
  };
}

const DROPS = [
  dropFrame(1, 'Stoney', 20, 50, 50, 100),
  dropFrame(2, 'Kitte', 80, 50, 56, 60), // bumped off Stoney's spot
  dropFrame(3, 'Moehdev', 35, 44, 44, 76),
  dropFrame(4, 'CodingGarden', 90, 8, 8, 0), // a miss
];

// A colour as [r,g,b] 0..255 through a canvas, which normalises hex, rgb() and color-mix().
const toRgb = `(str) => {
  const c = document.createElement('canvas'); c.width = c.height = 1;
  const x = c.getContext('2d', { willReadFrequently: true });
  x.fillStyle = '#000'; x.fillStyle = str; x.fillRect(0, 0, 1, 1);
  const d = x.getImageData(0, 0, 1, 1).data; return [d[0], d[1], d[2]];
}`;

async function round(page, type, theme) {
  await page.evaluate(
    ({ type, theme }) => {
      document.documentElement.setAttribute('data-nnz-theme', theme);
      globalThis.__apply({ overlayTheme: theme, gameType: type, hideAfterMs: 60000, pack_id: 'parachute', seedlingdrop_pack_id: 'seedlingdrop' });
    },
    { type, theme },
  );
  await page.waitForTimeout(250);
  await page.evaluate((type) => globalThis.__frame('game.lobby', { kind: 'round_open', lobbySeconds: 10, target: 50, radius: 10, gameType: type }), type);
}

for (const type of ['seedlingdrop', 'parachute']) {
  for (const theme of type === 'seedlingdrop' ? THEMES : ['classic']) {
    const page = await browser.newPage({ viewport: { width: 1920, height: 1080 } });
    await page.setContent(html);
    await page.waitForFunction(() => typeof globalThis.__apply === 'function');
    const tag = `${type}/${theme}`;

    await round(page, type, theme);
    for (const d of DROPS) await page.evaluate((d) => globalThis.__frame('game.running', d), d);
    await page.waitForSelector('.drop');
    await page.waitForTimeout(150);

    // The carrier (parachute) exists only in the PixelPlush type.
    const carriers = await page.locator('.drop .carrier').count();
    if (type === 'seedlingdrop' && carriers !== 0) fail(`${tag}: a Coding Garden drop carries a parachute`);
    if (type === 'parachute' && carriers !== DROPS.length) fail(`${tag}: PixelPlush drops lost their parachute (${carriers})`);

    // The pinned frame type wins, and the type picks its own pack: no parachute art in Coding Garden.
    const gameType = await page.getAttribute('.nnz-drop', 'data-game-type');
    if (gameType !== type) fail(`${tag}: data-game-type ${gameType}`);

    // No leaderboard in any phase.
    const board = await page.evaluate(() => [...document.querySelectorAll('*')].some((e) => /board|leader/i.test(String(e.className))));
    if (board) fail(`${tag}: a leaderboard element is in the page`);

    if (type === 'seedlingdrop') {
      // Drops follow the server waypoints: pause on each waypoint and read where the drop is.
      for (let i = 0; i < DROPS.length; i++) {
        const d = DROPS[i];
        const measured = await page.evaluate(
          ({ i, path, flight }) => {
            const el = document.querySelectorAll('.nnz-drop .drop')[i];
            const anim = el.getAnimations()[0];
            anim.pause();
            const stage = document.querySelector('.stage').getBoundingClientRect();
            const out = [];
            for (const p of path) {
              anim.currentTime = p.t;
              const r = el.getBoundingClientRect();
              out.push({ t: p.t, x: p.x, got: ((r.left + r.width / 2 - stage.left) / stage.width) * 100, top: r.top });
            }
            const key = anim.effect.getKeyframes().map((k) => k.offset);
            anim.currentTime = 0;
            anim.play();
            return { out, key, duration: anim.effect.getTiming().duration, flight };
          },
          { i, path: d.path, flight: FLIGHT },
        );
        if (measured.duration !== FLIGHT) fail(`${tag}: drop ${i} lasts ${measured.duration} ms, not the server's ${FLIGHT}`);
        for (const w of measured.out) {
          if (Math.abs(w.got - w.x) > 0.3) fail(`${tag}: drop ${i} at ${w.t} ms is at ${w.got.toFixed(2)}%, server says ${w.x}%`);
        }
        const tops = measured.out.map((w) => w.top);
        if (tops.some((t, k) => k > 0 && t <= tops[k - 1])) fail(`${tag}: drop ${i} does not fall steadily: ${tops.join(',')}`);
        if (i === 1 && measured.key.length !== 3) fail(`${tag}: the bumped drop has ${measured.key.length} keyframes, not 3`);
      }
    }

    // Wait for every flight to end.
    await page.waitForFunction(() => document.querySelectorAll('.nnz-drop .drop.is-down').length >= 4, null, { timeout: 8000 }).catch(() => fail(`${tag}: drops never landed`));
    await page.waitForTimeout(type === 'seedlingdrop' ? 1800 : 300);
    await page.screenshot({ path: join(shots, `${type}_${theme}.png`) });

    await page.addScriptTag({ content: `globalThis.__toRgb = ${toRgb};` });
    const landed = await page.evaluate(
      () => {
        const toRgb = globalThis.__toRgb;
        return [...document.querySelectorAll('.plant')].map((p) => {
          const name = p.querySelector('.name');
          const s = getComputedStyle(name);
          const art = p.querySelector('.landed svg');
          const r = p.getBoundingClientRect();
          const edge = s.getPropertyValue('--drop-edge').trim();
          const bg = s.backgroundColor;
          return {
            text: name.textContent,
            font: parseFloat(s.fontSize),
            color: toRgb(s.color),
            behind: edge ? toRgb(edge) : toRgb(bg),
            art: !!art,
            visible: r.width > 0 && r.height > 0 && r.bottom <= innerHeight && r.right <= innerWidth,
          };
        });
      },
    );

    const names = landed.map((l) => l.text).sort().join(',');
    if (names !== 'Kitte,Moehdev,Stoney') fail(`${tag}: landed plants are ${names}, expected Kitte,Moehdev,Stoney (the miss grows nothing)`);
    const lum = ([r, g, b]) => {
      const f = (v) => { v /= 255; return v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; };
      return 0.2126 * f(r) + 0.7152 * f(g) + 0.0722 * f(b);
    };
    for (const l of landed) {
      if (!l.art) fail(`${tag}: ${l.text} has no seedling drawing`);
      if (!l.visible) fail(`${tag}: ${l.text} is outside the stage`);
      if (l.font < 24) fail(`${tag}: name ${l.text} is ${l.font}px < 24`);
      const [hi, lo] = [lum(l.color), lum(l.behind)].sort((a, b) => b - a);
      const ratio = (hi + 0.05) / (lo + 0.05);
      if (ratio < 4.5) fail(`${tag}: name ${l.text} contrast ${ratio.toFixed(2)} < 4.5`);
    }

    // No text under 18 px anywhere in the page.
    const small = await page.evaluate(() =>
      [...document.querySelectorAll('.nnz-drop *')]
        .filter((el) => [...el.childNodes].some((n) => n.nodeType === 3 && n.textContent.trim()))
        .map((el) => parseFloat(getComputedStyle(el).fontSize))
        .filter((f) => f < 18));
    if (small.length) fail(`${tag}: text under 18 px: ${small.join(',')}`);

    const errors = await page.evaluate(() => globalThis.__errors);
    if (errors.length) fail(`${tag}: reportError ${errors.join(' | ')}`);
    await page.close();
  }
}

// A saved setting change in the middle of a round must not change the round, and a frame type beats the saved one.
{
  const page = await browser.newPage({ viewport: { width: 1920, height: 1080 } });
  await page.setContent(html);
  await page.waitForFunction(() => typeof globalThis.__apply === 'function');
  await round(page, 'seedlingdrop', 'classic');
  await page.evaluate(() => globalThis.__apply({ gameType: 'parachute', pack_id: 'parachute', seedlingdrop_pack_id: 'seedlingdrop', hideAfterMs: 60000 }));
  await page.evaluate((d) => globalThis.__frame('game.running', d), DROPS[0]);
  await page.waitForSelector('.drop');
  const mid = await page.getAttribute('.nnz-drop', 'data-game-type');
  if (mid !== 'seedlingdrop') fail(`mid-round switch changed the round type to ${mid}`);
  await page.close();
}

await browser.close();
console.log(`screenshots: ${shots}`);
if (failures.length) {
  console.error(`${failures.length} failure(s):\n` + failures.slice(0, 40).join('\n'));
  process.exit(1);
}
console.log('drop render check passed: seedlingdrop x 4 themes, parachute, mid-round switch');
