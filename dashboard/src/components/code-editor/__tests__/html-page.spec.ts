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

// A plain HTML widget is written as a normal web page; these are the ways such a page uses a file next to it.
import { describe, expect, it } from 'vitest';

import { planHtmlPage, renderHtmlPage } from '../../../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Html/html-page.js';
import { mediaPointer } from '../media-file';

const LINK = '/api/v1/assets/file/01234567-89ab-cdef-0123-456789abcdef/qr-1';

const PROJECT = {
  'assets/qr.png': mediaPointer(LINK),
  'assets/my qr.png': mediaPointer(LINK),
  'css/style.css': '@import "./base.css"; p { background: url("../assets/qr.png") }',
  'css/base.css': '@import "./style.css"; b { color: red }',
  'main.js': 'const end = "</script>";',
};

function render(html: string, bundles: string[] = []): string {
  return renderHtmlPage({ ...PROJECT, 'index.html': html }, 'index.html', bundles);
}

describe('a plain HTML widget page', () => {
  it.each([
    ['<img src="assets/qr.png">', `<img src="${LINK}">`],
    ['<img alt="a > b" src=\'./assets/qr.png\'>', `<img alt="a > b" src='${LINK}'>`],
    ['<img src=/assets/qr.png>', `<img src="${LINK}">`],
    ['<img src="assets/my%20qr.png">', `<img src="${LINK}">`],
    ['<img srcset="assets/qr.png 1x, https://a.test/b.png 2x">', `<img srcset="${LINK} 1x, https://a.test/b.png 2x">`],
    ['<p style="background: url(assets/qr.png)">', `<p style="background: url(${LINK})">`],
    ['<style>p { background: url(\'assets/qr.png\') }</style>', `<style>p { background: url(${LINK}) }</style>`],
    ['<link rel="stylesheet" href="css/style.css">', `<style> b { color: red } p { background: url(${LINK}) }</style>`],
    ['<script src="main.js"></script><p>', '<script>const end = "<\\/script>";</script><p>'],
    ['<script defer src="main.js"></script><body><p></body>', '<body><p><script defer>const end = "<\\/script>";</script></body>'],
  ])('%s', (html, expected) => {
    expect(render(html)).toBe(expected);
  });

  it.each([
    '<img src="assets/gone.png">',
    '<img src="https://a.test/assets/qr.png">',
    '<img data-src="assets/qr.png">',
    '<!-- <img src="assets/qr.png"> -->',
    '<script>const html = \'<img src="assets/qr.png">\';</script>',
    '<script type="module">const a = 1;</script>',
    '<link rel="stylesheet" href="https://a.test/style.css">',
  ])('leaves %s as written', (html) => {
    expect(render(html)).toBe(html);
    expect(planHtmlPage({ ...PROJECT, 'index.html': html }, 'index.html')).toEqual([]);
  });

  // Stoney 2026-12-07: "I think it's better to only allow our own assets for the time being."
  it.each([
    '<script type="module">import "https://a.test/a.js";</script>',
    '<script type="module" src="https://a.test/a.js"></script>',
    '<script src="https://a.test/a.js"></script>',
  ])('hands the outside code in %s to the bundler, which refuses it', (html) => {
    expect(planHtmlPage({ 'index.html': `\n${html}` }, 'index.html')).toEqual(['\nimport "https://a.test/a.js";']);
  });

  it('plans each module script at its own line and puts the bundles back in order', () => {
    const html = '<p>\n<script type="module">import "./main.js";</script>\n<script type="module" src="main.js"></script>';

    expect(planHtmlPage({ ...PROJECT, 'index.html': html }, 'index.html'))
      .toEqual(['\nimport "./main.js";', '\n\nimport "./main.js";']);

    expect(render(html, ['one$&', 'two']))
      .toBe('<p>\n<script type="module">one$&</script>\n<script type="module">two</script>');
  });
});
