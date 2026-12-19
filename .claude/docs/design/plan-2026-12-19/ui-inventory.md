# UI inventory of NomNomzBot

Date of the checks: 2026-12-19.
Code version: commit 181a66e4c.

This document merges thirteen reports into one: the nine first reports, plus a phone check, a read of the files that were only searched, and two reports on the pictures.
It covers the dashboard, the admin pages, the viewer pages, the public site and the on-stream widgets.
The pipeline editor and the visual editor have their own inventory. They are not judged here.

How to read it:

- Part 1 gives the counts.
- Part 2 gives the root causes. One cause, one entry, one shared fix.
- Part 3 gives what stays special to one page.
- Part 4 gives what is good and must not break.
- Part 5 gives the order of work.

Each entry names its source findings.
The exact line numbers are in the source reports, next to the same finding ID.
Places are file names without the folder. Part 5 gives the folders.

## Part 1. Counts

### Files

- The file lists hold 912 files. 39 belong to the two editors. 873 are in this inventory.
- No file is in two areas.
- Opened and read: 873 of 873. The first pass read about 773. The second pass read the other 100, and read 23 more again.
- One of the 873, AdminRewardPayloadEditor, was read only in part. The limits per area are below.
- Kit: 228 of 228 read.
- Live: 75 of 75 read.
- Build: 78 of 78 read.
- Sound: 90 of 90 read. For large editors, the script was read only in part.
- Public: 66 of 66 read. Of the 33 on-stream widgets, 3 were read in full. The rest were read in part or searched.
- Settings: 99 of 99 templates read. The script was read in full in 4 files and filtered in 95.
- Shell: 143 of 143 read. 73 of them in the second pass.
- Admin: 94 of 94 read. 27 of them in the second pass, one only in part.

### Rendered pages

- 98 page addresses were opened at 1600 by 1000. 91 have a picture, and all 91 were judged.
- Two of the 91 pictures, settings billing and viewer chat, show Home. Those addresses send the user there (UI-P01).
- Phone size, 390 by 844: 34 pages, plus the menu and open items. 39 pictures.
- Seen at both sizes: 34 pages. The other 57 pictures exist at 1600 only.
- The phone check used touch emulation in Chrome, not a real phone.

### Findings by severity

- Total: 428 findings.
- High: 42. Medium: 189. Low: 197.
- Phone: 19. High 5, Medium 7, Low 7.
- Files read in the second pass: 15. High 0, Medium 10, Low 5. Two more were dropped, see below.
- Pictures, part 1: 38. High 0, Medium 22, Low 16.
- Pictures, part 2: 35. High 2, Medium 16, Low 17.
- Shell: 41. High 1, Medium 19, Low 21.
- Kit: 28. High 1, Medium 11, Low 16.
- Live: 38. High 2, Medium 15, Low 21.
- Build: 31. High 2, Medium 8, Low 21.
- Sound: 32. High 6, Medium 14, Low 12.
- Settings: 30. High 5, Medium 14, Low 11.
- Admin: 32. High 6, Medium 15, Low 11.
- Public: 37. High 2, Medium 11, Low 24.
- Rendered: 52. High 10, Medium 27, Low 15.

### Principles

There are 500 principles. Eight areas were scored from the source. The 432 principles that needed a rendered page were then judged on the 91 pictures.

- Fail: 273 of 500. The source shows 223 of them. The pictures add 50.
- Pass: 73 of 500. No place fails, and the pictures or the source show that it is right. The pictures decide 62, the source alone decides 11.
- Not judged, because it needs interaction: 123 of 500. A still picture cannot show it. In 31 of these, at least one area passes in the source.
- Does not apply to these eight areas: 31 of 500.

The counts below are from the source scores of the eight areas only. The pictures are not in them.

- Fail in 8 of 8 areas: 1 principle.
- Fail in 7 areas: 8 principles.
- Fail in 6 areas: 7 principles.
- Fail in 5 areas: 13 principles.
- Fail in 4 areas: 16 principles.
- Fail in 3 areas: 23 principles.
- Fail in 2 areas: 51 principles.
- Fail in 1 area: 104 principles.

The principles that fail most:

- 8 areas: F10, avoid disabled buttons.
- 7 areas: G18, say what failed. G19, every error has Try again. G23, offer a next step.
- 7 areas: H7, show the rule before the error. O2, every control has a name.
- 7 areas: K10, prefer undo over confirm. Q17, guard against slips. V11, reuse before new.
- 6 areas: A1, one dominant element. F2, one primary action per group. H15, warn before unsaved work is lost.
- 6 areas: K1, acknowledge every action. N6, use the users' words. O9, expected keys work. Q2, recognition over recall.
- 5 areas: A14, G1, G13, H26, K12, N4, N9, N15, O4, O19, P11, Q5 and Q16.

### Contradictions between reports, settled in the code

- Red button contrast. The rendered check measured 3.94. The kit report said 5.3. Both are right. At rest a dark layer lies over the red, and the contrast is 5.27. On hover that layer goes away, and the contrast is 3.94. Only the hover state fails.
- Touch targets. Two reports said no button reaches 44 pixels on touch. That is wrong. The style file `frame.css` grows the press area to 44 pixels on a touch screen. The real fault is overlap: where controls touch each other, the grown areas cover the neighbor.
- Field focus. The kit report said a text field shows no focus ring. The code confirms it. The rule in `frame.css` has no Tailwind layer, sets the shadow to none, and wins over the ring.
- Close button on dialogs. One report said a single dialog hides the close X. The kit count says all 25 dialogs hide it. The recap dialog is still the special case, because its footer has no Close either.
- Reduced motion. Shared styles honor the in-app switch when it is on. They do not follow the computer setting, although the page says they do.
- Names for screen readers. The rendered check said every checked control has a name. The source shows sliders whose thumb has no name. The source wins.
- Overlays page. One report said the page has no hierarchy fault. The rendered check saw 26 equal Connect buttons. Both hold: the page header is right, the list is too loud.
- Fields on a phone. The first pass said inputs are fine on a phone. Only their text size is. Their height stays 36 pixels, while buttons grow to 44.
- Dropped, rest-15: Escape in the helper list does not close the dialog. The list marks the key as handled, and the dialog code then leaves it alone.
- Dropped, rest-16: the event mask breaks only above bit 31. The highest OBS event bit today is 19.
- Corrected, rest-05: eight admin editors lose a draft, not five. UI-03 already had all eight.
- Corrected, rest-07: the stale name color after a theme change cannot happen today, because no user can reach the light theme. The raw color in ProfilePublicView is real.
- Corrected, rest-14: the plural text is right on the screen. Only the code breaks the project rule, in four files and not three.
- Corrected, pic1-16: the viewer page does have a search, "Find a channel" in the header. The list of managed channels has none.

## Part 2. Root causes

The order is user harm times reach. The worst comes first.

### UI-01. A failed action says nothing

- Severity: High.
- Principles: G18, G22, G23, H26, H27, K1, K3, K4, K13, K15, N9, Q1.
- What happens: the user presses a button, the server refuses, and the screen stays the same. A dialog can stay open with no message. In the admin content editors, a failed save looks like a good save.
- Cause: the page calls a plain mutation without an error path. There is no shared safety net in `queryClient.ts`. `ConfirmDialog` has no place for an error.
- Places, live: OutputsPanel, CommercialPanel, SchedulePanel, SegmentDialog.
- Places, build: GamePlay (start and cancel), ChatTriggerEditor, VoiceTriggerEditor, CommandList (a batch delete stops halfway without a word).
- Places, admin: BillingChannelPanel, BillingInvitesPanel, BillingTiersPanel, BillingPricedUnitsPanel, TenantActions (export), AdminContentView and its payload editors.
- Places, viewer: LinkedAccountsPanel.
- Shared fix: add one default mutation error handler in `queryClient.ts` that shows `errorText`. A mutation that handles its own error opts out. Give `ConfirmDialog` an `error` prop. A save function returns "ok" or "failed", never only a text.
- Places, shared: TargetPicker ("Create pipeline" fails without a word), ReplyModeField (a failed save leaves an empty pipeline behind), ProfileShoutoutLine (save and remove close at once, with no error path; the typed line is gone, as in UI-18).
- Source findings: live-01, build-03, build-19, admin-03, admin-28, public-30, rest-03.

### UI-02. A live, destructive or final action runs on one press

