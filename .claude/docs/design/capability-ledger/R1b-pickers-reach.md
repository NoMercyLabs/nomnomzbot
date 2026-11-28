# R1b: who can use the pickers (dropdown and autocomplete sources)

Checked 2026-11-28. Reads: `find server/src -name "*OptionProvider.cs"` (49 files), Grep of `pipeline-options|PipelineOptions|optionsFor` over `server/src` outside the providers' own folder (1 file), Grep of `pipelines/options` over `server/src` and `dashboard/src` (controller, generated OpenAPI file, `dashboard/src/api/pipelines.ts`, `schema.d.ts`, one preview file), `PipelineOptionsController.cs:31,57`.

## Finding
- 49 option providers exist. They give the channel-data lists behind about 40 field kinds (R1b-pipeline-field-kinds.md): scenes, voices, tracks, quotes, pipelines, commands, events, webhooks, VTS requests and so on.
- One door reaches them: REST `GET api/v{version}/pipelines/options/{kind}` (`PipelineOptionsController.cs:57`). The only caller is the dashboard (`dashboard/src/api/pipelines.ts`).
- No script SDK, overlay SDK, Stream Deck or token surface calls it. No chat or SDK member exposes `options` (Grep hit only the controller).

## Meaning for the plan
- "Every feature gets its arguments, dropdowns and autocomplete" is true only in the dashboard action editor. A code script or overlay that calls `actions.invoke('obs_switch_scene', { scene })` gets no scene list and no check that the scene exists.
- Same gap shape as the permission gap: one surface has the full data, the others have none. The fix belongs in the capability catalogue (option C): each field names its picker kind once, and every surface can ask the catalogue for the options (typed `ctx.options(kind)` in the SDK, plus generated TypeScript types with the literal unions where the set is fixed).
- Permission: the options route needs a key per kind (a scene list needs `obs:scene:read`; a voice list needs none). Whether `PipelineOptionsController` checks a key per kind: not read (`?`).

## Not done
Per-kind key check. The 58 `Text` fields that should be pickers (the list is in R1b-pipeline-field-kinds.md; each needs a source read). Whether the SDK type file is generated from field descriptors (no sign of it in Grep).
