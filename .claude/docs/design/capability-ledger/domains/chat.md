# Domain: chat (R2, R4 draft)

Built 2026-11-28 from `R2-rest-ledger.md` (`## chat` 340-355, `chat_filters`, `chat_identity`, `chat_polls`, `chat_triggers`), `R9-slice-list.md` (chat send has four implementations) and Grep reads this turn. Status: DRAFT. States: S same, D differs, M missing, ? not checked.

REST: `chat` 12 routes, `chat_filters` 6, `chat_identity` 2, `chat_polls` 4, `chat_triggers` 4 (4 listed in the ledger) = 28 routes. Pipeline actions in `Chat/PipelineActions/`: `send_message`, `send_reply`, `send_whisper`, `announce` (4), plus `delete_message` (in `Moderation/PipelineActions/`). Script grants: `chat.send`, `chat.reply` (both tier `tos`, side effect; `ScriptCapabilityBroker.cs:46-47`). Automation REST: `POST automation/v1/chat` (send, reply, whisper) from R5. Deck: no prefix for these.

## Rows

| id | kind | REST (key) | Pipe | Auto | Script | Deck |
|---|---|---|---|---|---|---|
| chat.send | do | S `POST chat/messages` (chat:send) | D `send_message` | D `POST automation/v1/chat` | D `chat.send` | M |
| chat.reply | do | D (`ReplyToMessageId` on send) | D `send_reply` | D (same route) | D `chat.reply` | M |
| chat.whisper | do | M | S `send_whisper` | D (same route) | M | M |
| chat.announce | do | S `POST chat/announce` (chat:announce) | S `announce` | M | M | M |
| chat.message.delete | do | S `DELETE chat/messages/{id}` (moderation:delete_message) | S `delete_message` | M | M | M |
| chat.messages.list | get | S `GET chat/messages` (chat:read) | M | M | M | M |
| chat.messages.search | get | S `GET chat/search` | M | M | M | M |
| chat.message.thread | get | S `GET .../thread` | M | M | M | M |
| chat.user_messages.list | get | S `GET chat/users/{id}/messages` | M | M | M | M |
| chat.emotes.list | get | S `GET chat/emotes` | M | M | M | M |
| chat.safety_status.get | get | S `GET chat/safety-status` (moderation:read) | M | M | M | M |
| chat.settings.get | get | S `GET chat/settings` (moderation:chat:settings:read) | M | M | M | M |
| chat.settings.set | do | D `PATCH` and `PUT` (two routes, one key `...settings:write`) | M | M | M | M |
| chat.identity.get / set_color | get / do | S 2 routes (both key `chat:read`) | M | M | M | M |
| chat.poll.list / get / open / close | get / do | S 4 routes (chatpolls:read, write) | M | M | M | M |
| chat.filter.list / get / create / update / delete / test | get / do | S 6 routes (moderation:filter:read, write) | M | M | M | M |
| chat.trigger.list / create / (get, update, delete not read) | get / do | S routes (chattriggers:read, write) | M | M | M | M |

## Findings
1. **`chat.send` is four implementations** (R5): 9 of 10 points differ. Option C needs one owner method and thin adapters. Highest-value row of this domain.
2. **`chat.settings.set` has two REST routes**, `PATCH` and `PUT`, one key. Same capability twice. R7: pick one id (partial update), keep the other as an HTTP detail only if the contract guard allows.
3. **`chat.identity.set_color` is a write under the read key** `chat:read` (`chat_identity.set_color`). Key too weak for the verb. R6 item.
4. **Reads are REST only.** 9 chat reads (messages, search, thread, user messages, emotes, safety status, settings, identity) have M on pipeline, script and automation. A script that wants "the last 10 messages of this user" cannot get it. High for the plan's goal.
5. **Settings, polls, filters and triggers have no pipeline action**: a pipeline cannot open a chat poll, turn on slow mode or add a filter. Severity: high for "every feature on every surface". (Whether a `poll` or `slow` action exists under another name: Grep for `poll|prediction|slow_mode|emote_only|followers_only` in `ActionType` returned only `delete_message`, so not found.)
6. **Whisper**: pipeline and automation only; no REST. Script reaches it through `actions.invoke:send_whisper` (no direct member; `R9-slice-list.md` D10). Low.

**Script column rule (applied 2026-11-28):** wherever this file shows a pipeline action (`send_message`, `send_reply`, `send_whisper`, `announce`, `delete_message`), read the script cell as `S via actions.invoke:<type>`, in addition to the direct `chat.send` and `chat.reply` members. Chat reads (finding 4) have no action, so their script cell stays `M`.
7. **Permission keys are spread over 4 prefixes** for one area: `chat:*`, `moderation:*` (delete, settings, safety, filter), `chatpolls:*`, `chattriggers:*`. R7 tree decision: which of these live under `chat.`.

## Not read
Owner service method lists (`IChatProvider`, `IChatSettingsService`?, filter and poll services), the remaining chat_triggers rows (lines 390-392), events (message received, deleted, poll opened or closed) and their delivery to script, overlay and webhook, chat built-ins, option sources for filter types and emote lists.
