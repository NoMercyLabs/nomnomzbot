# Domain: quote (R2, R4 draft)

Built 2026-11-28 from the R1 dump and file reads of the working checkout. Status: DRAFT, same row format as `reward.md`. `?` is never `same`.

Owner: `IQuoteService` (`Application/Quotes/Services/IQuoteService.cs`), 7 methods. REST: `QuotesController` (6 routes, one per controller call).

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| quote.add | do | AddAsync | quotes:write | S `POST quotes` | M | M | M | S `!quote add` | M | S dialog |
| quote.get | get | GetAsync | quotes:read | S `GET quotes/{number}` | M | M | M | ? | M | ? |
| quote.random | get | GetRandomAsync | quotes:read | S `GET quotes/random` | M | D `post_quote` (posts, does not return) | M | S `!quote` | M | ? |
| quote.list | get | ListAsync | quotes:read | S `GET quotes` | M | M | M | M | M | S list view |
| quote.list_by_user | get | ListByUserAsync | none (internal) | M | M | M | M | M | M | M |
| quote.edit | do | EditAsync | quotes:write | S `PUT quotes/{number}` | M | M | M | S `!quote edit` | M | S dialog |
| quote.delete | do | DeleteAsync | quotes:delete | S `DELETE quotes/{number}` | M | M | M | S `!quote del` | M | S row action |

Cell evidence:
- REST keys: R1 dump `rest.json`, routes under `quotes`. Controller calls: `QuotesController.cs:59,79,92,108,136,152`.
- Chat: `QuoteBuiltin.cs:92-94` (`add`, `edit|update`, `del|delete|remove`). The `!quote` default path posts a quote (line 187 builds the reply). `!quote <number>` and `!quote list` are `?` (not read this pass).
- Pipe: the one action is `post_quote` with a single field `number` (`PostQuoteAction.cs:33`, R1 dump `actions.json`: `post_quote[number]`). The field kind is `Quote` with an option provider (`QuoteOptionProvider.cs:37`), so the dropdown exists in the pipeline editor.
- Script: only grant `actions.invoke:post_quote` (R1 dump `script-grants.json`). That reaches the same one action.
- Auto (Automation API) and Deck: zero hits for `quote` in `AutomationApi/` and `DevPlatform/`. Positive control (Grep tool, redone after the first control was found invalid): `music_|obs_` hits in `AutomationApi/AutomationCommandService.cs:725,734,741` and `StreamDeckActions.cs:20`; `quote` has 0 hits in `AutomationApi/`. Deck reach is that allowlist (`music_`, `obs_` only), so `post_quote` is not on the deck. The `DevPlatform` zero for `quote` has no valid control yet.
- UI: `dashboard/src/views/dashboard/quotes/` (`QuotesView.vue`, `QuoteRow.vue`, `QuoteDialog.vue`, `quoteForm.ts`) and route `dashboardQuotesRoute` (`router/dashboard.ts:58,99`). Per-row `get` and `random` in the UI: `?`.

## Events
- One domain event: `quotes.quote.added` (R1 dump `events.json`). No edited or deleted event. Missing: `quote.edited`, `quote.deleted`. Severity: medium (plan: every state change is an event).
- Webhook, hub, script and overlay delivery of `quotes.quote.added`: `?`.

## Differences (R5 first pass)
1. **Pipeline has 1 of 7, and it only posts.** `post_quote` cannot list, add, edit, delete or return a quote to a later step. Severity: high.
2. **Script has 0 direct rows.** It can only invoke `post_quote`. A script cannot read or write the quote list. Severity: high.
3. **Automation API and Stream Deck: 0 of 7.** Severity: high for "every user surface".
4. **`ListByUserAsync` has no REST route.** It feeds the viewer profile (`ViewerProfileService.cs:126`) and the template helper (`ViewerData.cs:175`). It is a getter without a user surface. Needs a decision: expose as `GET quotes?user=` (extend `ListAsync` with a filter) or keep internal with reason "internal read model".
5. **Missing events** for edit and delete (see Events).
6. **IAM vocabulary split.** REST uses `quotes:read|write|delete`. Chat uses `WriteCapability` and `DeleteCapability` (`QuoteBuiltin.cs:277,337`). Script uses `actions.invoke:post_quote`. Joining them by capability id is R6.
7. **Template helpers.** `QuoteTemplateHelpers.cs` and `QuoteReader.cs` read quotes for message templates. They are a surface not in the 8 columns. Count and shape: `?`.

## Arguments (first pass)
- `post_quote.number`: has an option provider (dropdown), which is better than most. It is typed as `string` in the generated script typings (`ActionParamsTypeWriter`), so the editor offers no choices.
- Add and edit arguments (text, attribution, game): REST DTO is the list. Pipeline and script: missing. Per-argument rows: not done.
