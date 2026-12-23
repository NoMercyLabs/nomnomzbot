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

import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import test from 'node:test';

import { readPermissionKeys, renderPage } from './gen-permission-keys.mjs';

const root = join(import.meta.dirname, '../..');
const read = path => readFileSync(join(root, path), 'utf8').replaceAll('\r\n', '\n');
const entries = readPermissionKeys();

test('the page is up to date with the bot', () => {
	assert.equal(read('docs-site/src/content/reference/en/settings/permission-keys.mdx'), renderPage(entries));
});

test('every permission the dashboard explains is on the page', () => {
	const words = JSON.parse(read('dashboard/src/views/dashboard/settings/permissions/i18n/en.json'));
	const explained = Object.keys(words.dashboard.settings.permissions.about).sort();
	const listed = entries.map(entry => entry.key.replace(/[^a-z0-9]+/gi, '_')).sort();
	assert.deepEqual(listed, explained);
});

test('a key the bot refuses to hand out is marked as such', () => {
	const grantable = Object.fromEntries(entries.map(entry => [entry.key, entry.grantable]));
	assert.equal(grantable['roles:manage'], false);
	assert.equal(grantable['chat:link:preview'], true);
	assert.equal(grantable['permit:issue'], true);
});
