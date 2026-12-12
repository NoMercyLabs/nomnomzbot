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

// Decides from measured container resources whether one more job of a kind fits now.
//   node scripts/admit.mjs                      -> JSON report, exit 0
//   node scripts/admit.mjs --kind server        -> exit 0 ADMIT, exit 3 WAIT
//   node scripts/admit.mjs --kind server --wait 1800   -> blocks until ADMIT or the deadline (exit 3)
// Kinds: read (agent that only reads), dashboard (vitest / vue-tsc / vite build), server (dotnet build or test).

import { readFileSync, readdirSync } from 'node:fs';

const GB = 1024 ** 3;
const COST_GB = { read: 0.3, dashboard: 5, server: 6 };
const RESERVE_GB = 2;
const MAX_CPU_SOME_AVG10 = 60;
const MAX_MEM_SOME_AVG10 = 5;
const HEAVY = [
  { kind: 'server', match: /dotnet .*(build|test|msbuild|VBCSCompiler|testhost)/i },
  { kind: 'server', match: /VBCSCompiler|testhost\.dll/ },
  { kind: 'dashboard', match: /vitest|vue-tsc|vite\.js build|playwright/ },
];

const cg = (name) => readFileSync(`/sys/fs/cgroup/${name}`, 'utf8');
const avg10 = (text) => Number(text.match(/^some avg10=([\d.]+)/m)?.[1] ?? 0);

function heavyRuns() {
  const runs = [];
  for (const pid of readdirSync('/proc').filter((n) => /^\d+$/.test(n))) {
    let cmd;
    try {
      cmd = readFileSync(`/proc/${pid}/cmdline`, 'utf8').replaceAll('\0', ' ');
    } catch {
      continue;
    }
    if (cmd.includes('grimoira')) continue;
    const hit = HEAVY.find((h) => h.match.test(cmd));
    if (hit) runs.push({ pid: Number(pid), kind: hit.kind });
  }
  return runs;
}

function measure() {
  const maxRaw = cg('memory.max').trim();
  const limit = maxRaw === 'max' ? Number(readFileSync('/proc/meminfo', 'utf8').match(/MemTotal:\s+(\d+)/)[1]) * 1024 : Number(maxRaw);
  const anon = Number(cg('memory.stat').match(/^anon (\d+)/m)[1]);
  const freeGb = (limit - anon) / GB - RESERVE_GB;
  const cpu = avg10(cg('cpu.pressure'));
  const mem = avg10(cg('memory.pressure'));
  const runs = heavyRuns();
  const fits = (kind) => {
    if (mem > MAX_MEM_SOME_AVG10) return `memory pressure ${mem}`;
    if (kind !== 'read' && cpu > MAX_CPU_SOME_AVG10) return `cpu pressure ${cpu}`;
    if (freeGb < COST_GB[kind]) return `free ${freeGb.toFixed(1)} GB < ${COST_GB[kind]} GB`;
    return null;
  };
  const verdict = Object.fromEntries(Object.keys(COST_GB).map((k) => [k, fits(k) ?? 'ADMIT']));
  return { limitGb: +(limit / GB).toFixed(1), usedGb: +(anon / GB).toFixed(1), freeGb: +freeGb.toFixed(1), cpuSomeAvg10: cpu, memSomeAvg10: mem, heavyRuns: runs, verdict };
}

const args = process.argv.slice(2);
const kind = args.includes('--kind') ? args[args.indexOf('--kind') + 1] : null;
const wait = args.includes('--wait') ? Number(args[args.indexOf('--wait') + 1]) : 0;

if (!kind) {
  console.log(JSON.stringify(measure(), null, 1));
  process.exit(0);
}
if (!(kind in COST_GB)) {
  console.error(`unknown kind ${kind}; use ${Object.keys(COST_GB).join(', ')}`);
  process.exit(2);
}

const deadline = Date.now() + wait * 1000;
for (;;) {
  const m = measure();
  if (m.verdict[kind] === 'ADMIT') {
    console.log(`ADMIT ${kind} (free ${m.freeGb} GB, cpu ${m.cpuSomeAvg10}, heavy ${m.heavyRuns.length})`);
    process.exit(0);
  }
  if (Date.now() >= deadline) {
    console.log(`WAIT ${kind}: ${m.verdict[kind]}`);
    process.exit(3);
  }
  await new Promise((r) => setTimeout(r, 20000));
}
