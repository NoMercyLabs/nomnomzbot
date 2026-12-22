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

import { readFileSync } from 'node:fs';

import { describe, expect, it } from 'vitest';
import type { Plugin, UserConfig } from 'vite';

import siteConfig, { siteDomain, sitePages } from '../../vite.site.config';
import { siteFiles, siteMeta } from '../siteFiles';

type EmittedFile = { fileName: string; source: string };

// Runs the plugin's bundle step against a bundle that holds only the built page.
function emittedBy(plugin: Plugin, page: string): { files: EmittedFile[]; bundle: Record<string, unknown> } {
  const files: EmittedFile[] = [];
  const bundle: Record<string, unknown> = { 'site.html': { type: 'asset', source: page } };
  const hook = plugin.generateBundle as unknown as {
    handler: (this: unknown, options: unknown, bundle: Record<string, unknown>) => void;
  };

  hook.handler.call(
    { emitFile: (file: EmittedFile) => files.push(file) },
    {},
    bundle,
  );

  return { files, bundle };
}

describe('the public site build', () => {
  const config: UserConfig = siteConfig;
  const pluginNames: string[] = (config.plugins ?? [])
    .flat()
    .map((plugin) => (plugin && typeof plugin === 'object' && 'name' in plugin ? plugin.name : ''));

  it('writes to dist-site from the site page and carries no service worker or manifest', () => {
    expect(config.build?.outDir).toBe('dist-site');
    const input = config.build?.rollupOptions?.input as Record<string, string>;
    expect(input.site).toMatch(/site\.html$/);
    expect(input['widget-demo']).toMatch(/widget-demo\.html$/);
    expect(pluginNames.some((name) => name.includes('pwa'))).toBe(false);
    expect(pluginNames).toContain('nnz:site-files');
  });

  // The host answers a path with 404 unless a file of that name exists: every real page needs its own file.
  it('has a file for every page the config lists', () => {
    const built = emittedBy(siteFiles(siteDomain, sitePages), 'page');
    const files: string[] = built.files.map((file) => file.fileName);

    expect(sitePages.every((path) => files.includes(`${path}.html`))).toBe(true);
  });

  it('keeps sign-in closed in the site mode', () => {
    const env: string = readFileSync('./.env.site', 'utf8');

    expect(env).toMatch(/^VITE_SIGN_IN_OPEN=false$/m);
  });

  it('serves the page as index.html and 404.html with the domain, the no-Jekyll marker and robots.txt', () => {
    const { files, bundle } = emittedBy(siteFiles('nomnomz.bot', ['login']), '<html>page</html>');
    const byName: Map<string, string> = new Map(files.map((file) => [file.fileName, file.source]));

    expect(bundle['site.html']).toBeUndefined();
    expect(byName.get('index.html')).toBe('<html>page</html>');
    expect(byName.get('404.html')).toBe('<html>page</html>');
    expect(byName.get('login.html')).toBe('<html>page</html>');
    expect(byName.get('CNAME')).toBe('nomnomz.bot\n');
    expect(byName.get('.nojekyll')).toBe('');
    expect(byName.get('robots.txt')).toContain('Allow: /');
  });

  it('fills the title, description and Open Graph tags from the English home words', () => {
    const words = JSON.parse(readFileSync('./src/views/site/home/i18n/en.json', 'utf8')) as {
      site: { home: { title: string; description: string } };
    };
    const transform = siteFiles('nomnomz.bot', []).transformIndexHtml as (html: string) => string;
    const html: string = transform('<head><!-- site:meta --></head>');

    expect(html).toContain(`<title>${words.site.home.title}</title>`);
    expect(html).toContain(`<meta name="description" content="${words.site.home.description}" />`);
    expect(html).toContain(`<meta property="og:title" content="${words.site.home.title}" />`);
    expect(html).toContain('<meta property="og:url" content="https://nomnomz.bot/" />');
    expect(html).not.toContain('site:meta');
  });

  it('gives a link preview everything it shows: both card kinds, a picture with its size and its words', () => {
    const transform = siteFiles('nomnomz.bot', []).transformIndexHtml as (html: string) => string;
    const html: string = transform('<head><!-- site:meta --></head>');
    const words = JSON.parse(readFileSync('./src/views/site/home/i18n/en.json', 'utf8')) as {
      site: { home: { title: string; shareAlt: string } };
    };

    expect(html).toContain('<meta property="og:image" content="https://nomnomz.bot/og-image.png" />');
    expect(html).toContain(`<meta property="og:image:alt" content="${words.site.home.shareAlt}" />`);
    expect(html).toContain('<meta property="og:locale" content="en_US" />');
    expect(html).toContain('<meta name="twitter:card" content="summary_large_image" />');
    expect(html).toContain(`<meta name="twitter:title" content="${words.site.home.title}" />`);
    expect(html).toContain('<meta name="twitter:image" content="https://nomnomz.bot/og-image.png" />');
  });

  it('gives the features page its own title, description, address and picture', () => {
    const words = JSON.parse(readFileSync('./src/views/site/features/i18n/en.json', 'utf8')) as {
      site: { features: { pageTitle: string; description: string } };
    };
    const plugin: Plugin = siteFiles('nomnomz.bot', ['features', 'login']);
    const transform = plugin.transformIndexHtml as (html: string) => string;
    const home: string = transform('<head><!-- site:meta --></head>');
    const { files } = emittedBy(plugin, home);
    const byName: Map<string, string> = new Map(files.map((file) => [file.fileName, file.source]));
    const features: string = byName.get('features.html') ?? '';

    expect(features).toContain(`<title>${words.site.features.pageTitle}</title>`);
    expect(features).toContain(`<meta name="description" content="${words.site.features.description}" />`);
    expect(features).toContain('<link rel="canonical" href="https://nomnomz.bot/features" />');
    expect(features).toContain('<meta property="og:url" content="https://nomnomz.bot/features" />');
    expect(features).toContain('<meta property="og:image" content="https://nomnomz.bot/og-features.png" />');
    expect(features).not.toContain('og-image.png');
    // The home page and a page without words of its own keep the home page's tags.
    expect(byName.get('index.html')).toBe(home);
    expect(byName.get('login.html')).toBe(home);
  });

  // The bot's server sends index.html for any address, so the app build needs the features page as a file too.
  it('writes the features page with its own tags in the app build, which the bot serves', () => {
    const plugin: Plugin = siteMeta('nomnomz.bot');
    const transform = plugin.transformIndexHtml as (html: string) => string;
    const home: string = transform('<head><!-- site:meta --></head>');
    const files: EmittedFile[] = [];
    const hook = plugin.generateBundle as unknown as {
      handler: (this: unknown, options: unknown, bundle: Record<string, unknown>) => void;
    };

    hook.handler.call(
      { emitFile: (file: EmittedFile) => files.push(file) },
      {},
      { 'index.html': { type: 'asset', source: home } },
    );

    expect(files.map((file) => file.fileName)).toEqual(['features.html']);
    expect(files[0]?.source).toContain('<link rel="canonical" href="https://nomnomz.bot/features" />');
    expect(files[0]?.source).toContain('<meta property="og:image" content="https://nomnomz.bot/og-features.png" />');
    expect(files[0]?.source).not.toContain('og-image.png');
  });

  it('lists the pages with words of their own in a sitemap that robots.txt points at', () => {
    const { files } = emittedBy(siteFiles('nomnomz.bot', ['features', 'login']), 'page');
    const byName: Map<string, string> = new Map(files.map((file) => [file.fileName, file.source]));
    const sitemap: string = byName.get('sitemap.xml') ?? '';

    expect(sitemap).toContain('<loc>https://nomnomz.bot/</loc>');
    expect(sitemap).toContain('<loc>https://nomnomz.bot/features</loc>');
    expect(sitemap).not.toContain('login');
    expect(byName.get('robots.txt')).toContain('Sitemap: https://nomnomz.bot/sitemap.xml');
  });

  it('has every link preview picture in the public folder at 1200 by 630', () => {
    const sizes: number[][] = ['og-image.png', 'og-features.png'].map((name) => {
      const header: Buffer = readFileSync(`./public/${name}`).subarray(16, 24);

      return [header.readUInt32BE(0), header.readUInt32BE(4)];
    });

    expect(sizes).toEqual([[1200, 630], [1200, 630]]);
  });
});
