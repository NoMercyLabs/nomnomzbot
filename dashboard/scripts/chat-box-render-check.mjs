// Renders the REAL chat_box.vue (compiled with the dashboard's Vue + Vite) on the REAL overlay-theme.css in headless
// Chromium and checks the Chat Box rules at 5, 8 and 12 messages, for several anchors and every theme.
//
//   cd dashboard
//   node scripts/chat-box-render-check.mjs            # exit code 1 when a rule fails
//
// Chromium: playwright-core needs a browser build. Set PWEXE to a chrome(-headless-shell) executable when the default
// lookup does not find one, e.g. (PowerShell):
//   $env:PWEXE="$env:LOCALAPPDATA\ms-playwright\chromium_headless_shell-1255\chrome-headless-shell-win64\chrome-headless-shell.exe"
// Screenshots go to SHOTS (default %TEMP%/chatbox-shots), never into the repo.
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
const chatBox = join(serverAssets, 'Assets/chat_box.vue');
const themeCss = readFileSync(join(serverAssets, 'Theme/overlay-theme.css'), 'utf8');
const shots = process.env.SHOTS ?? join(tmpdir(), 'chatbox-shots');
mkdirSync(shots, { recursive: true });

const work = mkdtempSync(join(tmpdir(), 'chatbox-build-'));
const entry = join(work, 'entry.ts');
writeFileSync(
  entry,
  `import { createApp } from 'vue'
import Chat from ${JSON.stringify(chatBox.replaceAll('\\', '/'))}
const handlers: Record<string, (d: unknown) => void> = {}
let settings: ((s: unknown) => void) | undefined
;(globalThis as any).NomNomz = {
  onSettings(cb: (s: unknown) => void) { settings = cb },
  on(e: string, f: (d: unknown) => void) { handlers[e] = f },
  off() {},
  image: (u: string) => u,
}
;(globalThis as any).__apply = (s: unknown) => settings && settings(s)
;(globalThis as any).__chat = (m: unknown) => handlers.ChatMessage && handlers.ChatMessage(m)
;(globalThis as any).__clear = () => handlers.ChatCleared && handlers.ChatCleared(undefined)
createApp(Chat).mount('#app')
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
    lib: { entry, formats: ['iife'], name: 'ChatBoxHarness', fileName: () => 'bundle.js' },
  },
});
const outFiles = readdirSync(join(work, 'out'));
const js = readFileSync(join(work, 'out/bundle.js'), 'utf8');
const css = outFiles.filter((f) => f.endsWith('.css')).map((f) => readFileSync(join(work, 'out', f), 'utf8')).join('\n');

const THEMES = ['sticker', 'ink', 'print', 'classic'];
const ANCHORS = ['bottom-left', 'top-left', 'center', 'bottom-right', 'top-right'];
const COUNTS = [5, 8, 12];
const VIEWPORTS = [
  { name: '1080p', width: 1920, height: 1080 },
  { name: 'source-660x796', width: 660, height: 796 },
];

const html = `<!doctype html><html><head><meta charset="utf-8"><style>${themeCss}</style><style>${css}</style>
<style>html,body{margin:0;background:#2b2f36;overflow:hidden}</style></head><body><div id="app"></div>
<script>${js.replaceAll('</script', '<\\/script')}</script></body></html>`;

const exe = process.env.PWEXE;
const browser = await chromium.launch(exe ? { executablePath: exe } : {});
const failures = [];
const fail = (msg) => failures.push(msg);

const NAMES = ['Stoney', 'Kitte', 'Moehdev', 'PixelPlush', 'CodingGarden', 'NoMercy'];
const TEXTS = [
  'hello chat, this is a short one',
  'a longer message that wraps onto a second line so rows are not all the same height, because real chat is like that',
  'gg',
  'who else is here for the drop game tonight and has been waiting all day for it to start',
];

const svg = (fill) =>
  'data:image/svg+xml;utf8,' +
  encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" width="64" height="64"><circle cx="32" cy="32" r="30" fill="${fill}"/></svg>`);
const AVATAR = svg('#00aaff');
const BADGE = svg('#ffaa00');
const EMOTE = svg('#ff0066');
const PRONOUNS = ['he/him', 'she/her', 'they/them', 'it/its'];

function message(i) {
  return {
    id: `m${i}`,
    userId: `u${i}`,
    displayName: NAMES[i % NAMES.length],
    color: ['#ff4500', '#1e90ff', '#2e8b57', ''][i % 4],
    message: `#${i} ${TEXTS[i % TEXTS.length]}`,
    fragments: [
      { type: 'text', text: `#${i} ${TEXTS[i % TEXTS.length]} ` },
      { type: 'emote', text: 'Kappa', emote: { urls: { 2: EMOTE } } },
    ],
    badges: [{ urls: { 2: BADGE } }, { urls: { 2: BADGE } }],
    avatarUrl: AVATAR,
    pronouns: PRONOUNS[i % PRONOUNS.length],
    timestamp: '2026-11-28T12:00:00Z',
  };
}

for (const vp of VIEWPORTS) {
  const page = await browser.newPage({ viewport: { width: vp.width, height: vp.height } });
  await page.setContent(html);
  await page.waitForFunction(() => typeof globalThis.__apply === 'function');

  for (const theme of THEMES) {
    for (const anchor of ANCHORS) {
      const runs = [];
      for (const count of COUNTS) {
        await page.evaluate(
          ({ theme, anchor }) => {
            globalThis.__clear();
            document.documentElement.setAttribute('data-nnz-theme', theme);
            globalThis.__apply({ overlayTheme: theme, anchor, maxMessages: 12, flow: 'up', showAvatar: true, showBadges: true, showEmotes: true });
          },
          { theme, anchor },
        );
        await page.waitForTimeout(60);
        for (let i = 1; i <= count; i++) await page.evaluate((m) => globalThis.__chat(m), message(i));
        await page.waitForTimeout(1100);

        const measured = await page.evaluate(() => {
          const list = document.querySelector('.nnz-chatbox');
          const lines = [...list.querySelectorAll(':scope > .line')].filter((l) => !l.classList.contains('nnz-leave-active'));
          const rect = (el) => {
            const r = el.getBoundingClientRect();
            return { top: r.top, bottom: r.bottom, left: r.left, right: r.right };
          };
          const fonts = [];
          for (const el of list.querySelectorAll('.line *')) {
            if (el.tagName === 'IMG') continue;
            const own = [...el.childNodes].some((n) => n.nodeType === 3 && n.textContent.trim());
            if (own) fonts.push(parseFloat(getComputedStyle(el).fontSize));
          }
          return {
            box: rect(list),
            lines: lines.map((l) => ({
              rect: rect(l),
              text: l.querySelector('.body')?.textContent.trim() ?? '',
              body: parseFloat(getComputedStyle(l.querySelector('.body')).fontSize),
              name: parseFloat(getComputedStyle(l.querySelector('.name')).fontSize),
            })),
            minFont: Math.min(...fonts),
          };
        });
        runs.push({ count, ...measured });
        await page.screenshot({ path: join(shots, `${vp.name}_${theme}_${anchor}_${count}.png`) });
      }

      const tag = `${vp.name} ${theme} ${anchor}`;
      let bodyRef = null;
      for (const run of runs) {
        const where = `${tag} @${run.count}`;
        if (run.lines.length === 0) {
          fail(`${where}: no line rendered`);
          continue;
        }
        for (const l of run.lines) {
          bodyRef ??= l.body;
          if (l.body < 24) fail(`${where}: body text ${l.body}px < 24`);
          if (l.name < 24) fail(`${where}: name ${l.name}px < 24`);
          if (l.body !== bodyRef || l.name !== bodyRef) fail(`${where}: text size changed (${l.body}/${l.name} vs ${bodyRef})`);
          if (l.rect.top < run.box.top - 1 || l.rect.bottom > run.box.bottom + 1 || l.rect.left < run.box.left - 1 || l.rect.right > run.box.right + 1)
            fail(`${where}: a line is clipped: ${JSON.stringify(l.rect)} outside ${JSON.stringify(run.box)}`);
        }
        if (run.minFont < 18) fail(`${where}: some text is ${run.minFont}px < 18`);

        // Oldest dropped first: what shows is a run of the newest messages, ending at the newest one.
        const nums = run.lines.map((l) => Number(/^#(\d+)/.exec(l.text)?.[1]));
        if (nums.at(-1) !== run.count || nums.some((n, i) => i > 0 && n !== nums[i - 1] + 1))
          fail(`${where}: lines are not the newest ones in order: ${nums.join(',')}`);
        if (run.count === 12 && vp.name !== '1080p' && nums.length >= 12)
          fail(`${where}: nothing was dropped in a source that cannot hold 12 lines`);
      }

      // The anchor point stays put across 5, 8 and 12 messages.
      const edge = (run) => {
        const first = run.lines[0].rect;
        const last = run.lines.at(-1).rect;
        if (anchor.startsWith('bottom')) return last.bottom;
        if (anchor.startsWith('top')) return first.top;
        return (first.top + last.bottom) / 2;
      };
      const edges = runs.filter((r) => r.lines.length).map(edge);
      const spread = Math.max(...edges) - Math.min(...edges);
      // A centred stack may shift by a rounding half-pixel per dropped/added line pair; edges must not.
      if (spread > 1.5) fail(`${tag}: anchor ${anchor.startsWith('bottom') ? 'bottom' : anchor.startsWith('top') ? 'top' : 'centre'} edge moved by ${spread.toFixed(1)}px: ${edges.map((e) => e.toFixed(1)).join(', ')}`);
    }
  }
  await page.close();
}

// Phase 2: every anchor (all nine) x every flow (up, down, top), with images, badges, pronouns and emotes.
const ALL_ANCHORS = ['top-left', 'top', 'top-right', 'left', 'center', 'right', 'bottom-left', 'bottom', 'bottom-right'];
const FLOWS = ['up', 'down', 'top'];
const sheetCells = [];
{
  const page = await browser.newPage({ viewport: { width: 660, height: 796 } });
  await page.setContent(html);
  await page.waitForFunction(() => typeof globalThis.__apply === 'function');
  for (const flow of FLOWS) {
    for (const anchor of ALL_ANCHORS) {
      const runs = [];
      for (const count of [5, 8, 12]) {
        await page.evaluate(
          ({ anchor, flow }) => {
            globalThis.__clear();
            document.documentElement.setAttribute('data-nnz-theme', 'classic');
            globalThis.__apply({ overlayTheme: 'classic', anchor, flow, maxMessages: 12, showAvatar: true, showBadges: true, showEmotes: true });
          },
          { anchor, flow },
        );
        await page.waitForTimeout(60);
        for (let i = 1; i <= count; i++) await page.evaluate((m) => globalThis.__chat(m), message(i));
        await page.waitForTimeout(1100);
        const m = await page.evaluate(() => {
          const list = document.querySelector('.nnz-chatbox');
          const box = list.getBoundingClientRect();
          const lines = [...list.querySelectorAll(':scope > .line')].filter((l) => !l.classList.contains('nnz-leave-active'));
          const loaded = (sel) => [...list.querySelectorAll(sel)].filter((i) => i.complete && i.naturalWidth > 0 && i.getBoundingClientRect().width > 0).length;
          return {
            box: { top: box.top, bottom: box.bottom, left: box.left, right: box.right },
            lines: lines.map((l) => {
              const r = l.getBoundingClientRect();
              return {
                top: r.top, bottom: r.bottom, left: r.left, right: r.right,
                n: Number(/^#(\d+)/.exec(l.querySelector('.body')?.textContent.trim() ?? '')?.[1]),
                body: parseFloat(getComputedStyle(l.querySelector('.body')).fontSize),
                pron: !!l.querySelector('.pron'),
              };
            }),
            avatars: loaded('.avatar'), badges: loaded('.badge'), emotes: loaded('.emote'),
          };
        });
        runs.push({ count, ...m });
        const file = join(shots, `flow-${flow}_${anchor}_${count}.png`);
        await page.screenshot({ path: file });
        if (count === 8) sheetCells.push({ flow, anchor, file });
      }
      const tag = `flow ${flow} ${anchor}`;
      for (const run of runs) {
        const where = `${tag} @${run.count}`;
        if (!run.lines.length) { fail(`${where}: no line rendered`); continue; }
        if (run.avatars < run.lines.length) fail(`${where}: avatars not showing (${run.avatars}/${run.lines.length})`);
        if (run.badges < run.lines.length * 2) fail(`${where}: badges not showing (${run.badges})`);
        if (run.emotes < run.lines.length) fail(`${where}: emotes not showing (${run.emotes})`);
        if (run.lines.some((l) => PRONOUNS[l.n % PRONOUNS.length] && !l.pron)) fail(`${where}: pronouns missing`);
        for (const l of run.lines) {
          if (l.body < 24) fail(`${where}: body ${l.body}px < 24`);
          if (l.top < run.box.top - 1 || l.bottom > run.box.bottom + 1 || l.left < run.box.left - 1 || l.right > run.box.right + 1)
            fail(`${where}: line #${l.n} clipped`);
        }
        const nums = run.lines.map((l) => l.n);
        const ordered = flow === 'down' ? nums.every((n, i) => i === 0 || n === nums[i - 1] - 1) && nums[0] === run.count
          : nums.every((n, i) => i === 0 || n === nums[i - 1] + 1) && nums.at(-1) === run.count;
        if (!ordered) fail(`${where}: wrong message order for flow ${flow}: ${nums.join(',')}`);
      }
      // The anchor decides where the stack sits, for every flow. Flow only decides the message order.
      const top = (r) => Math.min(...r.lines.map((l) => l.top));
      const bottom = (r) => Math.max(...r.lines.map((l) => l.bottom));
      const edge = (r) => {
        if (anchor.startsWith('bottom')) return bottom(r);
        if (anchor.startsWith('top')) return top(r);
        return (top(r) + bottom(r)) / 2;
      };
      const edges = runs.map(edge);
      const spread = Math.max(...edges) - Math.min(...edges);
      if (spread > 1.5) fail(`${tag}: anchor point moved ${spread.toFixed(1)}px: ${edges.map((e) => e.toFixed(1)).join(', ')}`);
      for (const run of runs) {
        const centre = (run.box.top + run.box.bottom) / 2;
        const away = anchor.startsWith('bottom')
          ? run.box.bottom - bottom(run)
          : anchor.startsWith('top')
            ? top(run) - run.box.top
            : Math.abs((top(run) + bottom(run)) / 2 - centre);
        const limit = anchor.startsWith('top') || anchor.startsWith('bottom') ? 48 : 8;
        if (away > limit) fail(`${tag} @${run.count}: the stack is ${away.toFixed(0)}px from its anchor point`);
      }
    }
  }
  await page.close();

  // A narrow source with large text: a short name stays whole and the pronouns never break in the middle.
  const narrow = await browser.newPage({ viewport: { width: 420, height: 600 } });
  await narrow.setContent(html);
  await narrow.waitForFunction(() => typeof globalThis.__apply === 'function');
  for (const fontSize of [32, 48]) {
    await narrow.evaluate((size) => {
      globalThis.__clear();
      globalThis.__apply({ anchor: 'bottom-left', flow: 'up', maxMessages: 12, fontSize: size, showAvatar: true, showBadges: true });
    }, fontSize);
    await narrow.waitForTimeout(60);
    for (let i = 1; i <= 8; i++) await narrow.evaluate((m) => globalThis.__chat(m), message(i));
    await narrow.waitForTimeout(1100);
    const broken = await narrow.evaluate(() =>
      [...document.querySelectorAll('.nnz-chatbox > .line:not(.nnz-leave-active)')].flatMap((line) => {
        const name = line.querySelector('.name');
        const pron = line.querySelector('.pron');
        const found = [];
        if (name.scrollWidth > name.clientWidth + 1) found.push(`name '${name.textContent.trim()}' is cut off`);
        if (pron && pron.getClientRects().length && pron.getBoundingClientRect().height > parseFloat(getComputedStyle(pron).fontSize) * 2)
          found.push(`pronouns '${pron.textContent.trim()}' break over two lines`);
        return found;
      }),
    );
    for (const problem of broken) fail(`420x600 at ${fontSize}px: ${problem}`);
    await narrow.screenshot({ path: join(shots, `narrow_${fontSize}.png`) });
  }

  // A name row that wraps follows the anchor on every one of its rows, not only on the first.
  for (const anchor of ['bottom-left', 'bottom', 'bottom-right']) {
    await narrow.evaluate((a) => {
      globalThis.__clear();
      globalThis.__apply({ anchor: a, flow: 'up', maxMessages: 12, fontSize: 48, showAvatar: true, showBadges: true });
    }, anchor);
    await narrow.waitForTimeout(60);
    for (let i = 1; i <= 8; i++) await narrow.evaluate((m) => globalThis.__chat(m), message(i));
    await narrow.waitForTimeout(1100);
    const astray = await narrow.evaluate((a) =>
      [...document.querySelectorAll('.nnz-chatbox > .line:not(.nnz-leave-active)')].flatMap((line) => {
        // The header's rows, and the rows inside the name tag when the pronouns wrap under the name.
        const astrayRows = (parts, frame, what) => {
          const style = getComputedStyle(frame);
          const box = frame.getBoundingClientRect();
          const left = box.left + parseFloat(style.borderLeftWidth) + parseFloat(style.paddingLeft);
          const right = box.right - parseFloat(style.borderRightWidth) - parseFloat(style.paddingRight);
          const rows = [];
          for (const part of parts) {
            const r = part.getBoundingClientRect();
            if (!r.width) continue;
            const middle = (r.top + r.bottom) / 2;
            const row = rows.find((x) => middle > x.top && middle < x.bottom);
            if (row) Object.assign(row, { left: Math.min(row.left, r.left), right: Math.max(row.right, r.right) });
            else rows.push({ top: r.top, bottom: r.bottom, left: r.left, right: r.right });
          }
          return rows
            .map((r) => (a.endsWith('right') ? right - r.right : a.endsWith('left') ? r.left - left : (r.left + r.right) / 2 - (left + right) / 2))
            .filter((off) => Math.abs(off) > 4)
            .map((off) => `${what} is ${Math.abs(off).toFixed(0)}px away from its anchor side`);
        };
        // The header's rows sit in the line's content box; the tag's rows sit in the tag's own.
        const head = line.querySelector('.head');
        const tagBox = head.querySelector('.tag');
        return [
          ...astrayRows(head.children, line, 'a name row'),
          ...(tagBox ? astrayRows(tagBox.children, tagBox, 'a row inside the name tag') : []),
        ];
      }), anchor);
    for (const problem of new Set(astray)) fail(`420x600 ${anchor}: ${problem}`);
  }
  await narrow.close();

  // The look settings: chat width and line width work in every theme, and Classic starts as the old chat (equal lines)
  // at a readable size. No theme draws a colored role edge, and Classic draws no border.
  const look = await browser.newPage({ viewport: { width: 1920, height: 1080 } });
  await look.setContent(html);
  await look.waitForFunction(() => typeof globalThis.__apply === 'function');
  const LOOKS = [
    { name: 'classic default', theme: 'classic', settings: {}, width: 630, equal: true },
    { name: 'classic fit', theme: 'classic', settings: { lineWidth: 'fit' }, width: 630, equal: false },
    { name: 'classic 900 wide', theme: 'classic', settings: { chatWidth: 900 }, width: 900, equal: true },
    { name: 'sticker default', theme: 'sticker', settings: {}, width: 630, equal: false },
    { name: 'sticker equal', theme: 'sticker', settings: { lineWidth: 'equal' }, width: 630, equal: true },
    { name: 'ink default', theme: 'ink', settings: {}, width: 630, equal: false },
    { name: 'print equal, 480 wide', theme: 'print', settings: { lineWidth: 'equal', chatWidth: 480 }, width: 480, equal: true },
  ];
  const lookCells = [];
  for (const wanted of LOOKS) {
    await look.evaluate(({ theme, settings }) => {
      globalThis.__clear();
      document.documentElement.setAttribute('data-nnz-theme', theme);
      globalThis.__apply({ overlayTheme: theme, anchor: 'bottom-left', flow: 'up', maxMessages: 5, showAvatar: true, showBadges: true, chatWidth: 630, lineWidth: 'theme', ...settings });
    }, wanted);
    await look.waitForTimeout(60);
    for (let i = 1; i <= 5; i++) await look.evaluate((m) => globalThis.__chat(m), { ...message(i), message: i % 2 ? 'gg' : message(i).message, fragments: [{ type: 'text', text: i % 2 ? 'gg' : message(i).message }], isModerator: true });
    await look.waitForTimeout(1100);
    const rows = await look.evaluate(() =>
      [...document.querySelectorAll('.nnz-chatbox > .line:not(.nnz-leave-active)')].map((line) => {
        const style = getComputedStyle(line);
        // A gradient panel (print) has no background color, so the alpha is the weakest color stop.
        const paint = style.backgroundImage.includes('gradient') ? style.backgroundImage : style.backgroundColor;
        const alphas = (paint.match(/(?:rgba?|color)\([^()]+\)/g) ?? []).map((color) => {
          const alpha = color.startsWith('rgb') ? color.slice(color.indexOf('(') + 1, -1).split(',')[3] : color.slice(0, -1).split('/')[1];
          return alpha === undefined ? 1 : Number(alpha);
        });
        return {
          width: line.offsetWidth,
          left: parseFloat(style.borderLeftWidth),
          leftColor: style.borderLeftColor,
          rightColor: style.borderRightColor,
          alpha: alphas.length ? Math.min(...alphas) : 0,
        };
      }),
    );
    if (rows.length !== 5) fail(`${wanted.name}: ${rows.length} of 5 lines rendered`);
    const widths = rows.map((r) => r.width);
    if (Math.max(...widths) > wanted.width + 1) fail(`${wanted.name}: a line is ${Math.max(...widths)}px, wider than ${wanted.width}`);
    if (wanted.equal && widths.some((w) => Math.abs(w - wanted.width) > 1)) fail(`${wanted.name}: lines are not ${wanted.width}px each: ${widths.join(',')}`);
    if (!wanted.equal && new Set(widths).size === 1) fail(`${wanted.name}: lines do not fit their text: ${widths.join(',')}`);
    for (const r of rows) {
      if (r.leftColor !== r.rightColor) { fail(`${wanted.name}: uneven left edge ${r.left}px ${r.leftColor}`); break; }
      if (wanted.theme === 'classic' && r.left !== 0) { fail(`${wanted.name}: classic draws a ${r.left}px border`); break; }
    }
    if (rows.some((r) => r.alpha < 0.92)) fail(`${wanted.name}: panel is see-through (${Math.min(...rows.map((r) => r.alpha))})`);
    const file = join(shots, `look_${lookCells.length}.png`);
    await look.screenshot({ path: file, clip: { x: 0, y: 330, width: 960, height: 750 } });
    lookCells.push({ name: wanted.name, file });
  }
  await look.setViewportSize({ width: 1500, height: 900 });
  await look.setContent(`<body style="margin:8px;background:#111;display:grid;grid-template-columns:repeat(4,480px);gap:8px">${lookCells.map((c) => `<figure style="margin:0;font:600 16px system-ui;color:#fff"><div>${c.name}</div><img width="480" src="data:image/png;base64,${readFileSync(c.file).toString('base64')}"></figure>`).join('')}</body>`);
  await look.screenshot({ path: join(shots, 'contact-sheet_look.png'), fullPage: true });
  await look.close();

  // One contact sheet: a row per flow, a column per anchor (8 messages, 660x796 source, classic theme).
  const cell = (c) =>
    `<figure style="margin:0;font:600 16px system-ui;color:#fff"><div>${c.anchor}</div><img width="210" src="data:image/png;base64,${readFileSync(c.file).toString('base64')}"></figure>`;
  const rows = FLOWS.map((f) => `<h2 style="color:#fff;font:700 22px system-ui;margin:12px 0 4px">flow: ${f}</h2><div style="display:flex;gap:6px">${sheetCells.filter((c) => c.flow === f).map(cell).join('')}</div>`).join('');
  const sheet = await browser.newPage({ viewport: { width: 2000, height: 1000 } });
  await sheet.setContent(`<body style="margin:8px;background:#111">${rows}</body>`);
  await sheet.screenshot({ path: join(shots, 'contact-sheet_anchors_x_flows.png'), fullPage: true });
  await sheet.close();
}
await browser.close();
console.log(`screenshots: ${shots}`);
if (failures.length) {
  console.error(`${failures.length} failure(s):\n` + failures.slice(0, 40).join('\n'));
  process.exit(1);
}
console.log(`chat box render check passed: ${VIEWPORTS.length} sizes x ${THEMES.length} themes x ${ANCHORS.length} anchors x ${COUNTS.length} counts`);
