# R1 result (C# part): raw surface lists

Built 2026-11-28. Code: `server/tests/NomNomzBot.Api.Tests/Capability/` (commit 4678cec3b, merged in 966fc80cc).
Regenerate the full dump:
`NNZ_CAPABILITY_RAW_DIR=<folder outside the repo> dotnet test server/tests/NomNomzBot.Api.Tests --filter "FullyQualifiedName~CapabilityRawExtractTests"`
Without the variable the tests return early.
Checked by Arc: second run gave 12 of 12 passed and a byte-identical dump (`diff -rq` empty).
Only `counts.json` and `rest-vs-openapi.json` are kept here (`raw/`). The rest is 1.7 MB and regenerable.

| List | Count | Second method | Result |
|---|---|---|---|
| rest | 996 | controller reflection, 996 | agree |
| hubs | 75 | 4 hubs and 4 client interfaces, 75 | agree |
| events | 257 | IDomainEvent scan, 257 | agree |
| actions | 126 | 127 | differs: `CapturingCommandAction` is not registered on purpose |
| conditions and triggers | 93 | 93 | agree (3 conditions, 57 trigger-named types, 33 engine callers) |
| option providers | 53 kinds, 47 providers | enum size minus served kinds | agree |
| helpers | 912 | 912 | agree |
| builtin commands | 42 | 42 | agree |
| script grants | 153 | 153 | agree (27 fixed, 126 `actions.invoke:<type>`) |
| webhooks and EventSub | 175 | 174 | differs: `channel.raid.outgoing` has a startup entry but no translator |

## Findings for R4 and later
- REST has 996 routes. OpenAPI has 982 operations. 14 routes are in REST only, 0 in OpenAPI only.
  Missing from OpenAPI: `/api/v1/public/read-aloud` (GET, POST), the playlist m3u8 route, `/api/v{}/overlay/images`, and the `/overlay*`, `/obs-bridge`, `/voice-listener` routes.
- Option providers: 6 kinds have no provider (Text, Number, Boolean, Enum, ResourceId, KeyValueMap). The first three plus Enum need none by nature. ResourceId and KeyValueMap need a closer look in R6a.
- Script grants: 3 keys have no bridge handler: `vars.read`, `vars.write`, `args.get`. Positive control: `chat.send` maps to `SendChat`.
- R0 open claim settled: `EventSubSubscriptionRegistry` does not exist. Search: type names containing "SubscriptionRegistry" in the 4 product assemblies, 0 hits. Positive control: "TranslatorRegistry" finds `IEventSubTranslatorRegistry`.
  Real sources: `BotLifecycleService` startup arrays (75 types) and the translators (74).
- There is no trigger registry. `PipelineTrigger.Kind` is a free string. This is a gap for dropdowns.
- Not extractable from the model: built-in command aliases and arguments, template helper arguments (beyond `LazyArguments`), action field defaults.
- `ActionSurfaceParityTests` is still not built (R9).

## Not done in R1 yet
Dashboard typed-client calls and hub subscriptions, Stream Deck manifests, overlay SDK script, script SDK types, the code editor check (CodeMirror 6 or Monaco).