- Severity: High.
- Principles: E13, F2, F3, F7, F11, F18, G9, I14, K1, K10, K11, K12, K13, N3, O2, O3, O22, Q5, Q12, Q16, Q17.
- What happens: one wrong tap sends an alert to the real stream, ends the broadcast, pays out points, removes a team member or erases data. Similar actions next to it do ask first, so the user cannot predict which kind they press.
- Cause: each page decides alone. No shared rule says what asks, what offers Undo and what runs at once.
- Places, shell: ActivityRows (replay on Home and Events), PollDialog (end poll), PredictionDialog (lock and pay out), ProfileView (remove moderator, remove VIP, timeout, unban), ProfileData (revoke a permit).
- Places, live: ObsHotkeysPanel (two names that stop the stream), PollsLeadPanel (end and lock), RaidRulesPanel and WordChips (remove a rule or word).
- Places, build: EventResponseTestButton in the list and the editor, EventResponseTestResult, EditorHistory (publish an old version), RandomReplyDialog (replace all replies).
- Places, sound: KeysPanel (remove a key), TtsResetFooter, GiveawayEditor (open, close, draw), GiveawayWinners (redraw), RedemptionsPanel (bulk complete), LiveRolePanel, PlayerButtonPicker.
- Places, settings: TeamRolesPanel, PersonGrantsPanel, FederationPeerRow with FederationView, ErasePanel, ReportsView, UnbanRequestsView, ShoutoutsView (use default).
- Places, admin: FeatureFlagOverrides, TenantLimitsPanel, ScheduledJobsTable, WebhookDeliveriesTable, TenantActions (erase before the count shows), AdminDataRequestsView.
- Places, public: ThemeColorPanel, StringListEditor.
- Shared fix: one rule for all pages. Final or sent to the stream: `ConfirmDialog` with a line that names the effect. Easy to turn back: act at once and show Undo for 6 seconds. Final and large, such as erase: type the name. The confirm stays off until its count is loaded. A test says which saved version it sends. A button with a live effect has a word, not only an icon.
- Places, second check: ProfileSuspicious (three buttons change a person's Twitch flag at once).
- Guest star SettingsPanel: "Make new browser source links" is a switch between normal settings, but on Save it breaks the old links. Fix: an outline button with a confirm, outside the form. More principles: H35, A14.
- Source findings: shell-01, shell-02, shell-35, live-02, live-14, live-24, build-01, build-09, build-24, build-30, sound-05, settings-03, settings-14, settings-16, settings-26, admin-04, admin-14, public-21, rendered-21, rest-10, pic2-02.

### UI-03. Unsaved work is lost without a question

- Severity: High.
- Principles: F20, H15, H16, H26, I5, K9, K10, K13, Q21.
- What happens: the user types, then picks another row, changes tab, presses Escape or clicks outside. The text is gone.
- Cause: only the code editor and the pipeline editor guard a draft. The shared dialog, the detail pane and the settings frame do not know about a changed form.
- Places, shared: FormDialog (62 files use it), DetailEditorPane, SettingsPageFrame.
- Places, live: StreamInfoPanel, RaidRulesPanel, SchedulePanel, VtsConnectionPanel.
- Places, build: CommandEditor, BuiltinEditor, EventResponseEditor, TimerEditor, ChatTriggerEditor, VoiceTriggerEditor, QuoteEditor, PickListEditor, GameConfigEditor, RandomReplyDialog.
- Places, settings: BasicsView, EngagementView, AdSchedulerView, AutomodView, TwitchAutomodPanel, EscalationView, TrustPolicyView, SpamDefenseView, guest star SettingsPanel, ShoutoutsView.
- Places, admin: 8 payload editors (command, event response, pick list, pipeline, reward, sound clip, timer, widget).
- Places, public: SettingsForm with OverlayDetail.
- Shared fix: one `useUnsavedGuard` composable with route leave and page close. Build it into FormDialog, DetailEditorPane and SettingsPageFrame. Use one question: save, discard or stay. Show "Unsaved changes" beside Save.
- Place, inside a form: ReplyModeField. A change of reply type drops the lines, the script or the pipeline that was set up. Fix: keep the draft of each type until the form closes.
- Source findings: shell-13, live-09, build-02, settings-05, admin-27, public-29, rest-05.

### UI-04. Fresh server data overwrites what the user types

- Severity: High.
- Principles: F10, H7, H15, H19, H26, K24, Q12, Q21.
- What happens: the user edits a form. The bot or another moderator changes the same row. The typed text disappears. On the ad scheduler the opposite happens: an untouched form writes old values back.
- Cause: pages copy server data into the form without a check. `useEditorForm` already does this right, but these pages do not use it.
- Places, sound: BudgetPanel, KeysPanel, music RulesPanel, MediaShareSettings, CurrencyPanel, LiveRolePanel.
- Places, settings: BasicsView, EngagementView, guest star SettingsPanel, SpamSettingsForm (also used by admin), AdSchedulerView.
- Places, live: SchedulePanel (the vacation form).
- Shared fix: use the take-over rule of `useEditorForm` everywhere. The form takes new data only when it is equal to the last saved value.
- Source findings: sound-04, settings-22, settings-25, live-32.

### UI-05. Loading or failed data looks like "nothing" or "off"

- Severity: High.
- Principles: F10, F24, G1, G2, G3, G4, G5, G6, G8, G12, G13, G14, G16, G18, G19, G21, G23, H35, H49, K15, K24, M5, N9.
- What happens: the page says "No key", "No poll is running" or "No gifts" while it does not know yet. The user acts on a false statement. Many failures have no Try again.
- Cause: missing data falls back to an empty list or to "false". `usePanelState` exists, but these places do not use it.
- Places, shell: QuickActionsPanel, ShoutoutSuggestions, ProfileVoiceEdit, PeopleView (wrong words when a search finds nobody), ProfileView, ProfileOverview.
- Places, live: PollsView with PollsLeadPanel, StudioPanel, ObsScreenshotPanel, ExternalChatView, ModToolsPanel, ChatIdentityPanel, ProtectionStatusSection, ChatThreadPopup, SourceFilters, CategoryPicker.
- Places, build: ScriptDetail, ScriptTestCard, VoiceTriggersView with VoiceListenerHeader.
- Places, sound: KeysPanel, BudgetPanel (Save can send an empty budget), VoicesTab, DiscordView with LiveRolePanel.
- Places, settings: PersonPicker, OutboundFields, EventFeedFields.
- Places, admin: ActAsDialog, BillingChannelPanel, AdminSupportView.
- Places, public: InvitePage, MeView, AccountView, AssetPicker, NewOverlayDialog, EventFeedHealth, PronounsPanel.
- Places, layouts: ChannelSearchEmpty with `useChannelSearch` (a failed search says "No channel found").
- Places, shared pickers: TargetPicker (shows a raw ID while it loads), HelperPanel, TemplateField.
- Places, admin editors: AdminSoundClipPayloadEditor, AdminCommandPayloadEditor (a made-up cooldown of 0 while it loads).
- Shared fix: feed each panel from `usePanelState`. Show loading, then error with Try again, then empty, then data. Use one shared lookup list for pickers with the same four states. Say "not set up" only when the server says not found.
- Source findings: shell-11, shell-38, shell-39, shell-41, shell-42, live-07, live-33, live-34, live-37, build-27, sound-03, sound-27, settings-19, settings-29, admin-09, admin-26, admin-32, public-12, public-16, public-22, public-31, public-32, public-33, public-34, rest-01, rest-02.

### UI-06. The user must type an ID, a code or a developer value

- Severity: High.
- Principles: G23, H4, H8, H17, H32, H35, H45, I14, J2, J3, N6, N11, P18, Q2, Q5, Q16, Q18.
- What happens: a person who does not code cannot finish the task. A typing error hits the wrong person or the wrong channel.
- Cause: no picker was used, or the widget settings have no field type for the value.
- Places, sound: CatalogFields (effect kind), jar InviteDialog (channel ID), GiveawayFields (standing number).
- Places, settings: guest star InviteDialog, AssignDialog, MoveDialog, InvitesPanel.
- Places, admin: BillingChannelPanel and FeatureFlagOverrides (channel ID), TenantLimitsPanel (limit key), BillingPricedUnitsPanel (currency), FeatureFlagFields (conditions), AdminEventReplayView (only the first 100 channels).
- Places, on-stream widgets, time in milliseconds: alerts, chat_box, countdown_timer, drop_game, lucky_feather, raffle, redemption_alert, socials, sub_train.
- Places, on-stream widgets, other values: countdown_timer, goal_bar and top_cheerers (date as text), raid_recap (time zone), now_playing (provider), redemption_alert (sound clip and reward IDs).
- Places, on-stream widgets, cannot be set from the form: socials (handles), goal_bar (colors and labels), poll_prediction (colors).
- Shared fix: move `PersonPicker` to the shared layout folder and add the Twitch name lookup. Build one channel picker with server search from `AuditFilterPicker`. Use a select for each closed set. Add four widget field types: duration, date and time, time zone, and list of rows. Convert saved widget values.
- Source findings: sound-06, settings-02, admin-02, admin-08, public-06, public-28.

### UI-07. A text field shows no focus and no error color

- Severity: High.
- Principles: A14, D5, D15, D21, D29, F13, H27, O1, O5.
- What happens: a keyboard user cannot see which field is active. A wrong field stays gray. Text fields are black while selects and text areas are gray.
- Cause: the input rule in `frame.css` has no layer and wins over the kit. Other controls draw focus in four different ways. High contrast mode removes the shadows that show focus.
- Places: 283 Input tags in 137 files, 31 of them with an error state. Also Button, Toggle, Checkbox, Switch, RadioGroupItem, Slider, Textarea, Select, Tabs and ColorPicker.
- Rendered proof of the fill difference: stream, automod, shoutouts, event replay and audit log.
- Shared fix: move the edge, fill and shadow rule from `frame.css` into `Input.vue`. Use one focus token pair and one fill token for all controls. Draw focus with an outline, so high contrast mode keeps it.
- Source findings: kit-02, kit-22, kit-24, kit-28, rendered-48.

### UI-08. Copy does nothing on a plain http address

- Severity: High.
- Principles: F17, F29, F30, G23, K1, K5, K13, N9, N19, O19, Q16, Q17, V11.
- What happens: on a home network address the browser has no clipboard. The Copy button does nothing and says nothing. The user cannot get the overlay into OBS. A one-time API key can be lost by a click outside the dialog.
- Cause: four separate copy functions without an error path. Two separate dialogs for a one-time secret.
- Places: OverlayDetail, ObsSetupAction, CopyLinkButton, SigningSecretDialog, SecretDialog. DeviceCodePanel and SetupAddress use CopyLinkButton. SupporterSourceDialog has no copy button at all.
- Shared fix: one `useCopy` composable that tries, catches, explains and announces. One `SecretOnceDialog` on the alert dialog, used for both secrets. The error text never prints a secret address.
- Also: the icon-only CopyLinkButton tells a screen reader nothing when the copy worked.
- Source findings: public-01, settings-04, sound-22, rest-04.

### UI-09. Lists sort, filter or count only a part

- Severity: High.
- Principles: G1, G12, G23, G24, H35, J1, J4, J5, J11, J15, J16, J17, J18, K4, Q2, Q5, Q22, T1.
- What happens: the list looks complete, but it is one page. The event journal says 564,653 events and shows 1 row. Banned people is about 560 rows without search. The worst channel can be on page 4.
- Cause: the screen filters and sorts after the server has cut the list. Some lists have no pager, no total or no search.
- Places, shell: PeopleView (new, VIP and subscriber tabs).
- Places, settings: JournalListPanel, BannedView, BlockedTermsView.
- Places, admin, sort on one page: AuditTable, ErrorBudgetTable, ScheduledJobsTable, TenantsTable, TenantUsageTable, WebhookDeliveriesTable, ChannelRunsTable.
- Places, admin, other: AdminEventSubHealthView, TenantMembersPanel, AdminSupportView (people, history, commands, pipelines).
- Places, viewer: ChannelVoicePanel (stops at 200 voices and has no Listen button).
- Shared fix: send filter, sort and search to the server. Show the server total and a pager in each long list. Health lists start with "Needs attention". Until the server can sort, the control says "Sort this page".
- Places, shared: TemplateField (offers only the first 100 pick lists).
- On a phone, People is 63,419 pixels tall with 1,063 controls, and Banned people is 58,230 tall. Fix: load 50 rows, then "Show more". More principles: M5, S1.
- BannedView and BlockedTermsView also miss the count and search that other lists have.
- EventSub health mixes channels that work and channels that fail, and the reason only repeats "Failed" (EventSubChannelRow). Fix: broken first, with the real reason, which already stands under Details.
- Source findings: rendered-02, rendered-06, settings-15, shell-10, admin-05, admin-10, admin-29, public-17, phone-07, rest-08, pic1-12, pic2-14.

### UI-10. Two pages tell different stories about one fact

- Severity: High.
- Principles: D6, G22, K17, K18, K20, N6, N8, N16, O19, T13.
- What happens: Overview says Healthy while 8 of the first 12 channels are red. Integrations says OBS is not connected while the OBS page says it is. A moderator trusts the wrong page.
- Cause: pages read their own status and use their own words. Old numbers carry no age.
- Places, admin: AdminSystemView and AdminOverviewView against AdminEventSubHealthView. AdminOverviewView against the tenants list for the word "active".
- Places, OBS: IntegrationsView against ObsConnectionBar. ObsStatusBar keeps old numbers when the read fails.
- Places, viewer: MeView against AccountView.
- Places, settings: AdSchedulerView (a next ad in the past), ResourceLimitsView (zero use while there was use).
- Places, build: VoiceListenerHeader (never says if the listener is open).
- Shared fix: one status source per fact, read by every page. Split "bridge connected" from "OBS answers". Each status shows its age or says "paused". First check the usage meter on the server; its cause is not known.
- Source findings: rendered-03, rendered-07, rendered-12, rendered-13, rendered-26, rendered-27, live-11, build-12.

### UI-11. The navigation does not show where you are

- Severity: High.
- Principles: A9, A18, C3, E13, F18, I1, I2, I3, O14, Q22, S5.
- What happens: on 14 pages the active sidebar item is out of view. Events is in no menu. On a tablet up to 38 icons have no names. On a phone, labels are cut off.
- Cause: the layout never scrolls to the active item. Breadcrumbs and menus use different group lists.
- Places: DashboardSidebar, SidebarEntries, NavRail, BottomBar, navigation.ts, pageLabels.ts, EventsView, PageHeader, ViewerNav, ViewerNavMore, ViewerLayout.
- Shared fix: scroll the active entry into view after each route change. Take menu and breadcrumb from one list. Add Events to the Live group. The tablet rail gets a short list plus More. Mark the current page under More. Add the safe area for phones to both bottom bars.
- Ad scheduler stands in the Settings menu, but its route has no `navMode: 'settings'`. A press on it swaps the whole menu for the dashboard menu, and no item is active. Fix: add the mode to `settings/ad-scheduler/route.ts`, and a test for each page in the Settings menu. High.
- On a phone, bottom bar labels are cut off: "Comman...", "Back to d...", "Integratio...". Fix: short names for the bar.
- On a phone, the More menu opens at the top. The marked row is out of view, and 34 links have no search. Fix: scroll to the marked row.
- The Settings menu has 23 pages and no search. Fix: "Find a setting" at the top.
- No Help link is in view on any dashboard picture. Fix: one Help entry that opens the docs page for the screen.
- In the admin menu, Overview is the sixth item, because the menu is sorted A to Z. Sorted lists are Stoney's rule, so ask first.
- More principles: I4, I9, I10, I11, N3, Q12, U5.
- Source findings: rendered-01, rendered-40, shell-08, shell-17, shell-18, public-27, public-35, phone-13, phone-14, pic1-38, pic2-01, pic2-15, pic2-33.

### UI-12. A control or fact exists only as a hidden gesture

- Severity: High.
- Principles: F7, F8, F13, F18, O2, O9, O19, Q2, Q14, S6, S8, S9, T9, T12, U3.
- What happens: a control appears only on hover, on right click or by drag. A moderator on a phone finds no Delete for a chat line. A keyboard user cannot reorder the music queue.
- Cause: hover and drag were built first, without a visible or keyboard path.
- Places, music: PlayerButtons, MusicView.
- Places, chat: ChatLine, ViewerPanel, EmotePicker.
- Places, analytics: ChatHeatGrid.
- Places, build: EditorFileList, EditorHistory, BuiltinEditor.
- Places, settings: IntegrationsView, RowEditDelete, FederationPeerRow, TeamRolesPanel, EngagementView.
- Places, shell: ShortcutsDialog and ProfileMenu.
- Shared fix: on a touch screen, row actions are always visible or in a visible menu. Each drag list also has Move earlier and Move later, as the media share queue has. Help in a title also stands as text. Add "Keyboard shortcuts" to the profile menu.
- Source findings: sound-02, live-04, live-13, live-22, build-08, settings-17, shell-31.

### UI-13. Error text does not help

- Severity: High.
- Principles: F13, G18, G19, G31, H26, H29, K3, K5, K6, N4, N9, N10, N11.
- What happens: the user reads raw server English, or only "The action failed". In long lists the message stands below the visible part.
- Cause: `errorText` exists and 112 files use it. These places print `error.message` or a fixed sentence. No rule says where an error goes.
- Places, settings, raw text: AdSchedulerView, AutomodView, TwitchAutomodPanel, BlockedTermsView, SpamDefenseView, EgressAllowlistCard.
- Places, settings, message at the bottom of a long list: FeaturesView, IntegrationsView, FederationView, OptInCard, ChannelManagementView, ActionMatrixPanel, PersonGrantsPanel, TeamRolesPanel, ApiDevicesView, PairingPanel, PlanPanel, TiersPanel, ConsentsPanel, ErasePanel, ExportPanel, OutboundDeliveriesCard and three event journal panels.
- Places, admin: AdminScheduledJobsView, AdminSpamDefaultsView, AdminWebhookDeliveriesView, FeatureFlagOverrides, PlatformActionDefaults, PlatformBuiltinReplyDefaults, PlatformEventResponseDefaults, PlatformTtsVoiceDefault, ProviderCredentialRow, TenantActions, TenantLimitsPanel. Also five general sentences in the admin words.
- Places, live: ChatLine, ChatView, ViewerPanel, ModToolsPanel, ChatComposer, and five analytics pages. Try again is missing in six chat and OBS panels and in ExternalChatView.
- Places, shell: InlineFlow cuts the reason off.
- Shared fix: send every error through `errorText` and add a next step. An action on a row in a long list uses a toast with the name of the row. A form error stands beside Save. InlineFlow lets the text wrap.
- Source findings: settings-01, settings-08, live-08, admin-11, shell-27.

### UI-14. A control is off and does not say why

- Severity: Medium.
- Principles: F10, F13, F18, F19, F28, G10, G18, G23, H12, Q14.
- What happens: the user meets a gray button without a reason. Sometimes the opposite: the control looks usable, but the server refuses. Some buttons can be pressed twice while they work.
- Cause: the shared Button has no reason and no busy state. A disabled Button also blocks its own tooltip.
- Places, shared: Button (291 tags can be disabled), ReadOnlyScope, PageTabs, FormDialog, ConfirmDialog, ProfileNotes, ProfileShoutoutLine, ProfileStanding.
- Places, live: ModToolsPanel, StreamInfoPanel (two Show buttons cannot be pressed), RaidRulesPanel, SpamSettingsForm, ViewerPanel (double press).
- Places, sound: NowPlayingCard, BudgetPanel, GiveawayEditor, MusicView (Remove shows to people who may not use it), CurrencyPanel.
- Places, public: SetupView.
- Shared fix: give Button a `disabledReason` and a `loading` state. ReadOnlyScope shows one line: "You can view this, not change it". Use it instead of `inert`. Hide what a role can never do.
- PageCreateButton, ProfileStanding and ProfileShoutoutLine give the reason only on hover, so a phone user never sees it. GatedSwitch and EnabledState give none. Fix: show the reason as a line of text.
- "Off" has two looks. A filled button that is off is a solid gray pill that looks ready to press. An outline button that is off is faint. Seen on chat, stream, media share, OBS, event replay, platform bot, blocked terms, engagement, permissions, the viewer chats and the popout chat. Fix: one faint off look in `button/index.ts`. More principles: A14, D20.
- Source findings: kit-09, shell-04, live-15, live-30, live-35, sound-15, sound-26, sound-29, public-25, rest-06, pic1-01, pic2-12.

### UI-15. A wrong value gives no message at the field

- Severity: Medium.
- Principles: F10, F19, H7, H8, H11, H19, H23, H24, H25, H26, H27, H28, H30, H32, K1, K4, K5, K12, N9, O19.
- What happens: Save does nothing, or stays gray, and the field does not say what is wrong. An emptied volume box sets the live volume to its lowest value.
- Cause: the Field parts do not link an error to its input. Each page writes its own check. Number boxes follow different rules.
- Places, kit: Field, FieldError, FieldCount, Input, Textarea.
- Places, build: CommandEditor with TriggerFields and EditorFooter, ChatTriggerEditor, VoiceTriggerEditor, TimerEditor, NewScriptDialog. Seven create dialogs show one general notice.
- Places, shell: DurationInput, PollDialog, PredictionDialog.
- Places, live: ModToolsPanel, SegmentDialog, ObsConnectionForm.
- Places, settings: BasicsView, AdSchedulerView, guest star SettingsPanel, SlotsPanel, AssignDialog, InviteDialog, ConnectDetailsDialog. EventFeedCreateDialog and EventFeedEditor are mild cases.
- Places, sound: RuleEditor (an embed field without a name is dropped).
- Places, public: AudioMixPanel, SettingGroup, OverlaySettingField.
- Shared fix: Field gives its input an ID and links hint and error to it. On Save, show the rule under the first wrong field and move the focus there. Extend `useNumberField` to one number field: keep the text while typing, check on leave, restore when empty. Editors reuse the checks of the create dialog.
- Places, second check: NumberRow and AdminTimerPayloadEditor (an emptied box jumps to 0), TierLengthFields (has limits, but no message).
- Source findings: kit-13, build-07, build-14, build-20, build-26, settings-11, shell-24, shell-37, live-19, live-31, live-38, sound-30, public-11, rest-09.

### UI-16. Everything is in view at once

- Severity: High.
- Principles: A9, A17, B12, H3, H4, I2, J11, J15, M4, M5, Q3, Q4, Q5, Q7.
- What happens: Platform defaults is 49,003 pixels tall and moves while it loads. Spam defense is over 4,000 pixels. A simple giveaway shows about 20 inputs.
- Cause: rare settings are not folded, and long pages have no section links.
- Places: AdminPlatformDefaultsView with PlatformActionDefaults, SpamDefenseView, admin spam defaults, TrustPolicyView, GiveawayFields, RuleEditor, CatalogFields, NewCommandDialog with TriggerFields, ResourceLimitsView with LimitSection, AdminChannelConsoleView (11 tabs).
- Shared fix: fold rare groups with `FoldedSection` and a one-line summary, as RewardLimits does. Long pages get tabs or a section list, plus search. Remove sort controls from short fixed lists.
- On a phone, the section links of spam defense scroll away, and the page is 8,107 pixels tall. They stick to PageBody, but there the whole page scrolls. File: SpamSettingsForm. Fix: no own scroll area on a phone, and stick below the header. More principle: I4.
- Source findings: rendered-05, rendered-31, sound-11, build-31, settings-20, admin-15, phone-06.

### UI-17. Saving works in different ways and stands in different places

- Severity: Medium.
- Principles: A1, A14, D1, F1, F2, F12, F13, F20, H34, K1, K4, K9, Q9, Q12, U6.
- What happens: the same switch saves at once on one page and waits for Save on another. Save stands top right, bottom left or bottom right. AutoMod has two Save buttons.
- Cause: there is no shared save bar and no rule for switches.
- Places, sound: music RulesPanel, RulesSourcesTab, tts RulesPanel, SpeakingPanel, MediaShareSettings, CurrencyPanel, KeysPanel.
- Places, settings: FeaturesView, PersonalityView, ConsentsPanel, FederationView, ActionMatrixPanel, ShoutoutsView, SlotsPanel, SpamDefenseView, and the nine draft pages of UI-03.
- Places, live: ModToolsPanel, ChatDisplayPanel, SourceFilters, StreamInfoPanel, SchedulePanel, RaidRulesPanel, VtsConnectionPanel, ObsConnectionForm.
- Places, build: CommandEditor, BuiltinEditor, EventResponseEditor, TimerEditor, ChatTriggerEditor, VoiceTriggerEditor, GameConfigEditor.
- Places, public: OverlayDetail, OverlaySettingField, SettingGroup, SettingsForm.
- Shared fix: one save bar in the shared footer, in one place, primary only when something changed. A switch always saves at once and shows "Saved". A form that waits for Save uses a checkbox for on and off.
- The words differ too: "Reset to defaults" on one page, "Use the default" on the next. Some Save buttons have a check icon, most do not. Bot basics has no defaults and no reset. The shared save bar gets one set of words, one icon rule and one order. More principle: O22.
- Source findings: sound-09, settings-06, settings-07, live-27, build-13, public-26, rendered-19, pic2-11.

### UI-18. Typed text is cleared before the server answers

- Severity: Medium.
- Principles: H15, H26, K6, K10.
- What happens: a moderator writes a note. The save fails. The note is gone.
- Cause: the code clears or closes first and waits for the answer later.
- Places: ProfileNotes, ProfileNoteEdit, ProfileStandingEdit, ProfileVoiceEdit, TeamRolesPanel, PersonGrantsPanel, PlanPanel, ChatComposer (the ban command).
- Shared fix: clear or close only after success. On failure, keep the text and show the reason.
- Source findings: shell-40, settings-27, live-36.

### UI-19. On touch, controls that touch each other steal the tap

- Severity: Medium.
- Principles: A1, A14, F7, F11, J21, O4, O9, Q8, S1, S7, S13.
- What happens: a tap near the bottom of one option picks the next one. In the chat tray a tap meant for Reply can hit Delete.
- Cause: the press area grows to 44 pixels, but the visible rows stay smaller and have no gap. Sidebar rows cut the growth off.
- Places, kit: SelectItem, CommandItem, the four dropdown menu item files, `sidebar/index.ts`.
- Places, chat: ChatLine (five buttons side by side).
- Places, sound: MusicView, RedemptionsPanel, MediaShareQueueRow, GiveawayWinners, DiscordView, PlayerButtonFields, RuleEditor.
- Places, code editor: EditorTabs (20 pixel close cross), SplitHandle, CodeEditorWorkspace, six extra small buttons.
- Shared fix: on a touch screen the visible row itself is 44 pixels. Take list options out of the grow rule. Use the existing sidebar height token. Put a gap between delete or ban and the safe actions. The sound rows have an 8 pixel gap, so there only the risky pairs need a menu.
- Needs a check on a real phone.
- Seen at 390 wide, event responses: the live Test button and the on switch overlap in 9 visible rows. Fix: on a phone, move Test into the opened item.
- Seen at 390 wide, chat: badges of 16 pixels stand side by side, and each is a button. 20 controls have a neighbor over their edge. Fix: on touch, badges are not buttons.
- Text fields stay 36 pixels tall on touch. Counted: 22 controls on spam defense, 6 on economy, 4 on AutoMod, and the search box on 13 pages. Fix: 44 pixels for Input and InputGroup on touch.
- More principles: Q17.
- Source findings: kit-15, kit-25, kit-26, live-05, sound-12, build-10, phone-10, phone-11, phone-12.

### UI-20. The shared list page wastes space or covers its own rows

- Severity: High.
- Principles: A17, B7, E9, G14, G27, J18.
- What happens: on Supporters the "Show more" bar covers rows. On Readability the footer covers the Density row. List pages open with an empty pane of about 930 pixels. An empty list shows two empty messages.
- Cause: sticky footers without room below the list, and a detail pane that always shows.
- Places: SupportersView, ReadabilityView, ListDetail, DetailPane.
- Shared fix: Show more stands after the last row. A sticky footer adds its own height to the page. An empty list shows one full-width message with the create button. A filled list opens its first row on a wide screen.
- On a phone, "Show older messages" on speech lies behind the bottom bar. A tap on it opens the Stream page. Files: tts HistoryPanel, PanelCard (sticky footer). High.
- The list is squeezed into about 350 pixels beside the empty pane, so names wrap and are cut. Seen on channel points, commands, event responses and pick lists. Fix: full width until a row is open.
- More principles: B11, S13, V14, Q17.
- Source findings: rendered-10, rendered-22, rendered-50, phone-05, pic1-07.

### UI-21. A problem or an empty page gives no next step

- Severity: Medium.
- Principles: G12, G15, G23, K20, Q18, U4.
- What happens: the page says "Reconnect needed" or "Bot is not in chat" and offers no button.
- Cause: the status row and the empty text have a place for an action, but the page does not fill it.
- Places: ConnectionsPanel, ChannelNoAccess, GoLiveChecklist, SupportersView, ScriptsView.
- Places with only a sentence, which is fine when there is no next step: HistoryPanel in music and tts, ThanksPanel, GiveawayEntries, PostLogPanel, MusicView.
- Shared fix: each failing status row and each first-use empty state carries one action or link to the page that solves it. Reuse the existing Twitch reconnect dialog.
- "No chat filters yet." and "No timers yet." do not say what the thing is. Webhooks does it right. Fix: one sentence with an example.
- Source findings: shell-14, shell-15, live-10, sound-14, build-18, pic2-16.

### UI-22. Controls have no name, the same name, or an English name

- Severity: Medium.
- Principles: C2, C3, D32, H19, H27, K5, N12, O2, O3, O13, O19, O21, O22.
- What happens: a screen reader says "slider" or "Remove, Remove, Remove". Voice control cannot find the button by its visible name. Dutch users hear English.
- Cause: the kit does not ask for a name, and repeated rows do not pass the name of the row.
- Places, kit: Slider, Progress, ColorPicker, Spinner, Sonner, and the sleeping English words in Dialog, Sheet, Sidebar, Breadcrumb and Command.
- Places, slider without a thumb name: NowPlayingCard, AudioPanel, ReadabilityView.
- Places, name hides the visible text: ChannelSwitch, ProfileMenu, ViewerChannelFinder.
- Places, same name on each row: ReviewQueuePanel, NeedsAttentionPanel, ErrorInbox, ProfileNotes, BudgetPanel, KeysPanel, GiveawayWinners, DiscordView, MediaShareQueueRow.
- Places, name read twice: PersonRow, SearchResultRow, YouTubeMembers, ShoutoutSuggestions, ProfileHeader, ProfilePublicView.
- Places, decorative icons not hidden: 26 sites, most in QuickActionsPanel and ReadAloud.
- Places, count or result not announced: ToolStripe, CodeEditorWorkspace (also 10 pixel text), ReadModelsPanel, JournalFilePanel, ExportPanel, BotLoginPanel.
- Shared fix: Slider and Progress need a label. Kit words come from the language files. The icon plugin hides icons without a role. Each row button names its row. Result lines use a status role.
- Places, not announced, second check: VirtualList ("new below" button), RegrantStatus.
- Source findings: kit-05, kit-07, kit-14, kit-21, shell-07, shell-19, shell-20, shell-21, build-11, sound-16, settings-18, settings-30, rest-13.

### UI-23. A field has no visible or linked label

- Severity: Medium.
- Principles: D13, H1, H2, H7, N3, O2, O3.
- What happens: the hint inside the box is the only label. It goes away when the user types. In tier prices, nothing says that the number is in cents.
- Cause: pages use a placeholder or a plain span instead of FieldLabel.
- Places, live: StreamInfoPanel with CategoryPicker and TagInput, RaidRulesPanel, SegmentDialog.
- Places, build: QuoteEditor, TimerCategoriesField.
- Places, settings: PairingPanel, InvitePanel, PlanPanel, ChatFilterTry, BlockedTermsView, EgressAllowlistCard, FieldMapEditor.
- Places, admin: BillingPricedUnitsPanel, BillingTiersPanel, AdminSupportView, SupportContactPanel.
- Shared fix: Field plus FieldLabel on each input. CategoryPicker already takes an input ID: pass it. Give TagInput the same. Show the unit and the currency beside the box.
- Fields that may stay empty are not marked. Places: CurrencyPanel, AdminEventReplayView. Fix: "(optional)" in the label. More principle: H6.
- Source findings: live-06, build-15, settings-10, admin-06, pic1-37.

### UI-24. The rule of a field hides behind an icon

- Severity: Medium.
- Principles: A18, F18, H7, H11, H12, N3, O2, O19, Q2, U2.
- What happens: the user learns the format only after a hover or a tap on the info icon.
- Cause: FieldInfo replaced the visible hint. It is used 115 times in 61 files. FieldDescription is used 0 times outside the kit.
- Places: the 61 files that use FieldInfo. In the build area these are 22 uses in 13 files. Seven fields there have a length limit without a counter: PickListDialog (two), PickListEditor, QuoteDialog, QuoteEditor, NewVoiceTriggerDialog, VoiceTriggerEditor.
- Shared fix: short rules and examples move to FieldDescription, in view. FieldInfo keeps background text only and links to the field. Fields with a limit show FieldCount.
- AutomodView: "Allowed domains" and "Banned phrases" hide the "one per line" rule behind the icon. Their labels also stand closer to the group above than to their own box. Fix: the rule as text, and the field inside the same row group. More principles: B3, B4, B5, H2.
- Source findings: kit-08, build-06, pic2-10.

### UI-25. Too many loud buttons

- Severity: Medium.
- Principles: A1, A2, A14, D1, F2, F11, J21, K12.
- What happens: each row has a red or bright control, so nothing stands out. Often the most harmful action is the loudest.
- Cause: rows use the destructive or default button where a quiet one belongs.
- Places, red: ReviewQueuePanel, SchedulePanel, ConnectionPanel in Discord, RequesterBulkRemove.
- Places, more than one filled button: ObsView with ObsConnectionBar, KeysPanel, MediaShareQueueRow, BillingTiersPanel with BillingChannelPanel, AdminContentView with AdminContentPublishPanel.
- Places, the risky one is filled: ChannelConsoleHeader (Act as).
- Places, long bright rows: 41 switches on commands and on event responses (EnabledState), 26 Connect buttons on overlays (OverlayRow), all bars in ThanksPanel.
- Shared fix: one filled button per page or group. In rows, a harmful action is an outline with red text. The solid red is only in the confirm. Dense lists use a quieter "on" color. EditorFooter already shows the right pattern.
- Places, red, second check: ProfileShoutoutLine (Remove).
- On overlays all 26 rows also show an amber "Nothing attached", while the tabs say "Failed 0". When every row warns, no row warns. Fix: one notice above the list. More principles: A12, D6.
- Source findings: shell-03, live-16, live-20, sound-10, admin-13, rendered-20, rendered-30, rest-17, pic1-11.

### UI-26. Colors carry the wrong meaning or too little contrast

- Severity: Medium.
- Principles: D5, D6, D11, D12, D15, D16, D23, E8, H43.
- What happens: every slider is danger red. "Shield off" is green. An empty checkbox is hard to see. Viewer names are too dark on raised rows: 74 cases were counted.
- Cause: tokens are used for more than one meaning, and contrast is computed against the page instead of the surface.
- Places: `tokens.css`, Slider, Checkbox, RadioGroupItem, UserName, ShieldToggle, ShoutoutSuggestions, AdminAccessView, `button/index.ts` (hover of the red button).
- Light theme: no user can reach it today. Its tokens are not ready. A light page would hide the main button.
- Shared fix: a neutral slider fill. The edge of checkbox, radio and slider takes the 3 to 1 input token. Names are corrected against their own surface. Keep the dark layer on the red button on hover. Red text uses the lighter red token. Extend the token test to every kit token.
- "Shield off" has the strongest color in the header of every dashboard page, and it can be read as a state or as an order. Fix: "Turn shield on", quiet while off, loud while on.
- ProfilePublicView paints the name in the raw viewer color. Fix: the shared readable color.
- Measured on pictures: an empty radio circle 1.46 and 1.62 to 1, a field edge 2.53, a text area edge 1.47. The rule is 3.
- The losing bars in PollBar measure 2.38 to 1. In PersonalityView the text on the chosen wine red row stays gray.
- More principles: A1, D1, D3, D9, F4, T9.
- Source findings: kit-01, kit-03, kit-04, shell-22, admin-19, rendered-15, rendered-16, rendered-38, rest-07, pic1-21, pic2-05, pic2-19, pic2-26, pic2-27.

### UI-27. Dialogs are built by hand and can run off the screen

- Severity: Medium.
- Principles: A14, C19, F17, H26, K14, O1, O9, O14, O21, S1, V11, V14.
- What happens: in a short window the title and the buttons of five dialogs go off screen. Poll and prediction dialogs do not send on Enter and show no error. The recap dialog has no visible Close.
- Cause: the base dialog has no height limit, so 21 files repeat it by hand.
- Places, no height limit: ShortcutsDialog, AnalyticsRecaps, ObsSetupAction, SecretDialog, BillingInvitesPanel.
- Places, own dialog frame: PollDialog, PredictionDialog, TimersDialog, MissingSourcesDialog, ProfileDialog, ShortcutsDialog.
- Places, base: DialogContent, AlertDialogContent.
- Shared fix: put the height limit and the scroll in the two base files. Move Poll and Prediction to FormDialog. Every dialog has a visible Close or Cancel. Remove the repeated classes when a page is touched.
- Source findings: kit-06, shell-12, live-12.

### UI-28. An action that worked gives no sign

- Severity: Medium.
- Principles: K1, K2, K3, K5, K15, L19, Q1.
- What happens: the user fires a hotkey and sees nothing, so they press again and fire it twice.
- Cause: only the error path has a message.
- Places: ObsHotkeysPanel, VtsHotkeysPanel, VtsExpressionsPanel, VtsConnectionPanel, StudioPanel, EscalationView, TrustPolicyView, EngagementView, guest star SettingsPanel, ChatTriggerEditor and VoiceTriggerEditor (duplicate), QuickActionsPanel with PredictionDialog (the result disappears).
- Shared fix: use `useActionToast` for success with the name of the action. A copy opens after Duplicate. A finished prediction keeps its result, as the poll does.
- Source findings: live-03, settings-28, build-28, shell-36.

### UI-29. Numbers, money, dates and times look different per page

- Severity: Medium.
- Principles: C21, G32, H46, J10, N4, N15, N16, N17, N18, P11, P12, P13, P17, T14.
- What happens: one page uses 24 hours, the next AM and PM. "Sat 21:30" has no date. A missing number shows as 0. A timeout of one day shows as 1440:00. Admin says "1 tenants".
- Cause: pages format by hand instead of with `DateTime` and the number helper.
- Places, time and date: ActivityRows, HomeView, SchedulePanel, SegmentDialog, AdminEventReplayView, AuditFilters, AdminAccessView, DurationInput, LadderPanel. Also music, supporters, games, channel management, data requests and audit log (AM and PM).
- Places, numbers: AnalyticsRecaps, AnalyticsOverview, VoiceTriggerEditor, PeopleView, PollHistoryCard, BalanceList, SupportersView.
- Places, money: AnalyticsYouTube, BillingChannelPanel, BillingTiersPanel, BillingPricedUnitsPanel, TenantUsageTable.
- Places, glued sentences and plurals: TenantLimitsPanel, ProviderCredentialRow, AdminFeatureFlagsView, SupportPersonPanels, and about 26 admin texts.
- Shared fix: one time component everywhere, from one setting, with the zone in forms. One `formatMoney` helper. A dash for a missing value. Lengths in hours and days. One full sentence with plural forms per text.
- Places, second check, dates: the profile files use three date helpers. Numbers without a separator: ChannelTtsFigures, ChannelTtsTable, people, data requests, admin system, economy. Empty value: a hyphen in KeyValueList, a dash in DateTime.
- The event journal asks for "mm/dd/yyyy" while the app writes "Dec 15, 2026". Fix: one date range part with Today and Last 7 days.
- Totals on supporters say "In the recent activity". Fix: name the period.
- Escalation writes one week as 168 hours. Trust policy has four weights that the user must add up to 1. Fix: days as a unit, and let the page scale the weights.
- Code rule only: four platform defaults files pass the plural count as a bare number. The text is right.
- More principles: H44, H45, N19, P18, Q18.
- Source findings: shell-09, live-17, live-28, live-29, build-17, sound-20, admin-07, admin-18, admin-22, admin-30, rendered-23, rendered-32, rendered-47, rest-12, rest-14, pic1-33, pic2-23, pic2-24, pic2-30.

### UI-30. Internal words reach the screen

- Severity: Medium.
- Principles: A17, G24, G26, H35, N3, N4, N6, N8, N11, N18, P5, P11, P13, Q2.
- What happens: the user reads `LeadModerator`, `sandbox_exec_ms`, a raw status or a long number. One thing can have two names.
- Cause: the server value is printed directly. Word maps exist in some pages only.
- Places, sound: SoundClipEditor, CatalogFields, TtsView, BudgetPanel, PlayerButtonFields, PostLogPanel, DiscordView.
- Places, settings: InvoicesPanel, ConsentsPanel, ExportPanel, RequestsPanel, AdSchedulerView, InvitesPanel, InboundFields, TokensTable, OutboundDeliveriesCard.
- Places, admin: WebhookDeliveriesTable, ScheduledJobsTable, AuditTable, ChannelModerationPanel, ChannelDispatchPanel, AdminEventReplayView, ChannelConnectionsTable, TenantActions, ProviderCredentialRow, ChannelRunsTable, RunDetailSheet, TenantUsageTable, SupportActivityPanels, SupportPersonPanels, AdminSoundClipPayloadEditor, AdminContentView.
- Places, build: EventResponseTestResult, FailedRunDialog, EditorTestRunResult, PickListRow, and the terms on commands and pick lists.
- Places, other: SpamSettingsForm (a work item ID), ListPanel (search hints cut off), and small text faults on VTube Studio, white-label bot and features.
- Shared fix: one `labelOr` helper: the translated word, else a readable form. One shared "who may use this" select with translated role names. Use `useProviderName` and `useWordsFor`. One term for each thing.
- Places, raw values, second check: RunStatus, RunFailureKind, PlatformBuiltinReplyDefaults, PlatformEventResponseDefaults, ProfileData, ProfileOverview (color as a code), ChannelVoicePanel (en-US, and not the user's language first), AdminAccessView (platform-super-admin).
- Places, two names for one thing: "Access (IAM)" and "Access", "Random Responses" and "Pick a list", "TreatStream" and "Treatstream", "Custom Bot" and "White-label bot".
- Places, words: the "Prediction" button on polls (Home says "Start a prediction"), capitals and long dashes on features, the cut-off "Operator" hint in AuditFilters.
- Places, said twice: "Ban here" on federation, the title on pipelines, "10 of 10 tags" on stream.
- More principles: A6, F3, G27, I2, N14, N20, N21, N23.
- Source findings: live-18, build-16, build-23, sound-07, sound-31, settings-09, admin-12, admin-17, rendered-28, rendered-44, rendered-52, rest-11, pic1-31, pic1-34, pic1-35, pic2-20, pic2-21, pic2-29, pic2-34.

### UI-31. Motion does not follow the user's setting

- Severity: Medium.
- Principles: E6, K23, L3, L4, L5, L7, L8, L14, L17, O1, O9, O16, V12.
- What happens: the page says it follows the computer setting for less motion. It does not. On the home page three parts move without a pause button.
- Cause: the reduce motion styles listen only to the in-app switch. Motion times are raw values.
- Places, kit: 13 overlay files, Skeleton, Spinner, Sonner, Button, Badge, Progress, Switch, TabsTrigger, DrawerContent, SheetContent, Sidebar.
- Places, shell: FoldedSection, DashboardSidebar.
- Places, home page: FeatureLineup, TickerBand, RealScreen, BrandHero.
- Shared fix: apply the block in `readability.css` also for the computer setting. Use named properties in place of "animate everything". Add time, easing and layer tokens. Add one pause control for the home page movers.
- Source findings: kit-10, kit-16, shell-23, shell-43, public-04.

### UI-32. A page does not tell keyboard and screen reader users where it starts

- Severity: Medium.
- Principles: A4, H24, I6, K5, O7, O9, O10, O12.
- What happens: each page has the same browser title. There is no "Skip to content" link. In setup, the content changes under the same button without a word.
- Cause: the layouts have no skip link, and the router sets one fixed title on purpose.
- Places: DashboardLayout, ViewerLayout, PopoutLayout, HomeView with HomeHeader, LoginGate, SetupView, `siteTitle.ts`.
- Shared fix: one skip link and one main target per layout. The title is the page heading plus the product name. After a step change, move the focus to the new heading. The closed sign-in page uses the same frame as the open one.
- Source findings: shell-06, public-13, public-14, public-20, rendered-17.

### UI-33. Pages jump while they load

- Severity: Medium.
- Principles: G2, G3, G4, G6, L8, M4, M5.
- What happens: content moves under the pointer. Admin content moves .211, admin access .161, Discord .132 and OBS .097. Good is under .1.
- Cause: each panel shows the same three bars after 150 milliseconds, whatever comes later. The Shield button appears late.
- Places: PanelCard, ShieldToggle, AdminContentView, AdminAccessView, DiscordView, ObsView.
- Shared fix: PanelCard takes a number of rows and waits 300 milliseconds. Reserve the place of the Shield button.
- Source findings: shell-29, shell-30, live-26, build-21, rendered-29.

### UI-34. Small text and too many fonts

- Severity: Medium.
- Principles: C1, C2, C3, C18, M6, M10, O2, S7.
- What happens: on an iPhone the page zooms when a picker opens, because its search box is 14 pixels. Some reading text is 12 pixels.
- Cause: CommandInput missed the phone size. Pages choose the small size by hand.
- Places: CommandInput (7 users), RuleEditor, music HistoryPanel, ThanksPanel, VoicesTab, MediaShareQueueSection. EmbedPreview copies Discord and may stay.
- Fonts: the kit loads Inter, Plus Jakarta Sans and Geist, plus a code font.
- Shared fix: the search box is 16 pixels on a phone and has a name. Reading text is 14 pixels or more. The number of fonts is a choice for Stoney.
- Buttons and the viewer menu use another typeface than the text beside them. It is part of the same choice for Stoney.
- Source findings: kit-18, kit-27, sound-24, pic1-36.

### UI-35. The same thing is built twice, and the catalog does not show it

- Severity: Medium.
- Principles: A14, B8, B12, B14, B15, D23, E1, E2, E8, F7, F20, O4, O20, O21, Q4, Q26, V1, V11, V12, V14.
- What happens: cards, dots, sheets and settings rows differ a little per page. Faults in shared parts stay unseen.
- Cause: copies in pages instead of shared parts. The catalog shows 6 of 41 kit families. 57 kit files have no user.
- Places, copies: ConnectionsPanel (dots), YouTubeMembers (padding), LiveRolePanel, NotifyRoleEditor and RuleEditor (switch box), DiscordView (two sheets), AdSchedulerView and SpamDefenseView (cards), PlanPanel, ResourceLimitsView and TiersPanel (plan rows), BillingTiersPanel (a plain checkbox), SettingGroup and OverlaySettingField (two form builders).
- Places, lines: PageHeader with DashboardLayout and PanelCard. Row lines on tts, trust, escalation and federation.
- Places, kit: CatalogView and the 57 files without a user.
- Shared fix: replace each copy with the shared part when its page is touched. Add a Controls tab to the catalog with every control in every state. Delete unused kit files after a fresh check.
- Places, second check: AdminContentView (own create button, without PageCreateButton), ConnectionsPanel (the dot is left for platforms and right for services), BasicsView, EngagementView and spam defense (numbers at the left, while NumberRow puts them at the right). More principle: J10.
- Source findings: kit-12, kit-17, shell-25, shell-26, shell-34, sound-08, sound-19, settings-12, settings-13, admin-16, public-24, rendered-49, pic1-26, pic1-29, pic2-18.

### UI-36. Cards, rows and links do not act as they look

- Severity: Low.
- Principles: A14, F6, F8, F9, N12, Q9.
- What happens: a tap on a channel name does nothing; only the small button works. Back links cannot open in a new tab. A payment button leaves the app without a hint.
- Places: DiscordView, SupporterSourcesView, MusicView, MediaShareQueueRow, MyChannelsView, BackLink, PlanPanel, TiersPanel, InvoicesPanel.
- Shared fix: the whole row opens its item, as ResourceList does. BackLink is a real link. Outside links show an icon and name the site.
- Source findings: shell-32, sound-21, settings-21, public-18.

The next entries come from the second check. They are numbered after the first list, not placed by harm.

### UI-37. On a phone, a row of buttons makes the page wider than the screen

- Severity: High.
- Principles: A9, F2, F8, H1, H15, S1.
- What happens: OBS is 570 pixels wide and Overlays is 498, on a screen of 390. The bottom navigation and "New overlay" are off the screen. In the pipeline editor, Save is fully outside, and the step drawer hides two switches.
- Cause: PageHeader tells the buttons on a phone never to wrap and never to shrink. The tool row in WorkbenchView does the same. The step drawer is placed against the page that is too wide.
- Places: PageHeader (seen on ObsView and OverlaysView), WorkbenchView.
- Shared fix: let the actions wrap on a phone. Keep Save and Test run in a bar at the bottom. Make the step drawer full width. Add a test at 390 wide: no page is wider than the screen.
- The pipeline editor part goes to the pipeline editor inventory. PageHeader is fixed here.
- Source findings: phone-01, phone-02, phone-03.

### UI-38. On a phone, heads and bars take the space of the content

- Severity: Medium.
- Principles: A14, A17, B4, B7, H1, N3, N9, S1.
- What happens: list pages use 290 to 375 of 844 pixels before the first row. The title stands twice. On an open command, the bottom bars take 228 pixels, and "New command" is brighter than Save.
- Cause: the shared list page keeps its desktop parts and stacks them.
- Places, two titles and a line each for sort, search and count: ListPanel, on 12 list pages.
- Places, stacked bars: CommandEditor with PageActionFooter, VoiceListenerHeader (233 pixels).
- Places, search box with a fixed width, so its hint is cut off: ListPanel, on commands, random responses and voice triggers.
- Places, smaller: PipelinesView (the sort direction button is partly off the screen), VTube Studio (the status is cut off), SpamDefenseView (text touches the edge), HomeView (one panel at a time, with no sign of news in the others).
- Shared fix: on a phone, hide the second title, put a full-width search beside one sort button, and hide the "New" bar while an item is open.
- Source findings: phone-08, phone-09, phone-15, phone-16, phone-17, phone-18, phone-19.

### UI-39. Text in a panel does not line up with its own heading

- Severity: Medium.
- Principles: A8, A14, B8, B10.
- What happens: row names start 8 pixels to the left of the heading. Group headings start at 297, 301 or 309 pixels, depending on the page. Panels look crooked.
- Cause: PanelCard gives its head 16 pixels of side space and its body 8. Each row or page adds the rest by hand, or not at all.
- Places: EventSub health, games (also UI-P10), admin content, commands, economy, viewer account, home, BasicsView, FeaturesView, EngagementView, ShoutoutsView, ResourceLimitsView. The page intro is inside the card on some settings pages and above it on others.
- Shared fix: set the side space once, in the panel body. Use one shared group heading and one place for the intro.
- Source findings: pic1-05, pic2-17.

### UI-40. Rows, fields and text have no maximum width

- Severity: Medium.
- Principles: B4, B7, B11, C4, G26, H9, N3, N5, O18, P5, Q8, U5.
- What happens: on a wide screen a name stands at the far left and its switch about 1,000 pixels to the right. The eye can land on the wrong row. A field for a two-digit number is 615 pixels wide. Help text runs to 175 characters a line.
- Cause: page and row parts fill the space, and no rule sets a limit.
- Places, rows: AdminAccessView, AdminContentView, AdminPlatformDefaultsView, AdminDataRequestsView, AdminSystemView, GamesView, EventsView, FederationView, EscalationView, BlockedTermsView.
- Places, fields: AdSchedulerView, VtsConnectionPanel. The opposite on BasicsView: the time zone is cut off beside much empty space.
- Places, text: FeaturesView, ShoutoutsView, SpamDefenseView, admin spam defaults, and the license text on admin pages. The license text itself must stay.
- Shared fix: settings pages get one column of about 800 pixels. Number fields use NumberRow. Help text stops at about 70 characters a line, with one short sentence in view.
- Source findings: pic1-06, pic1-22, pic2-07, pic2-08, pic2-25.

### UI-41. The sort control is too loud and not clear

- Severity: Medium.
- Principles: A14, A17, B3, B4, F21, J11, N18, Q2, Q4, Q9.
- What happens: the sort choice and the view tabs look the same and stand side by side. The user cannot see which one changes the content. Some lists sort on a value that they do not show.
- Cause: ListSort is built on the same part as the tabs, and each page places it alone.
- Places, beside tabs: channel points, commands, giveaways, overlays, people, scripts, timers, webhooks.
- Places, pills that repeat the table heads: TenantsTable, AuditTable, TenantUsageTable.
- Places, for zero or one row: admin feature flags, admin support, giveaways, viewer account, and the pipeline page.
- Places, hidden value: PipelinesView (last run and most used are hidden when a row has a description), PollHistoryCard ("Most votes", but no votes shown).
- Shared fix: tabs first, at the left. Sort is one quiet menu in the list head, from two rows up. Tables sort by their heads. Each row shows the value it is sorted by.
- Source findings: pic1-08, pic1-10, pic1-24, pic2-04, pic2-09.

### UI-42. Page, card and row have almost the same gray

- Severity: Medium.
- Principles: B12, D21, E4.
- What happens: the steps between page, card and row are 1.07 and 1.11 to 1. On a poor screen the groups melt together. A card with one switch is a box in a box in a box.
- Cause: the surface tokens in `tokens.css` are too close, and a card always puts its rows in an inner box.
- Places: all pages. Clearest on federation, channel management, shoutouts, guest star, admin overview and admin access.
- Shared fix: one clearer step between page and card. A card with one row drops the inner box.
- Source findings: pic1-25, pic2-06.

### UI-43. Section titles are quieter than the rows below them

- Severity: Medium.
- Principles: A1, A2, A3, A8.
- What happens: on AutoMod, Escalation and Trust policy the section titles are gray and the row names are white, so no section leads. The delete and erase cards have the faintest titles on their pages, which hides the risk.
- Cause: these pages use `tier="quiet"` on PanelCard. That tier is meant for status that the eye may skip.
- Places: AutomodView, TwitchAutomodPanel, PolicyPanel, LadderPanel, TrustGroupPanel, ChannelManagementView, ErasePanel.
- Shared fix: the normal tier for settings and danger cards. Keep the quiet tier for status only.
- Source findings: pic2-03.

## Part 3. What stays special to one page

### UI-P01. Dashboard frame

- Severity: Medium. Principles: A12, I5, I13.
- The Act as and View as banners look like normal page parts. An admin can forget whose channel it is. Fix: the warning color in ActAsExit and ViewAsBanner.
- The addresses for viewer chat, settings billing and admin billing send the user to home without a word. Fix: say why, or show the not-found page.
- Source findings: shell-16, rendered-18.

### UI-P02. Home

- Severity: Low. Principles: B7, B11, G26, K10.
- A denied message is sent after 6 seconds. A refresh in that time loses the deny. Fix: send it when the page closes.
- Two boxes are nearly empty, and the YouTube quota text is cut off. Fix: size by content and add the full text.
- The two largest places at the top go to empty boxes. Three empty panels fill most of OBS too. Fix: one line for an empty box, so content moves up.
- Source findings: shell-28, rendered-51, pic1-32.

### UI-P03. Chat

- Severity: Medium. Principles: F25, I13, I14, K20, N16, O9.
- The feed has no day line. Fix: a date line between days.
- Escape closes a menu and also drops the chosen chatter. Fix: ignore Escape when a popup is open.
- Lockdown and chat modes work for Twitch only, and the page does not say it. Fix: name the platform.
- The bar has six equal buttons and a search box. Setup tools are as loud as daily tools. Fix: keep the two daily tools, and put the rest in one menu. More principles: A1, Q5.
- Source findings: live-21, live-25, rendered-24, pic1-15.

### UI-P04. Viewer chat and external chat

- Severity: Medium. Principles: G18, G19, N18.
- Viewer chat opens at the oldest message. Fix: a fixed height, and start at the end.
- External chat shows three states at once. Fix: show the error alone, with Try again.
- The popout chat has four icons without words, also in a wide window. Fix: show the words when there is room.
- Source findings: rendered-11, rendered-35, pic2-31.

### UI-P05. OBS

- Severity: Medium. Principles: A17, N3.
- The page gives the bridge status twice and a bar of zeros while offline. Fix: hide the bar when offline, and say why "Add overlays to OBS" is off.
- Source findings: rendered-33.

### UI-P06. VTube Studio

- Severity: Medium. Principles: A9, B4, G23, Q2, Q5, Q8.
- Each hotkey needs a list and then a button. Fix: one button per hotkey, as on the OBS page. Ask before a model loads.
- The page does not show the first step. Save is bright with nothing changed, while Authorize is quiet beside "Not approved yet". Fix: Authorize is the main button until it is approved. Put the explanation above the event boxes.
- Source findings: live-23, pic2-13.

### UI-P07. Analytics

- Severity: High. Principles: E9, T8, T12.
- Both overview charts cut off the dates: 220 of 272 pixels show. Fix: let the panel grow to the chart. Files: ChartPanel, AnalyticsOverview.
- Follows bars are near white and Chatters bars are gray, but the shade means nothing. Fix: one color for charts with one series.
- Source findings: rendered-09, pic1-28.

### UI-P08. Commands

- Severity: Medium. Principles: K13, N19, Q17.
- Two of six starter cards go live with a fake link. Fix: create starters switched off, or ask for the link first.
- "Repeats ..." uses the gray dot that means "off", and pushes the use count to a second line. Fix: plain gray text without a dot.
- Source findings: build-05, pic1-30.

### UI-P09. Pick lists

- Severity: Medium. Principles: K11, K13, N19, Q17.
- A rename breaks replies that use the old name, without a warning. Fix: a warning line in RenameControl.
- The delete question counts pipeline steps only, not replies. Fix: let the server also search the replies.
- Source findings: build-04, build-32.

### UI-P10. Games

- Severity: Medium. Principles: G24, N8.
- The list says "1 to 0 players". Zero means no limit. Fix: "1 player or more". Also fix the 8 pixel offset and the repeated "Settled".
- Source findings: rendered-25.

### UI-P11. Code editor

- Severity: Medium. Principles: K17, K18, K19, N11, Q2.
- Saved versions show a number only. Fix: add the date, which the server already sends.
- The console jumps down while the user reads. Fix: follow only when the list is at the end.
- Source findings: build-25, build-29.

### UI-P12. Sounds

- Severity: High. Principles: A17, E13, H49, H50, K1, Q2, W5.
- The streamer sets a volume and can never hear the clip. Fix: a play button in the row, the editor and the add dialog. The server already sends a preview address.
- The upload has no drop place and shows no size or length. Length shows as 186.7 seconds. Fix: a drop place, one summary line, and "3:07".
- Source findings: sound-01, sound-23, rendered-45.

### UI-P13. Music

- Severity: High. Principles: K1, S1.
- Previous, seek, shuffle, repeat and volume do nothing. The server has the calls; the page never uses them. Confirmed in MusicView: it listens only to pause, resume and skip. Fix: five calls in `api/music.ts` and five listeners.
- "Choose a device" stands in the Request queue panel. A user with silent music looks at the player first. Fix: move it to the Now playing card. More principle: B4.
- The bars in "Thanks for the music" end at different places, so lengths cannot be compared. Fix: a fixed width for the number. More principle: T3.
- Source findings: sound-25, pic1-20, pic1-27.

### UI-P14. Media share

- Severity: Medium. Principles: G12, G14, J21, K19, N8, Q5.
- The seek thumb moves while the user holds it. Fix: copy the separate seek value of the music player.
- The Queue panel shows only History, and nothing says that no clip is waiting. Fix: the line "Nothing is waiting" above History. File: MediaShareView.
- Each old clip has "Replay" and "Play now", and nothing says how they differ. Fix: keep "Play again", and put the rest in a menu. File: MediaShareQueueRow.
- Source findings: sound-28, pic1-13, pic1-14.

### UI-P15. Giveaways and other number forms

- Severity: Medium. Principles: B16, H9, O14, P5, S1.
- Grids with three or four columns do not change on a phone. Files: GiveawayFields, SoundClipAddDialog. Fix: fewer columns on a small screen.
- Number boxes are as wide as the page. Files: GiveawayFields, CatalogFields, RuleDialog, SoundClipAddDialog, SoundClipEditor. Fix: a short fixed width.
- Source findings: sound-13, sound-32.

### UI-P16. Lists with moving rows

- Severity: Low. Principles: O9.
- After a remove or a move, the focus can land on another row. Files: RuleEditor, BudgetPanel, MusicView. Fix: a fixed ID per row.
- Source findings: sound-17.

### UI-P17. Economy

- Severity: Medium. Principles: B10, E20, H35.
- Fields do not line up, and Save is on without a change. Fix: line up the inputs, and use the save bar of UI-17.
- Icons need an image address. Files: CurrencyPanel, JarFields, CatalogFields. Fix: the asset picker or an upload.
- Source findings: rendered-34, sound-18.

### UI-P18. Channel points

- Severity: Low. Principles: A17, J18.
- The list repeats "Off" beside the switch and hides the last 4 of 14 rewards. Fix: the switch only, and show all under 20.
- Source findings: rendered-46.

### UI-P19. Webhooks

- Severity: High. Principles: G15, G23.
- With no approved host, the form to add the first host is hidden. A new channel cannot set up outbound webhooks. Confirmed: PanelCard shows the form only in the ready state. File: EgressAllowlistCard. Fix: put the form outside the list state, and test with zero hosts.
- Source findings: settings-24.

### UI-P20. Guest star

- Severity: Low. Principles: J21.
- Each guest row has six controls. Fix: move Move and Remove to a menu.
- Source findings: settings-23.

### UI-P21. Admin audit log

- Severity: High. Principles: A12, J4, K4, N18, V6.
- The log does not say who did it or on which channel. All 11 rows say "Employee". Files: AuditTable, also used in ChannelAuditPanel. Fix: show names, call the column "Target", and open the full reason in a detail row.
- Source findings: admin-01, rendered-14.

### UI-P22. Admin access

- Severity: High. Principles: N19.
- Three people have the same name, each with a Deactivate button. Fix: show the sign-in name and picture in the row and in the question.
- Source findings: rendered-04.

### UI-P23. Admin channel actions

- Severity: High. Principles: K4, K12, K13.
- "Break glass" stays on for the next access session. File: TenantActions. Fix: reset all three values when the dialog opens.
- Source findings: admin-23.

### UI-P24. Admin trust and safety, and support

- Severity: High. Principles: K4, K23.
- Each typed letter of the reason sends audited reads. Files: AdminTrustSafetyView, SupportPersonPicker, AdminSupportView. Fix: one "Open" button that sends the full reason.
- Trust and safety asks for two reasons on one screen, and says "State a reason to load the desk" three times. Fix: one reason, asked once. More principles: H17, N21, Q5.
- Source findings: admin-24, pic1-19.

### UI-P25. Admin billing

- Severity: Medium. Principles: H20, K4, K11, K13, R2.
- Saving a price can replace an old price without a word. Fix: show the old and the new price.
- A wrong limit line removes that limit for every channel on the plan. File: BillingTiersPanel. Fix: one row per limit, and list the changes in the question.
- Source findings: admin-21, admin-25.

### UI-P26. Admin platform bot

- Severity: Low. Principles: K6, K14, N9.
- A short network fault ends the reconnect with the wrong reason. There is no Cancel. Fix: keep trying, add Cancel, and use three separate texts.
- Source findings: admin-31.

### UI-P27. Admin system

- Severity: Medium. Principles: G26.
- The version shows a 40 character code that touches the next figure. Fix: 7 characters with a copy button, and "Disk space" in place of "disk".
- Source findings: rendered-37.

### UI-P28. Admin content

- Severity: Low. Principles: A20, N6.
- Each row repeats the same word. Fix: say what the command does.
- Source findings: rendered-43.

### UI-P29. Admin platform defaults

- Severity: Low. Principles: none named by ID.
- "Add a stream marker" stands twice with the same text. Fix: names that say what differs.
- Source findings: rendered-41.

### UI-P30. Admin event replay

- Severity: Low. Principles: B3, B4.
- Buttons touch the date fields, and Replay looks stronger than Count events, which comes first. Fix: a 16 pixel gap, and primary on the next step.
- Source findings: rendered-42.

### UI-P31. All admin lists

- Severity: Medium. Principles: A17, I4, I5, J6, J17, K4, N3.
- "Page 1 of 1" with two dead buttons stands under short and empty lists. File: AdminPager. Fix: hide it when there is one page.
- Page number and filters are not in the address. A reload loses them. Fix: keep them in the address.
- The license text stands in two or three lines on many pages. It must stay by project rule. Fix: one line in the admin frame with a link.
- Source findings: admin-20, rendered-39, pic1-09.

### UI-P32. Public home page

- Severity: Low. This is a choice for Stoney, not a fault. Principles: A1, A9, A12, A13, A16, D1, V13.
- The page is loud on purpose, by the brief of 2026-12-09. It breaks the rule of one quiet accent. Change nothing until Stoney decides.
- Source findings: public-05.

### UI-P33. Sign in

- Severity: Medium. Principles: A1, A9, F2, N1, N2, N6, O4, O8, O9, Q5.
- The page says "Welcome" and makes "broadcaster" the main choice for all. Fix: "Sign in to NomNomzBot" and three plain role rows.
- The bot chooser looks like a radio list, but arrow keys do nothing. Fix: the shared RadioGroup.
- Source findings: public-03, public-36.

### UI-P34. Setup

- Severity: Low. Principles: G18, G19, H36, H38, H39, I5, K15.
- The wait for approval never ends, and errors are general. Fix: stop after a time, offer Try again, and show the reason.
- The browser Back button leaves setup, and a reload starts at step 1. Fix: keep the step in the address, and link each row of the summary.
- Source findings: public-19, public-37.

### UI-P35. Forbidden page

- Severity: Low. Principles: G23, N6.
- The button always says "Back to Dashboard", also when it goes elsewhere. Fix: name the real target.
- Source findings: public-15.

### UI-P36. Pages that are not ready

- Severity: Medium. Principles: A17, I7.
- Four of seven viewer tabs, plus library and gallery, say only "Coming soon". Fix: hide them until they work.
- Source findings: rendered-36.

### UI-P37. Overlays

- Severity: Medium. Principles: F2, F11, H4, N6, Q5, Q7, Q18.
- "New overlay" opens on the path for developers and asks for a code language. Fix: open on the ready-made list. "Start blank" is the second choice.
- Source findings: public-07.

### UI-P38. On-stream widgets

- Severity: Medium. Principles: K21, K22, K23, L14, L16, L19, N15, N17, P11, P12, P13, W1, W2, W4, W5, Y1, Y2.
- The Stage widget has no limit on flashes. Fix: at most one flash per second, and a softer red. Files: stage, StageEffectAction.
- Alert queues have no limit. 50 follows play for 5 minutes. Fix: group them and drop old ones. Files: alerts, redemption_alert.
- All text on stream is English. Fix: a language setting that follows the channel.
- The drop game has no volume. Fix: use the master volume, and add a mute to the mix panel.
- The edge distance is 4 pixels in 19 of 20 widgets that have the setting. Test on the real player first.
- Source findings: public-02, public-08, public-09, public-10, public-23.

### UI-P39. Small kit parts

- Severity: Low. Principles: C24, F10, F13, J9, J10, J12, K11, K13, O9.
- A wide table cannot scroll by keyboard, and has no option for number columns. File: Table.
- The catalog code editor can save over a real script. Development builds only. File: CatalogCodeEditor.
- The active menu item changes its letter weight. File: `sidebar/index.ts`.
- A disabled picker row looks enabled. File: CommandItem.
- Source findings: kit-19, kit-20, kit-23, kit-29.

### UI-P40. Hand over to the visual editor inventory

- Severity: High. Principles: A10, D11, E19, F2, I6, N13, S1, S13.
- The visual editor says in small text that changes are not saved. A user can lose a scene. This document does not plan the fix. The visual editor inventory owns it.
- On a phone it does not work: the canvas is not in view, and Close is off the screen at 657 pixels. Fix: canvas first, with Layers and Inspector as drawers. Until then: "Open this on a larger screen", with a way back.
- Hidden layers are hard to read, 3.87 to 1. A small gray label stands straight on the video. "Click a layer" does not fit touch.
- Source findings: rendered-08, phone-04, pic2-32.

### UI-P41. Events, and the event list on Home

- Severity: Medium. Principles: A20, G22, K4, K17, N6, N19.
- "Last stream" also lists events from the three days after that stream. Fix: stop at the end of the stream, or call it "Since your last stream". Files: HappeningPanel, EventsView.
- Some rows do not say who or what: "Shoutout sent", "Poll ended". One shoutout takes several rows. Fix: name the person or the poll, and join the parts. File: ActivityRows.
- Source findings: pic1-02, pic1-03.

### UI-P42. Admin feature flags

- Severity: Medium. Principles: G22, N8, N18.
- A flag says "Off" and beside it "100% of channels, 2 overrides". The admin cannot tell who has the feature. File: AdminFeatureFlagsView. Fix: one sentence, such as "Off, except for 2 channels".
- Source findings: pic1-04.

### UI-P43. Viewer pages

- Severity: Medium. Principles: A1, A9, A14, B10, C21, J1, Q5.
- The first page shows a large empty message, then 37 equal channel pills without picture or live sign. Fix: live channels first, with a picture, and a search in the list. File: MyChannelsView.
- Words stand in the big number style: "Not subscribed on Twitch" takes three lines. Fix: the three word facts as one text line. Files: StatTile, MeView.
- The title jumps 13 pixels between tabs, and the chat tab has a dashboard header with a "Live" crumb. Fix: put all viewer tabs in ViewerPage. Files: ExternalChatView, ComingSoonView.
- Source findings: pic1-16, pic1-17, pic1-18.

### UI-P44. Admin tenants

- Severity: Low. Principles: A17, C16, Q4.
- Name, login and even the initials are underlined, and an equal name stands twice. This page counts 55 and Overview counts 53, with no word why. Files: TenantsTable, TenantIdentity. Fix: underline the name only, hide an equal login, and say what is counted.
- Source findings: pic1-23.

### UI-P45. Scripts

- Severity: Low. Principles: J4.
- The filters say All 23, On 22, Off 0. The missing one is a library, which has no switch. File: ScriptsView. Fix: add a "Libraries 1" filter.
- Source findings: pic2-22.

### UI-P46. Spam defense order

- Severity: Low. Principles: A5.
- The first switch is about other channels. The main switch for your own channel comes second, and the intro stands after the first card. File: SpamDefenseView. Fix: intro, main switch, and the other channels last.
- Source findings: pic2-28.

### UI-P47. Team list on permissions

- Severity: Low. Principles: N6.
- The list shows login names in lower case, without pictures. The bot is in it, with a delete button. What that button does to the bot was not tested. File: TeamRolesPanel. Fix: display name and picture, and no delete button for the bot.
- Source findings: pic2-35.

## Part 4. What is good and must not break

### Frame and lists

- No page scrolls sideways at 1600 wide. No text was under 12 pixels in that check.
- Most pages show content in under 0.6 seconds after a click.
- Lists have loading, empty, no-match and error states with Try again through PanelCard, ListPanel and ResourceList.
- The whole row opens its item in ResourceList and People.
- The open row stays in the page address on list pages.
- Tables become cards on a phone.
- A refused optimistic save goes to the error inbox.

### Safety

- Stop stream, ban, clear chat, mass ban, raid and delete segment all ask first and name the effect.
- Channel reset and channel delete need the typed channel name.
- Delete questions name what else breaks.
- Admin tier, flag, publish and default changes show how many channels they touch.
- Key rotation fields are hidden and cleared on close.
- The webhook secret dialog cannot close by a stray click.
- Script tests are dry runs and say so.
- The code editor warns before unsaved work is lost.

### Live work

- The chat feed keeps its place when the user scrolls up, and counts new lines.
- A failed chat message keeps its text.
- OBS status always has words beside the dot.
- The music "Allow" action has Undo.
- The music and giveaway pages mark only the next step as primary.

### Look and access

- The press area grows to 44 pixels on touch for separate controls.
- The text in inputs is 16 pixels on a phone, except in the picker search box. Their height is not right yet, see UI-19.
- At 390 wide, 30 of 34 pages do not scroll sideways and cut nothing off at page level. OBS, Overlays, the open pipeline and the visual editor do (UI-37, UI-P40).
- No text is under 12 pixels on a phone.
- On most list pages on a phone, the main button is wide and in reach of the thumb. An open item hides the list and shows "Back to the list".
- Status always has a word beside its color.
- Normal gray text passes contrast easily, 7.76 to 9.21 to 1.
- The privacy policy has a good line length of about 80 characters.
- Corners inside corners fit in tabs, menus and RowGroup.
- Ghost buttons have a thin edge and no underline. Stoney asked for this.
- Focus returns to the button after a dialog closes.
- Charts have a one-line summary and a hidden table.
- Page files have no raw colors, except deliberate cases such as preview backgrounds and the home page.
- All 554 fixed text keys in the shell exist in English and Dutch.

### Pages

- Escalation and Trust policy show the default beside each value.
- Your data and Channel management explain an action before it runs.
- The not-found and forbidden pages give one clear way back.
- The license marker on hosted pages must stay.
- Widget IDs must stay the same.

## Part 5. Fix waves

Rules for all waves:

- One lane owns a file in a wave. No other lane edits it.
- Shared files change in wave 1 only. A page lane that needs more asks the owner of the shared file.
- A page folder is opened once. Its lane applies every entry that names it.
- Each page lane also owns the language files in its own folder and the API file that only its page uses.
- New shared props are optional, so old pages keep working until their wave.
- UI-24 applies to every page lane: move short hints into view when a form is open anyway.
- The visual editor entry, UI-P40, is in no wave here. Its own inventory plans it.
- The pipeline pages are in no lane here either. Their parts of UI-37, UI-38 and UI-41 go to the pipeline editor inventory.
- Each fix starts with a test that fails.

### Wave 1. Shared parts

Lane 1A goes first. Then 1B, 1C and 1D run side by side. Lane 1E can start at once, because it touches only the server and its generated types.

Lane 1A, behavior:

- Owns: `dashboard/src/composables`, `dashboard/src/lib`, `dashboard/src/router`, `dashboard/src/i18n/locales`, and these shared API files: `queryClient.ts`, `permissions.ts`, `community.ts`.
- Builds: the mutation safety net, `useUnsavedGuard`, the shared draft rule, `useCopy`, the number field rule, `formatMoney`, `labelOr`, page titles and sort words.
- Serves: UI-01, UI-03, UI-04, UI-08, UI-09, UI-15, UI-28, UI-29, UI-30, UI-32, UI-P01.

Lane 1B, kit and styles:

- Owns: `dashboard/src/styles`, `dashboard/src/components/ui`, `dashboard/src/views/dashboard/catalog`, `dashboard/vite-plugins/designerIcons.ts`, `dashboard/index.html`.
- Do first: the field focus rule, the Button reason, busy state and one off look, the dialog height, the touch rows, the field height on touch.
- Then: the step between page and card gray, and the edge color of radio, field and text area.
- Serves: UI-07, UI-14, UI-15, UI-19, UI-22, UI-24, UI-25, UI-26, UI-27, UI-31, UI-34, UI-35, UI-42, UI-P39.
- Delete unused kit files last.

Lane 1C, shared page parts:

- Owns: `dashboard/src/components/layout` without its `profile` folder, and `dashboard/src/components/spam`.
- Also owns the move of PersonPicker, with its import lines in the permissions folder.
- Do first: PageHeader wrap on a phone (UI-37, one small fix for two broken pages), ConfirmDialog error line, FormDialog guard, DetailEditorPane guard, PanelCard (side space, footer), ReadOnlyScope.
- Then: save bar, SecretOnceDialog, channel picker, ListDetail, ListPanel on a phone, ListSort with PageTabs, NumberRow, RowText width, PageCreateButton reason, TargetPicker, ReplyModeField, TemplateField, HelperPanel, KeyValueList, VirtualList, RegrantStatus, InlineFlow, DurationInput, UserName, DateTime, StatusBadge, BackLink, RenameControl, ChartPanel, StatTile.
- Serves: UI-01, UI-02, UI-03, UI-04, UI-05, UI-06, UI-08, UI-09, UI-13, UI-14, UI-15, UI-16, UI-17, UI-20, UI-22, UI-26, UI-29, UI-30, UI-32, UI-33, UI-35, UI-36, UI-37, UI-38, UI-39, UI-40, UI-41, UI-42, UI-P07, UI-P09, UI-P43.

Lane 1D, layouts:

- Owns: `dashboard/src/layouts`, `dashboard/src/App.vue`, `dashboard/src/SiteApp.vue`.
- Adds from the second check: short bar names, the More menu on the marked row, "Find a setting", a Help entry, the words of the Shield button, and the failed state of the channel search.
- Serves: UI-05, UI-11, UI-12, UI-21, UI-22, UI-26, UI-31, UI-32, UI-33, UI-P01, UI-P04.

Lane 1E, server:

- Owns: `server/` and the generated `dashboard/src/api/schema.d.ts`.
- Does: sort, filter, totals and search for lists. One health count. Names in the audit log. Pick list check in replies. New widget field types with a change of saved values. The usage meter check. Widget files and the Stage limit.
- Serves: UI-06, UI-09, UI-10, UI-P09, UI-P21, UI-P38.

### Wave 2. Pages with risk on a live stream

Start after wave 1. The lanes can run side by side.

- Lane 2A, home, events and polls. Folders: `home`, `events`, `polls`. Entries: UI-01, UI-02, UI-05, UI-10, UI-12, UI-15, UI-21, UI-22, UI-25, UI-26, UI-27, UI-28, UI-29, UI-30, UI-35, UI-38, UI-39, UI-40, UI-41, UI-P02, UI-P41.
- Lane 2B, chat. Folder: `chat`. Entries: UI-02, UI-05, UI-12, UI-13, UI-14, UI-15, UI-17, UI-18, UI-19, UI-P03, UI-P04, UI-P43.
- Lane 2C, OBS and VTube Studio. Folders: `obs`, `vts`. Entries: UI-01, UI-02, UI-03, UI-05, UI-10, UI-13, UI-15, UI-17, UI-25, UI-28, UI-30, UI-33, UI-38, UI-40, UI-P02, UI-P05, UI-P06.
- Lane 2D, stream, quotes and timers. Folders: `stream`, `quotes`, `timers`. They share CategoryPicker. Entries: UI-01, UI-02, UI-03, UI-04, UI-14, UI-15, UI-17, UI-21, UI-23, UI-24, UI-25, UI-28, UI-29, UI-30, UI-41.
- Lane 2E, music, media share, sounds and speech. Folders: `music`, `media-share`, `sounds`, `tts`. They share the play button. Entries: UI-02, UI-04, UI-05, UI-12, UI-14, UI-16, UI-17, UI-19, UI-20, UI-22, UI-25, UI-29, UI-30, UI-34, UI-36, UI-P12, UI-P13, UI-P14, UI-P15, UI-P16.
- Lane 2F, event responses and code editor. Folders: `event-responses`, `components/code-editor`. Entries: UI-02, UI-03, UI-12, UI-17, UI-19, UI-22, UI-30, UI-P11.

### Wave 3. Settings and the other work pages

- Lane 3A, commands and the rest of build. Folders: `commands`, `scripts`, `picklists`, `voice-triggers`, `games`. Entries: UI-01, UI-02, UI-03, UI-05, UI-10, UI-12, UI-15, UI-16, UI-17, UI-21, UI-24, UI-28, UI-29, UI-30, UI-38, UI-39, UI-40, UI-41, UI-P08, UI-P09, UI-P10, UI-P45.
- Lane 3B, community money. Folders: `discord`, `supporters`, `channel-points`, `economy`, `giveaways`. Entries: UI-02, UI-04, UI-05, UI-06, UI-08, UI-14, UI-15, UI-16, UI-17, UI-19, UI-20, UI-21, UI-22, UI-23, UI-25, UI-29, UI-30, UI-33, UI-34, UI-35, UI-36, UI-39, UI-41, UI-P15, UI-P16, UI-P17, UI-P18.
- Lane 3C, people. Folders: `people`, `components/layout/profile`. Entries: UI-01, UI-02, UI-05, UI-09, UI-14, UI-18, UI-22, UI-25, UI-26, UI-29, UI-30, UI-35, UI-41.
- Lane 3D, settings drafts. Folders under `settings`: the root files, `components`, `ad-scheduler`, `automod`, `escalation`, `trust-policy`, `spam-defense`, `shoutouts`, `guest-star`. Entries: UI-02, UI-03, UI-04, UI-05, UI-06, UI-10, UI-11, UI-12, UI-13, UI-15, UI-16, UI-17, UI-20, UI-22, UI-24, UI-26, UI-28, UI-29, UI-30, UI-35, UI-38, UI-39, UI-40, UI-42, UI-43, UI-P20, UI-P46. Start with the ad scheduler route of UI-11: it is one line and a test.
- Lane 3E, settings lists and access. All other folders under `settings`. Entries: UI-02, UI-05, UI-08, UI-09, UI-10, UI-12, UI-13, UI-15, UI-16, UI-17, UI-18, UI-21, UI-22, UI-23, UI-27, UI-29, UI-30, UI-35, UI-36, UI-39, UI-40, UI-41, UI-42, UI-43, UI-P19, UI-P47. Start with UI-P19: it blocks a whole feature.
- Lane 3F, analytics. Folder: `analytics`. Entries: UI-12, UI-13, UI-27, UI-29, UI-P07.

### Wave 4. Admin, public and viewer pages

- Lane 4A, admin people and safety. These files in `admin`: access, audit, tenants, channel console, support, trust and safety, act as, and their components (TenantActions, TenantLimitsPanel and TenantMembersPanel too). Entries: UI-01, UI-02, UI-05, UI-06, UI-09, UI-13, UI-16, UI-22, UI-23, UI-25, UI-26, UI-29, UI-30, UI-33, UI-40, UI-41, UI-P21, UI-P22, UI-P23, UI-P24, UI-P44. Start with UI-P23: it is one small fix.
- Lane 4B, admin system and money. All other files in `admin`, with the shared admin list page, the pager and the admin language files. Entries: UI-01, UI-02, UI-03, UI-05, UI-06, UI-09, UI-10, UI-13, UI-15, UI-16, UI-23, UI-25, UI-27, UI-29, UI-30, UI-33, UI-35, UI-39, UI-40, UI-41, UI-P25, UI-P26, UI-P27, UI-P28, UI-P29, UI-P30, UI-P31, UI-P42.
- Lane 4A gives its new words to lane 4B, because both use one language file.
- Lane 4C, overlays. Folder: `overlays`. Entries: UI-02, UI-03, UI-05, UI-06, UI-08, UI-15, UI-17, UI-25, UI-27, UI-35, UI-37, UI-41, UI-P37. It needs the new widget field types from lane 1E.
- Lane 4D, public site and viewer pages. Folders: `views/site`, `views/viewer`, `scaffold`. Entries: UI-01, UI-05, UI-09, UI-10, UI-11, UI-14, UI-30, UI-31, UI-32, UI-36, UI-39, UI-41, UI-P33, UI-P34, UI-P35, UI-P36, UI-P43.

### Wave 5. Check on real screens

- Check the 34 pages at 390 wide again after the fixes.
- Check at 390 wide what was not seen yet: the pages that have a 1600 picture only, create dialogs, and the tabs after the first.
- Check with the keyboard open, in landscape, and while the channel is live.
- Check touch rows and the bottom bars on a real phone.
- Check the widget edge distance on the Twitch player, and the flashes with a flash test tool.
- Check the 123 principles that need interaction: press, type, tab through and wait.

### Choices for Stoney

- UI-P32: keep the home page loud, or calm it down.
- UI-26: build the light theme, or remove its unused tokens.
- UI-34: keep three font families, or go to two. This includes the separate typeface on buttons.
- UI-11: put Overview first in the admin menu, or keep the menu fully A to Z.

## Coverage

Coverage: 428 of 428 kept source finding IDs stand in exactly one entry, in 90 entries. 43 are shared causes and 47 are page entries.
The four new reports hold 109 findings. 107 are kept. 2 are dropped, rest-15 and rest-16, with the reason in Part 1.
