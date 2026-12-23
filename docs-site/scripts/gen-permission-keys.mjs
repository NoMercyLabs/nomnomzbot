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

// Writes the "Permission keys" page: every channel permission with its key, meaning and starting role.
// The keys and roles come from the bot's catalogue, the words from the dashboard, so the page cannot drift.
//
//   node scripts/gen-permission-keys.mjs           writes the page
//   node scripts/gen-permission-keys.mjs --check   fails when the page is out of date
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const ROOT = join(import.meta.dirname, '../..');
const SERVER = join(ROOT, 'server/src');
const CATALOGUE = 'NomNomzBot.Infrastructure/Content/Identity/ActionDefinitionSeeder.cs';
const WORDS = join(ROOT, 'dashboard/src/views/dashboard/settings/permissions/i18n/en.json');
const PAGE = join(import.meta.dirname, '../src/content/reference/en/settings/permission-keys.mdx');
const CONSTANT_FILES = {
	BotManagerBundle: 'NomNomzBot.Domain/Identity/BotManagerBundle.cs',
	ChatDecorationCapabilities: 'NomNomzBot.Application/Chat/Decoration/ChatDecorationCapabilities.cs',
	ViewerTemplateCapabilities: 'NomNomzBot.Application/Rewards/Services/ViewerTemplateCapabilities.cs',
};
const ROLES = {
	Everyone: 'Everyone',
	Subscriber: 'Twitch subscriber',
	Vip: 'VIP',
	Mod: 'Moderator',
	LeadModerator: 'Lead moderator',
	Editor: 'Editor',
	Broadcaster: 'Broadcaster',
};
const COMMENT_LINE = /^\s*\/\/.*$/gm;
const ENTRY = /^ {8}(?:M|MFloor|C)\(([\s\S]*?)\);$|^ {12}new\(([\s\S]*?)\n {12}\)$/gm;
const STRING = /"(?:[^"\\]|\\.)*"/g;
const KEY_TOKEN = /^("[^"]*"|[\w.]+)/;
const ROLE_NAME = /\b(Everyone|Subscriber|Vip|Mod|LeadModerator|Editor|Broadcaster)\b/;
const NOT_GRANTABLE = /grant: false|,\s*false\s*(?:,|$)/;
const KEY_SEPARATORS = /[^a-z0-9]+/gi;

const readText = path => readFileSync(path, 'utf8').replaceAll('\r\n', '\n');

function resolveKey(token, catalogue) {
	if (token.startsWith('"')) return token.slice(1, -1);
	const [owner, name] = token.includes('.') ? token.split('.') : [null, token];
	const source = owner ? readText(join(SERVER, CONSTANT_FILES[owner])) : catalogue;
	const found = source.match(new RegExp(`const string ${name} = "([^"]+)"`));
	if (!found) throw new Error(`No value found for the key ${token}`);
	return found[1];
}

/** Every channel permission with its key, area, meaning, starting role, and whether a permit may give it. */
export function readPermissionKeys() {
	const words = JSON.parse(readText(WORDS)).dashboard.settings.permissions;
	const catalogue = readText(join(SERVER, CATALOGUE));
	const body = catalogue.slice(catalogue.indexOf('List<ActionSeed> Build()')).replace(COMMENT_LINE, '');
	return [...body.matchAll(ENTRY)].map(([, call, record]) => {
		const args = (call ?? record).trim();
		const token = args.match(KEY_TOKEN)[1];
		const key = resolveKey(token, catalogue);
		const settings = args.slice(token.length).replace(STRING, '');
		const [area] = key.split(':');
		const wordKey = key.replace(KEY_SEPARATORS, '_');
		const entry = {
			key,
			area: words.area[area] ?? words.area[area.replace('-', '')],
			about: words.about[wordKey],
			role: ROLES[settings.match(ROLE_NAME)?.[1] ?? 'Everyone'],
			grantable: !NOT_GRANTABLE.test(settings),
		};
		if (!entry.area || !entry.about) throw new Error(`The dashboard has no words for ${key}`);
		return entry;
	});
}

const byText = pick => (left, right) => pick(left).localeCompare(pick(right), 'en');

function sections(entries, heading) {
	const areas = Map.groupBy(entries, entry => entry.area);
	return [...areas].sort(byText(([area]) => area)).map(([area, rows]) => [
		`${heading} ${area}`,
		'',
		'| Key | What it lets someone do | Who has it at the start |',
		'| --- | --- | --- |',
		...rows.sort(byText(row => row.key)).map(row => `| \`${row.key}\` | ${row.about} | ${row.role} |`),
		'',
	].join('\n')).join('\n');
}

export function renderPage(entries) {
	const open = entries.filter(entry => entry.grantable);
	const closed = entries.filter(entry => !entry.grantable);
	return `---
title: Permission keys
description: Every permission key you can use with !permit, what each one lets someone do, and which role has it at the start.
---

{/* Written by scripts/gen-permission-keys.mjs. Run that script instead of editing this page. */}

This is the full list of permission keys: ${entries.length} in total.
You can give ${open.length} of them to one person with \`!permit\`.
The other ${closed.length} are [at the end](#keys-you-cannot-give-with-permit), because the bot does not let you hand them out.

To give one, type the person's name, the key and the number of minutes:

\`\`\`text
!permit @viewername chat:link:preview 30
\`\`\`

Type the key exactly as it is here, in small letters.
Leave the minutes out and the permit never ends.
[Permits](/reference/settings/permits) explains who may give one and how to take it back.

Each table also shows the role that has the permission at the start.
That role and every role above it can already do it, so those people need no permit.
You can change the role for most of them on the [Permissions](/reference/settings/permissions) page.

${sections(open, '##')}
## Keys you cannot give with !permit

The bot refuses a permit for these ${closed.length} keys.
A person needs the role in the last column to use one.

${sections(closed, '###')}
## Related pages

- [Permits](/reference/settings/permits)
- [Permissions](/reference/settings/permissions)
- [Built-in commands](/reference/commands/built-in-commands)
`;
}

if (process.argv[1] === import.meta.filename) {
	const entries = readPermissionKeys();
	const page = renderPage(entries);
	if (!process.argv.includes('--check')) writeFileSync(PAGE, page);
	else if (readText(PAGE) !== page) {
		console.error('permission-keys.mdx is out of date. Run: node scripts/gen-permission-keys.mjs');
		process.exit(1);
	}
	console.log(`${entries.length} permission keys, ${entries.filter(entry => entry.grantable).length} for !permit`);
}
