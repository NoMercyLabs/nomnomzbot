# R1 result (non-C# part, first pass)

Checked 2026-11-28 against master f276d3a39.

| Surface | Fact | How counted |
|---|---|---|
| Dashboard typed client | 126 `.ts` files in `dashboard/src/api/` | `ls dashboard/src/api/*.ts \| wc -l` |
| Dashboard schema | 796 path keys in `schema.d.ts` (REST list has 996 routes, OpenAPI 982 operations) | `grep -cE '^    "/'` |
| Stream Deck | 2 plugins (music, obs), 23 actions each | `node` over both `manifest.json` `Actions` arrays |
| Code editor | `dashboard/package.json` has no Monaco, CodeMirror, Prism or highlight dependency. `CodeEditor.vue` talks through `useEditorBridge`. | grep of package.json (0 hits); import block of `CodeEditor.vue:20-33` |

## Settles the R0 open claim
The code editor is not Monaco and not a dashboard-owned CodeMirror. It is a bridge component (`useEditorBridge`).
Which engine sits behind the bridge is not yet traced. Trace it in R1b.

## Still open for R1b
- Per-file list of dashboard client calls and hub subscriptions (126 files, not yet parsed).
- 796 schema paths against 982 OpenAPI operations: the difference needs a script, since one path holds several verbs.
- Generic Stream Deck key, and how the 46 actions map to capabilities (`StreamDeckActions.cs`, `streamDeckActions.ts`).
- Overlay SDK served script compared with generated types (run in a browser engine).
- Script SDK compared with `SdkRuntimeSurface` types.
