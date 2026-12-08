# Vendored Vue SFC compiler + runtime

These files back the Vue widget path. The first two power `JintVueSfcCompiler` (server-side Vue
Single-File-Component compilation inside Jint, no Node runtime) — both embedded resources (see
`NomNomzBot.Infrastructure.csproj`) loaded once into each pooled Jint engine at warm-up. The third is the
matching Vue **runtime**, served to the browser (not loaded into Jint).

## `vue-compiler-sfc.js` (vendored, third-party)

A self-contained IIFE bundle of **`@vue/compiler-sfc@3.5.39`** (MIT — © Vue.js contributors), exposing the
whole compiler surface on the global `VueCompilerSFC`. It is filesystem-free and runs inside Jint with only a
5-line `console` shim; no other polyfills.

Regenerate (from a scratch dir with Node + npm) whenever the pinned Vue version changes:

```bash
npm init -y
npm i @vue/compiler-sfc@3.5.39 esbuild@0.28.1
printf "export * from '@vue/compiler-sfc'\n" > entry.js
npx esbuild entry.js \
  --bundle --format=iife --global-name=VueCompilerSFC \
  --platform=browser --target=es2020 --minify \
  --outfile=vue-compiler-sfc.js
```

Produces ~778 kb. Do NOT hand-edit the bundle; only regenerate.

## `compile-sfc.js` (ours, PolyForm Noncommercial 1.0.0)

A thin wrapper (loaded after the bundle) that assembles an SFC into ONE ES module the way `@vue/repl` does —
`compileScript` (→ `rewriteDefault` to the stable binding `__sfc_main__`) + `compileTemplate` (render bound
onto the component) + `compileStyle` (scoped). It exposes `globalThis.__compileSfc(source, filename, id)`
returning a JSON string `{ code, css, errors:[{message,line?,column?}] }`.

Notes:

- The emitted `code` keeps its `vue` imports **bare/external** and still contains TS/JSX syntax
  (`compileScript` does not strip types) — the caller's esbuild stage strips it with the `ts` loader and maps
  the external `vue` to the host `window.Vue`.
- `rewriteDefault` is called with the block's babel parser plugins (`typescript`/`jsx`), or it throws on a
  generic (e.g. `ref<number>`, `setup(__props: any)`) — a subtle but load-bearing detail.

## `vue.runtime.global.prod.js` (vendored, third-party)

The **`vue@3.5.39`** runtime global build (MIT — © Vue.js contributors), ~104 kb, exposing `window.Vue`
(`createApp` + the compiled-render-fn helpers `_toDisplayString`, `openBlock`, `createElementBlock`, …). Its
version **MUST** match `@vue/compiler-sfc` above — the compiler emits render code the runtime executes.

`OverlayVueRuntimeController` serves this at `/overlay/vue.js`; the overlay host injects that script into a
vue widget's sandboxed iframe **before** the widget bundle, so `window.Vue` is defined when the bundle
self-mounts. It is not loaded into Jint.

Regenerate whenever the pinned Vue version changes (from a scratch dir with Node + npm):

```bash
npm i vue@3.5.39
cp node_modules/vue/dist/vue.runtime.global.prod.js .
```

Do NOT hand-edit; only re-copy the dist file.

## `vueuse-core.js` and `vueuse-shared.js` (vendored, third-party)

**`@vueuse/core@15.0.0`** and its `@vueuse/shared` (MIT, see `vueuse-LICENSE.txt`). `VueUseLibrary` puts them next to
the files of a Vue widget that imports `@vueuse/core`, and esbuild takes in only the functions that widget uses.

The editor reads the types from the dashboard's npm package, so the two versions must be the same
(`vueuse-copy.spec.ts` checks it). After an update of `@vueuse/core` in `dashboard/`, run from the repository root:

```bash
cd server/src/NomNomzBot.Infrastructure/Content/Widgets/Vendor
cp ../../../../../../dashboard/node_modules/@vueuse/core/dist/index.js vueuse-core.js
cp ../../../../../../dashboard/node_modules/@vueuse/core/node_modules/@vueuse/shared/dist/index.js vueuse-shared.js
```

Then take the browser speech function out again: its `//#region` block and its name in the export list at the end.
Bot speech is server audio only (`scripts/check-no-speech-synthesis.py`). Change nothing else by hand.
