# R5 trace: chat.send (first full ten-point trace)

Built 2026-11-28 from source reads this turn. Four surfaces send a chat message. Every proof below is a file read; no test was run. A point with no read is `?`.

Entries traced:
- REST `POST channels/{channelId}/chat/messages`: `ChatController.cs:455-506` (`[RequireAction("chat:send")]`).
- Automation REST `POST automation/v1/chat`: `AutomationDataController.cs:167-178` into `AutomationCommandService.SendChatAsync` (`:335-375`).
- Pipeline action `send_message`: `Chat/PipelineActions/SendMessageAction.cs`.
- Script grants `chat.send` and `chat.reply`: `CustomCode/ScriptHostBridge.cs:208-209`, `:492-538`.

## Result: the four entries are NOT the same on 9 of 10 points

| # | Point | REST | Automation | Pipeline | Script |
|---|---|---|---|---|---|
| 1 | Service method that runs | `IChatProvider.SendMessageAsync` (bot) or `_operatorSender.SendAsUserAsync` (operator) | `_chat.SendMessageAsync`, `SendReplyAsync`, or `_whispers.SendWhisperAsync` | `IReplyDispatcher.DispatchAsync`, or `IChatProvider.SendMessageAsBroadcasterAsync` | `chatProvider.SendMessageAsync` / `SendReplyAsync` |
| 2 | Inputs | `Message`, `SenderIdentity` (`you` default, `bot`), `ReplyToMessageId` | `Text`, `ReplyToMessageId`, `WhisperToTwitchUserId` | `message`, `sender` (`bot` default, `broadcaster`), `reply_target`, `reply_html` | one string; `chat.reply` uses the triggering message |
| 3 | Validation | trim, non-empty, max 500 chars | non-blank only, no length check read | non-empty; cut by `PipelineChatLine.Cut` | non-empty only (`ValidateMessage`), no length check read |
| 4 | Templates | none | none | resolved (`ResolvesOwnTemplates`) | none |
| 5 | Permission | key `chat:send` | token scope `chat` | none read at action level | grant `chat.send` |
| 6 | Caller identity | default: the signed-in operator's own account; `bot` option | always the bot | default bot; `broadcaster` option | always the bot |
| 7 | Output | `{data:true}` | `Result` | `ActionResult` with the sent line | void; failure only in `last.error` |
| 8 | Errors | 400 for input, 503 for send failure, Helix mapping for operator | `FORBIDDEN`, validation, `SERVICE_UNAVAILABLE` | text "send_message could not be delivered" | `UpstreamFailed` in `last.error` |
| 9 | Side effects | none beyond send | none beyond send | sets `ctx.RepliedToChat` | none read |
| 10 | Limits | none read | per-minute limit `ChatPerMinute` | none read | none read here |

Point 1 is the severe one. The plan says a second implementation is a defect. Here:
- Three paths call `IChatProvider.SendMessageAsync` directly. The pipeline goes through `IReplyDispatcher`, which also handles overlay text and reply targets. A script or REST send never reaches the overlay target.
- There is no single `chat.send` owner method that all four call.

## Differences, with severity
1. **Permission keys differ in kind.** REST `chat:send` (IAM key), automation scope `chat`, script grant `chat.send`. No join exists. High. R6 join table covers this.
2. **Rate limit only on automation.** REST has none read; a script has none read. A token holder is limited to `ChatPerMinute`; the dashboard and scripts are not. Medium. `?` until each path is read for a limiter further down (`IChatProvider` may limit inside).
3. **Length rule only on REST** (500). Pipeline cuts by its own rule. Script and automation: no check read. Medium. Twitch enforces 500, so the failure shows late and differently.
4. **Sender identity differs.** REST defaults to the operator, every other surface to the bot. Pipeline alone can send as the broadcaster. High for "one action is the same": the same words give different speakers.
5. **Whisper and threaded reply sit only in automation and script.** REST takes `ReplyToMessageId` too (operator path). Pipeline has `reply_target` (overlay or chat), no thread reply. Low to medium.
6. **Result shapes differ on all 4.** Medium.
7. **Template handling exists only in the pipeline.** Expected, since a pipeline holds variables. Record as `not possible` on REST (no variable context), with a reason.

## Proof state
- "same" cells for chat.send: 0 of 10 points on 4 surfaces. Point 1 matches only partly (3 of 4 reach `IChatProvider.SendMessageAsync`).
- Not read: the `IChatProvider` implementation limits, `IOperatorChatSender`, `IReplyDispatcher` internals, the Stream Deck path, overlay and webhook surfaces, the chat command path.

## What this means for option C
A capability `chat.send` needs one owner method with one input record (message, sender, reply-to, target), one permission key, one limiter and one result shape. All four entries become thin adapters. This trace supports the design question for Stoney: today the surfaces are four separate implementations of one idea.
