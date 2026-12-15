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

// Counts hand-rolled markup per screen (dashboard/src/views/**/*.vue) where a shared
// component exists under dashboard/src/components/ui or components/layout.
// The shared list is derived from those two folders. Always exits 0.
// Usage: node scripts/component-inventory.mjs [--json]

import { existsSync, readFileSync, readdirSync, statSync } from 'node:fs';
import { dirname, join, relative, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const components = join(root, 'dashboard', 'src', 'components');
const views = join(root, 'dashboard', 'src', 'views');
const asJson = process.argv.includes('--json');

function walk(dir) {
  if (!existsSync(dir)) return [];
  return readdirSync(dir).flatMap((name) => {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) return name === 'node_modules' ? [] : walk(path);
    return name.endsWith('.vue') ? [path] : [];
  });
}

// Shared names: each folder under ui (shadcn) and each .vue file under layout.
const uiShared = existsSync(join(components, 'ui'))
  ? readdirSync(join(components, 'ui')).filter((n) => statSync(join(components, 'ui', n)).isDirectory())
  : [];
const layoutShared = existsSync(join(components, 'layout'))
  ? readdirSync(join(components, 'layout'))
      .filter((n) => n.endsWith('.vue'))
      .map((n) => n.replace(/\.vue$/, ''))
  : [];
const shared = new Set([...uiShared, ...layoutShared.map((n) => n.toLowerCase())]);

// Each pattern counts only when a shared component of that name exists.
const PATTERNS = [
  { name: 'button', shared: 'button', regex: /<button\b/g },
  { name: 'input', shared: 'input', regex: /<input\b/g },
  { name: 'select', shared: 'select', regex: /<select\b/g },
  { name: 'textarea', shared: 'textarea', regex: /<textarea\b/g },
  { name: 'table', shared: 'table', regex: /<table\b/g },
  { name: 'dialog', shared: 'dialog', regex: /<dialog\b/g },
  { name: 'card-class', shared: 'card', regex: /\bclass="[^"]*\b(?:card|[a-z-]+-card)\b[^"]*"/g },
  { name: 'badge-class', shared: 'badge', regex: /\bclass="[^"]*\b(?:badge|[a-z-]+-badge)\b[^"]*"/g },
].filter((p) => shared.has(p.shared));

const rows = walk(views)
  .map((path) => {
    const text = readFileSync(path, 'utf8');
    const counts = Object.fromEntries(PATTERNS.map((p) => [p.name, (text.match(p.regex) ?? []).length]));
    const total = Object.values(counts).reduce((sum, n) => sum + n, 0);
    return { view: relative(root, path).split(sep).join('/'), total, counts };
  })
  .sort((a, b) => b.total - a.total || a.view.localeCompare(b.view));

const grandTotal = rows.reduce((sum, r) => sum + r.total, 0);

if (asJson) {
  console.log(JSON.stringify({ shared: [...shared].sort(), views: rows, total: grandTotal }, null, 2));
} else {
  console.log(`Shared components: ${shared.size} (ui ${uiShared.length}, layout ${layoutShared.length})`);
  console.log(`Patterns checked: ${PATTERNS.map((p) => p.name).join(', ')}`);
  for (const r of rows.filter((x) => x.total > 0)) {
    const detail = Object.entries(r.counts)
      .filter(([, n]) => n > 0)
      .map(([k, n]) => `${k}=${n}`)
      .join(' ');
    console.log(`${String(r.total).padStart(4)}  ${r.view}  ${detail}`);
  }
  console.log(`TOTAL ${grandTotal} hand-rolled parts in ${rows.filter((r) => r.total > 0).length} of ${rows.length} views`);
}
process.exit(0);
