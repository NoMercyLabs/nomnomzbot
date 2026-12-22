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

import type { Plugin } from 'vite';

type Words = Record<string, string>;
type SiteWords = { site: Record<string, Words> };

// What a search result and a link preview say about one page.
type PageMeta = {
  // The page's address under the origin: '' for the home page.
  path: string;
  title: string;
  description: string;
  // The link preview picture in the public folder (1200 × 630, scripts/capture-og-image.mjs) and its words.
  image: string;
  imageAlt: string;
};

const metaMarker: string = '<!-- site:meta -->';

function wordsOf(view: string): Words {
  const file = JSON.parse(readFileSync(`./src/views/site/${view}/i18n/en.json`, 'utf8')) as SiteWords;

  return file.site[view] ?? {};
}

// The pages with a title, a description and a picture of their own, read from each page's English words so the
// page, its search result and its link preview say the same thing. Any other page carries the home page's.
function pageMetas(): PageMeta[] {
  const home: Words = wordsOf('home');
  const features: Words = wordsOf('features');

  return [
    {
      path: '',
      title: home.title ?? '',
      description: home.description ?? '',
      image: 'og-image.png',
      imageAlt: home.shareAlt ?? '',
    },
    {
      path: 'features',
      title: features.pageTitle ?? '',
      description: features.description ?? '',
      image: 'og-features.png',
      imageAlt: features.shareAlt ?? '',
    },
  ];
}

function escapeAttribute(text: string): string {
  return text.replaceAll('&', '&amp;').replaceAll('"', '&quot;').replaceAll('<', '&lt;');
}

// What search engines read about the product: free, runs on the web and on your own machine.
function structuredData(origin: string, description: string): string {
  return JSON.stringify({
    '@context': 'https://schema.org',
    '@type': 'SoftwareApplication',
    'name': 'NomNomzBot',
    'url': `${origin}/`,
    'applicationCategory': 'MultimediaApplication',
    'operatingSystem': 'Web, Windows, macOS, Linux',
    description,
    'offers': { '@type': 'Offer', 'price': '0', 'priceCurrency': 'USD' },
  }).replaceAll('<', '\\u003c');
}

// One page's title, description, canonical link and link preview tags (Open Graph, and the card tags the
// sites that do not read Open Graph ask for). The home page also carries the structured data.
function metaTags(origin: string, page: PageMeta): string {
  const title: string = escapeAttribute(page.title);
  const description: string = escapeAttribute(page.description);
  const address: string = `${origin}/${page.path}`;
  const image: string = `${origin}/${page.image}`;
  const imageAlt: string = escapeAttribute(page.imageAlt);
  const data: string[] = page.path === ''
    ? [`<script type="application/ld+json">${structuredData(origin, page.description)}</script>`]
    : [];

  return [
    `<title>${title}</title>`,
    `<meta name="description" content="${description}" />`,
    `<link rel="canonical" href="${address}" />`,
    `<meta property="og:type" content="website" />`,
    `<meta property="og:site_name" content="NomNomzBot" />`,
    `<meta property="og:locale" content="en_US" />`,
    `<meta property="og:title" content="${title}" />`,
    `<meta property="og:description" content="${description}" />`,
    `<meta property="og:url" content="${address}" />`,
    `<meta property="og:image" content="${image}" />`,
    `<meta property="og:image:type" content="image/png" />`,
    `<meta property="og:image:width" content="1200" />`,
    `<meta property="og:image:height" content="630" />`,
    `<meta property="og:image:alt" content="${imageAlt}" />`,
    `<meta name="twitter:card" content="summary_large_image" />`,
    `<meta name="twitter:title" content="${title}" />`,
    `<meta name="twitter:description" content="${description}" />`,
    `<meta name="twitter:image" content="${image}" />`,
    `<meta name="twitter:image:alt" content="${imageAlt}" />`,
    ...data,
  ].join('\n    ');
}

function homeTags(origin: string): string {
  const [home] = pageMetas();

  if (!home) throw new Error('the home page has no words');

  return metaTags(origin, home);
}

// The built page for one path: a page with words of its own gets its own tags in place of the home page's.
function pageFor(origin: string, path: string, built: string): string {
  const own = pageMetas().find((page) => page.path === path);

  return own
    ? built.replace(homeTags(origin), metaTags(origin, own))
    : built;
}

// The same tags in the app's own page (index.html), which the bot's server sends for the homepage, and one
// copy of that page per other page with words of its own, which the server sends for that page's address.
export function siteMeta(domain: string): Plugin {
  const origin: string = `https://${domain}`;

  return {
    name: 'nnz:site-meta',
    transformIndexHtml: (html: string): string => html.replace(metaMarker, homeTags(origin)),
    generateBundle: {
      order: 'post',
      handler(_options, bundle): void {
        const page = bundle['index.html'];

        if (page?.type !== 'asset') throw new Error('index.html is missing from the bundle');

        for (const { path } of pageMetas().filter((meta) => meta.path !== '')) {
          this.emitFile({
            type: 'asset',
            fileName: `${path}.html`,
            source: pageFor(origin, path, String(page.source)),
          });
        }
      },
    },
  };
}

// The pages a search engine should list: the ones with words of their own.
function sitemap(origin: string): string {
  const pages: string[] = pageMetas().map((page) => `  <url><loc>${origin}/${page.path}</loc></url>`);

  return [
    '<?xml version="1.0" encoding="UTF-8"?>',
    '<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">',
    ...pages,
    '</urlset>',
    '',
  ].join('\n');
}

// What static hosting needs next to the page: the page under its two names (index.html for the root,
// 404.html for a deep link, which the host serves for any unknown path), one copy per real page path (the
// host answers a deep link with status 404 unless a file of that name exists, and a real page must say
// 200), the custom domain, no Jekyll and the crawler file.
export function siteFiles(domain: string, pagePaths: readonly string[]): Plugin {
  const origin: string = `https://${domain}`;

  return {
    name: 'nnz:site-files',
    transformIndexHtml: (html: string): string => html.replace(metaMarker, homeTags(origin)),
    // After Vite's own HTML step, which is the one that adds the page to the bundle.
    generateBundle: {
      order: 'post',
      handler(_options, bundle): void {
        const page = bundle['site.html'];

        if (page?.type !== 'asset') throw new Error('site.html is missing from the site bundle');

        const built: string = typeof page.source === 'string'
          ? page.source
          : new TextDecoder().decode(page.source);

        delete bundle['site.html'];
        this.emitFile({ type: 'asset', fileName: 'index.html', source: built });
        this.emitFile({ type: 'asset', fileName: '404.html', source: built });

        for (const path of pagePaths) {
          this.emitFile({ type: 'asset', fileName: `${path}.html`, source: pageFor(origin, path, built) });
        }

        this.emitFile({ type: 'asset', fileName: 'CNAME', source: `${domain}\n` });
        this.emitFile({ type: 'asset', fileName: '.nojekyll', source: '' });
        this.emitFile({ type: 'asset', fileName: 'sitemap.xml', source: sitemap(origin) });
        this.emitFile({
          type: 'asset',
          fileName: 'robots.txt',
          source: `User-agent: *\nAllow: /\n\nSitemap: ${origin}/sitemap.xml\n`,
        });
      },
    },
  };
}
