# R1b: what sits behind `useEditorBridge`

Checked 2026-11-28. Sources: `dashboard/src/composables/useEditorBridge.ts` (378 lines), `dashboard/src/api/codeScripts.ts`.

- `useEditorBridge` is the host side of a server-served editor page (`/editor/index.html`, owned by the server's `editor.js`, `useEditorBridge.ts:12-15`). It is a postMessage bridge (origin-checked, `:120-122`, `:339-340`): the page sends requests and the host answers each with one reply. It is a port of the Compose host protocol.
- Users of the bridge: `api/codeScripts.ts`, `api/widgetCode.ts`, `components/layout/CodeEditor.vue`, three admin payload editors (content, script, widget).
- The editor gets its script SDK typings from `GET /api/v{version}/sdk/types.d.ts` (`codeScripts.ts:381-382`). That is the generated surface (`SdkRuntimeSurface`, `ActionParamsTypeWriter`) from R1c.
- Consequence for R4: the editor autocomplete is exactly as complete as that generated file. The R0 claim stands: kinds without a provider (Text, Number, Boolean, Enum, ResourceId, KeyValueMap) and non-enum kinds typed as `string` give no choices. Fixing the generator fixes the editor, with no dashboard change.
- Checked: `Assets/editor/editor.js` (90841 bytes) has 2 `addExtraLib` calls, 1 `setCompilerOptions`, and no `registerCompletionItemProvider`. So all completion comes from TypeScript typings fed to Monaco. There is no custom provider for dropdown values (reward names, scene names, command names). A typed literal union in the generated types is the only way to offer choices.
