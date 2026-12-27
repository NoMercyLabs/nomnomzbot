# R2: REST route ledger (script-generated, one row per route)

Generated 2026-11-28 by `scratch-r0/rest-ledger.mjs` from `rest.json`. Id = controller domain + action method (draft; R7 renames). Kind is verb-based (a POST that reads shows as do). Other surface cells are not filled here: they come from the per-domain files and the R4 matrix. Columns: IAM = policies and action keys; Roles = role gates; D = destructive flag; A = anonymous.

## action_defaults_admin (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| action_defaults_admin.list | get | GET `admin/platform-defaults/actions` | platform:defaults:manage |  |  |  |
| action_defaults_admin.set | do | PUT `admin/platform-defaults/actions/{actionKey}` | platform:defaults:manage |  |  |  |
| action_defaults_admin.preview | get | GET `admin/platform-defaults/actions/{actionKey}/blast-radius` | platform:defaults:manage |  |  |  |

## action_permissions (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| action_permissions.matrix | get | GET `channels/{channelId}/action-permissions` | rbac:roles:read, roles:read |  |  |  |
| action_permissions.reset_override | do | DELETE `channels/{channelId}/action-permissions/{actionKey}` | rbac:roles:manage, roles:manage |  |  |  |
| action_permissions.set_override | do | PUT `channels/{channelId}/action-permissions/{actionKey}` | rbac:roles:manage, roles:manage |  |  |  |

## admin (23 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| admin.list_channels | get | GET `admin/channels` | tenant:read |  |  |  |
| admin.get_error_budget | get | GET `admin/error-budget` | iam:manage |  |  |  |
| admin.get_events | get | GET `admin/events` | iam:manage |  |  |  |
| admin.list_replayable_projections | get | GET `admin/eventstore/projections` | iam:manage |  |  |  |
| admin.execute_event_replay | do | POST `admin/eventstore/replay/execute` | iam:manage |  |  |  |
| admin.preview_event_replay | do | POST `admin/eventstore/replay/preview` | iam:manage |  |  |  |
| admin.get_event_sub_health | get | GET `admin/eventsub/health` | iam:manage |  |  |  |
| admin.get_health | get | GET `admin/health` | iam:manage |  |  |  |
| admin.list_scheduled_jobs | get | GET `admin/jobs` | iam:manage |  |  |  |
| admin.retry_scheduled_job | do | POST `admin/jobs/{taskId:guid}/retry` | iam:manage |  |  |  |
| admin.get_platform_bot_status | get | GET `admin/platform-bot` | platform:bot:manage |  |  |  |
| admin.start_platform_bot_reconnect | do | POST `admin/platform-bot/reconnect/device` | platform:bot:manage |  | Y |  |
| admin.poll_platform_bot_reconnect | do | POST `admin/platform-bot/reconnect/device/poll` | platform:bot:manage |  | Y |  |
| admin.preview_platform_bot_reconnect | get | GET `admin/platform-bot/reconnect/preview` | platform:bot:manage |  |  |  |
| admin.list_provider_credentials | get | GET `admin/providers` | iam:manage |  |  |  |
| admin.clear_provider_credential | do | DELETE `admin/providers/{provider}` | iam:manage |  | Y |  |
| admin.save_provider_credential | do | PUT `admin/providers/{provider}` | iam:manage |  |  |  |
| admin.rotate_encryption_key | do | POST `admin/security/rotate-encryption-key` | iam:manage |  |  |  |
| admin.get_admin_stats | get | GET `admin/stats` | platform:analytics:read |  |  |  |
| admin.get_system_health | get | GET `admin/system` | iam:manage |  |  |  |
| admin.list_tenant_usage | get | GET `admin/usage` | iam:manage |  |  |  |
| admin.list_webhook_deliveries | get | GET `admin/webhooks/deliveries` | iam:manage |  |  |  |
| admin.replay_webhook_delivery | do | POST `admin/webhooks/deliveries/{deliveryId:long}/replay` | iam:manage |  |  |  |

## admin_billing (17 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| admin_billing.grant_founder | do | POST `admin/billing/channels/{broadcasterId:guid}/grant-founder` | billing:write |  |  |  |
| admin_billing.grant_tier | do | POST `admin/billing/channels/{broadcasterId:guid}/grant-tier` | billing:write |  |  |  |
| admin_billing.issue_grant | do | POST `admin/billing/channels/{broadcasterId:guid}/grants` | billing:write |  |  |  |
| admin_billing.list_grants | get | GET `admin/billing/channels/{broadcasterId:guid}/grants` | billing:read |  |  |  |
| admin_billing.preview_grant | get | GET `admin/billing/channels/{broadcasterId:guid}/grants/preview` | billing:read |  |  |  |
| admin_billing.end_grant | do | POST `admin/billing/channels/{broadcasterId:guid}/grants/{grantId:guid}/end` | billing:write |  |  |  |
| admin_billing.list_invoices | get | GET `admin/billing/channels/{broadcasterId:guid}/invoices` | billing:read |  |  |  |
| admin_billing.create_invite | do | POST `admin/billing/invites` | billing:write |  |  |  |
| admin_billing.list_invites | get | GET `admin/billing/invites` | billing:read |  |  |  |
| admin_billing.revoke_invite | do | POST `admin/billing/invites/{inviteCodeId:guid}/revoke` | billing:write |  |  |  |
| admin_billing.refund_invoice | do | POST `admin/billing/invoices/{invoiceId:guid}/refund` | billing:refund |  |  |  |
| admin_billing.author_priced_unit | do | POST `admin/billing/priced-units` | billing:write |  |  |  |
| admin_billing.list_priced_units | get | GET `admin/billing/priced-units` | billing:read |  |  |  |
| admin_billing.create_tier | do | POST `admin/billing/tiers` | billing:write |  |  |  |
| admin_billing.list_tiers | get | GET `admin/billing/tiers` | billing:read |  |  |  |
| admin_billing.update_tier | do | PUT `admin/billing/tiers/{tierId:guid}` | billing:write |  |  |  |
| admin_billing.preview_tier_change | get | GET `admin/billing/tiers/{tierId:guid}/preview` | billing:read |  |  |  |

## admin_channel_diagnostics (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| admin_channel_diagnostics.get_diagnostics | get | GET `admin/channels/{broadcasterId:guid}/diagnostics` | tenant:read |  |  |  |
| admin_channel_diagnostics.get_run | get | GET `admin/channels/{broadcasterId:guid}/diagnostics/runs/{runId:long}` | tenant:read |  |  |  |

## admin_spam_defense (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| admin_spam_defense.get_defaults | get | GET `admin/spam-defense/defaults` | featureflag:write |  |  |  |
| admin_spam_defense.update_defaults | do | PUT `admin/spam-defense/defaults` | featureflag:write |  |  |  |

## admin_support (5 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| admin_support.search_people | get | GET `admin/support/people` | user:support:view |  |  |  |
| admin_support.get_person | get | GET `admin/support/people/{subjectUserId:guid}` | user:support:view |  |  |  |
| admin_support.get_person_history | get | GET `admin/support/people/{subjectUserId:guid}/history` | user:support:view |  |  |  |
| admin_support.get_tenant_commands | get | GET `admin/support/tenants/{channelId:guid}/commands` | user:support:view |  |  |  |
| admin_support.get_tenant_pipelines | get | GET `admin/support/tenants/{channelId:guid}/pipelines` | user:support:view |  |  |  |

## admin_trust_safety (8 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| admin_trust_safety.get_cross_tenant_signals | get | GET `admin/trust-safety/cross-tenant-signals` | trust-safety:review |  |  |  |
| admin_trust_safety.apply_network_block | do | POST `admin/trust-safety/network-blocks` | network:block:manage |  |  |  |
| admin_trust_safety.list_network_blocks | get | GET `admin/trust-safety/network-blocks` | network:block:manage |  |  |  |
| admin_trust_safety.preview_network_block | get | GET `admin/trust-safety/network-blocks/preview` | network:block:manage |  |  |  |
| admin_trust_safety.lift_network_block | do | POST `admin/trust-safety/network-blocks/{blockId:guid}/lift` | network:block:manage |  |  |  |
| admin_trust_safety.get_review_queue | get | GET `admin/trust-safety/review-queue` | trust-safety:review |  |  |  |
| admin_trust_safety.confirm | do | POST `admin/trust-safety/review-queue/{detectionId:guid}/confirm` | trust-safety:review |  |  |  |
| admin_trust_safety.overturn | do | POST `admin/trust-safety/review-queue/{detectionId:guid}/overturn` | trust-safety:review |  |  |  |

## analytics (14 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| analytics.get_channel_by_platform | get | GET `channels/{channelId:guid}/analytics/channel/by-platform` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.get_channel_chat_hours | get | GET `channels/{channelId:guid}/analytics/channel/chat-hours` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.get_monthly_chatters | get | GET `channels/{channelId:guid}/analytics/channel/monthly-chatters` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.get_channel_daily | get | GET `channels/{channelId:guid}/analytics/channel/daily` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.get_channel_summary | get | GET `channels/{channelId:guid}/analytics/channel/summary` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.get_top_commands | get | GET `channels/{channelId:guid}/analytics/channel/top-commands` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.get_top_viewers | get | GET `channels/{channelId:guid}/analytics/channel/top-viewers` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.list_streams | get | GET `channels/{channelId:guid}/analytics/streams` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.get_stream | get | GET `channels/{channelId:guid}/analytics/streams/{streamId}` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.list_viewers | get | GET `channels/{channelId:guid}/analytics/viewers` | rbac:analytics:viewer:read, analytics:viewer:read |  |  |  |
| analytics.get_viewer | get | GET `channels/{channelId:guid}/analytics/viewers/{viewerUserId:guid}` | (none) |  |  |  |
| analytics.get_viewer_engagement | get | GET `channels/{channelId:guid}/analytics/viewers/{viewerUserId:guid}/engagement` | (none) |  |  |  |
| analytics.set_viewer_opt_out | do | POST `channels/{channelId:guid}/analytics/viewers/{viewerUserId:guid}/opt-out` | (none) |  |  |  |
| analytics.get_viewer_streak | get | GET `channels/{channelId:guid}/analytics/viewers/{viewerUserId:guid}/streak` | (none) |  |  |  |
| analytics.get_you_tube_daily | get | GET `channels/{channelId:guid}/analytics/youtube/daily` | rbac:analytics:read, analytics:read |  |  |  |

## assets (6 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| assets.list | get | GET `assets` | rbac:sounds:read, sounds:read |  |  |  |
| assets.upload | do | POST `assets` | rbac:sounds:write, sounds:write |  |  |  |
| assets.serve_file | get | GET `assets/file/{channelId:guid}/{name}` | (anonymous) |  |  | Y |
| assets.delete | do | DELETE `assets/{id:guid}` | rbac:sounds:write, sounds:write |  | Y |  |
| assets.get | get | GET `assets/{id:guid}` | rbac:sounds:read, sounds:read |  |  |  |
| assets.get_delete_blast_radius | get | GET `assets/{id:guid}/blast-radius` | rbac:sounds:write, sounds:write |  | Y |  |

## audio_mix (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| audio_mix.get | get | GET `audio-mix` | rbac:sounds:read, sounds:read |  |  |  |
| audio_mix.update | do | PUT `audio-mix` | rbac:sounds:write, sounds:write |  |  |  |

## auth (28 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| auth.get_my_identities | get | GET `auth/identities` | (none) |  |  |  |
| auth.unlink_identity | do | DELETE `auth/identities/{identityId:guid}` | (none) |  |  |  |
| auth.set_primary_identity | do | POST `auth/identities/{identityId:guid}/primary` | (none) |  |  |  |
| auth.start_identity_link | do | POST `auth/identities/{provider}/link` | (none) |  |  |  |
| auth.poll_identity_link | do | POST `auth/identities/{provider}/link/poll` | (none) |  |  |  |
| auth.exit_impersonation | do | POST `auth/impersonation/exit` | (none) |  |  |  |
| auth.logout | do | POST `auth/logout` | (none) |  |  |  |
| auth.logout_all | do | POST `auth/logout/all` | (none) |  |  |  |
| auth.get_current_user | get | GET `auth/me` | (none) |  |  |  |
| auth.get_login_providers | get | GET `auth/providers` | (anonymous) |  |  | Y |
| auth.refresh_token | do | POST `auth/refresh` | (anonymous) |  |  | Y |
| auth.start_twitch_oauth | get | GET `auth/twitch` | (anonymous) |  |  | Y |
| auth.disconnect_bot | do | DELETE `auth/twitch/bot` | iam:manage |  |  |  |
| auth.start_bot_oauth | get | GET `auth/twitch/bot` | iam:manage |  |  |  |
| auth.start_bot_device_login | do | POST `auth/twitch/bot/device` | (anonymous) |  |  | Y |
| auth.poll_bot_device_login | do | POST `auth/twitch/bot/device/poll` | (anonymous) |  |  | Y |
| auth.get_bot_status | get | GET `auth/twitch/bot/status` | iam:manage |  |  |  |
| auth.exchange_code | do | POST `auth/twitch/callback` | (anonymous) |  |  | Y |
| auth.handle_twitch_callback | get | GET `auth/twitch/callback` | (anonymous) |  |  | Y |
| auth.start_channel_bot_device_login | do | POST `auth/twitch/channels/{channelId:guid}/bot/device` | rbac:integration:write, integration:write |  |  |  |
| auth.poll_channel_bot_device_login | do | POST `auth/twitch/channels/{channelId:guid}/bot/device/poll` | rbac:integration:write, integration:write |  |  |  |
| auth.start_twitch_device_login | do | POST `auth/twitch/device` | (anonymous) |  |  | Y |
| auth.poll_twitch_device_login | do | POST `auth/twitch/device/poll` | (anonymous) |  |  | Y |
| auth.exchange_web_login_code | do | POST `auth/web/exchange` | (anonymous) |  |  | Y |
| auth.start_external_authorize | get | GET `auth/{provider}/authorize` | (anonymous) |  |  | Y |
| auth.handle_external_callback | get | GET `auth/{provider}/callback` | (anonymous) |  |  | Y |
| auth.start_device_login | do | POST `auth/{provider}/device` | (anonymous) |  |  | Y |
| auth.poll_device_login | do | POST `auth/{provider}/device/poll` | (anonymous) |  |  | Y |

## automation_data (19 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| automation_data.send_chat | do | POST `automation/v1/chat` | (none) |  |  |  |
| automation_data.list_commands | get | GET `automation/v1/commands` | (none) |  |  |  |
| automation_data.get_event_history | get | GET `automation/v1/events/history` | (none) |  |  |  |
| automation_data.get_info | get | GET `automation/v1/info` | (none) |  |  |  |
| automation_data.invoke | do | POST `automation/v1/invoke` | (none) |  |  |  |
| automation_data.get_music_devices | get | GET `automation/v1/music/devices` | (none) |  |  |  |
| automation_data.get_now_playing | get | GET `automation/v1/music/now-playing` | (none) |  |  |  |
| automation_data.get_music_playlists | get | GET `automation/v1/music/playlists` | (none) |  |  |  |
| automation_data.get_obs_inputs | get | GET `automation/v1/obs/inputs` | (none) |  |  |  |
| automation_data.get_obs_scene_items | get | GET `automation/v1/obs/scene-items` | (none) |  |  |  |
| automation_data.get_obs_scene_transitions | get | GET `automation/v1/obs/scene-transitions` | (none) |  |  |  |
| automation_data.get_obs_scenes | get | GET `automation/v1/obs/scenes` | (none) |  |  |  |
| automation_data.get_obs_source_filters | get | GET `automation/v1/obs/source-filters` | (none) |  |  |  |
| automation_data.get_obs_state | get | GET `automation/v1/obs/state` | (none) |  |  |  |
| automation_data.redeem_pairing | do | POST `automation/v1/pair` | (anonymous) |  |  | Y |
| automation_data.init_device_pairing | do | POST `automation/v1/pair/device/init` | (anonymous) |  |  | Y |
| automation_data.poll_device_pairing | do | POST `automation/v1/pair/device/poll` | (anonymous) |  |  | Y |
| automation_data.list_pipelines | get | GET `automation/v1/pipelines` | (none) |  |  |  |
| automation_data.refresh | do | POST `automation/v1/refresh` | (none) |  |  |  |

## automation_pairing (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| automation_pairing.mint_code | do | POST `automation/pair-codes` | rbac:automation:tokens:write, automation:tokens:write |  |  |  |
| automation_pairing.approve_device | do | POST `automation/pair/device/approve` | rbac:automation:tokens:write, automation:tokens:write |  |  |  |
| automation_pairing.approve_device_page | get | GET `automation/pair/device/approve` | (anonymous) |  |  | Y |

## automation_tokens (5 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| automation_tokens.get_event_catalog | get | GET `channels/{channelId:guid}/automation/events/catalog` | rbac:automation:tokens:read, automation:tokens:read |  |  |  |
| automation_tokens.create | do | POST `channels/{channelId:guid}/automation/tokens` | rbac:automation:tokens:write, automation:tokens:write |  |  |  |
| automation_tokens.list | get | GET `channels/{channelId:guid}/automation/tokens` | rbac:automation:tokens:read, automation:tokens:read |  |  |  |
| automation_tokens.revoke | do | DELETE `channels/{channelId:guid}/automation/tokens/{tokenId:guid}` | rbac:automation:tokens:write, automation:tokens:write |  |  |  |
| automation_tokens.rotate | do | POST `channels/{channelId:guid}/automation/tokens/{tokenId:guid}/rotate` | rbac:automation:tokens:write, automation:tokens:write |  |  |  |

## billing (14 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| billing.cancel | do | POST `channels/{channelId}/billing/cancel` | rbac:billing:manage, billing:manage |  |  |  |
| billing.change_tier | do | POST `channels/{channelId}/billing/change-tier` | rbac:billing:manage, billing:manage |  |  |  |
| billing.checkout | do | POST `channels/{channelId}/billing/checkout` | rbac:billing:manage, billing:manage |  |  |  |
| billing.get_entitlement | get | GET `channels/{channelId}/billing/entitlement` | rbac:billing:read, billing:read |  |  |  |
| billing.get_founders_badge | get | GET `channels/{channelId}/billing/founders-badge` | rbac:billing:read, billing:read |  |  |  |
| billing.redeem_invite | do | POST `channels/{channelId}/billing/invite/redeem` | rbac:billing:manage, billing:manage |  |  |  |
| billing.validate_invite | do | POST `channels/{channelId}/billing/invite/validate` | rbac:billing:read, billing:read |  |  |  |
| billing.get_invoices | get | GET `channels/{channelId}/billing/invoices` | rbac:billing:read, billing:read |  |  |  |
| billing.get_limits | get | GET `channels/{channelId}/billing/limits` | rbac:billing:read, billing:read |  |  |  |
| billing.portal | do | POST `channels/{channelId}/billing/portal` | rbac:billing:manage, billing:manage |  |  |  |
| billing.resume | do | POST `channels/{channelId}/billing/resume` | rbac:billing:manage, billing:manage |  |  |  |
| billing.get_subscription | get | GET `channels/{channelId}/billing/subscription` | rbac:billing:read, billing:read |  |  |  |
| billing.get_tiers | get | GET `channels/{channelId}/billing/tiers` | rbac:billing:read, billing:read |  |  |  |
| billing.get_usage | get | GET `channels/{channelId}/billing/usage` | rbac:billing:read, billing:read |  |  |  |

## billing_webhook (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| billing_webhook.receive | do | POST `billing/webhooks/stripe` | (anonymous) |  |  | Y |

## builtin_reply_defaults_admin (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| builtin_reply_defaults_admin.list | get | GET `admin/platform-defaults/builtin-replies` | platform:defaults:manage |  |  |  |
| builtin_reply_defaults_admin.set | do | PUT `admin/platform-defaults/builtin-replies/{builtinKey}/{slot}` | platform:defaults:manage |  |  |  |
| builtin_reply_defaults_admin.preview | do | POST `admin/platform-defaults/builtin-replies/{builtinKey}/{slot}/blast-radius` | platform:defaults:manage |  |  |  |

## builtins (9 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| builtins.list_builtins | get | GET `channels/{channelId}/builtins` | rbac:commands:read, commands:read |  |  |  |
| builtins.list_replies | get | GET `channels/{channelId}/builtins/replies` | rbac:commands:read, commands:read |  |  |  |
| builtins.get_builtin | get | GET `channels/{channelId}/builtins/{builtinKey}` | rbac:commands:read, commands:read |  |  |  |
| builtins.set_enabled | do | PATCH `channels/{channelId}/builtins/{builtinKey}` | rbac:commands:write, commands:write |  |  |  |
| builtins.reset_reply | do | DELETE `channels/{channelId}/builtins/{builtinKey}/replies/{slot}` | rbac:commands:write, commands:write |  |  |  |
| builtins.set_reply | do | PUT `channels/{channelId}/builtins/{builtinKey}/replies/{slot}` | rbac:commands:write, commands:write |  |  |  |
| builtins.reset_builtin | do | DELETE `channels/{channelId}/builtins/{builtinKey}/settings` | rbac:commands:write, commands:write |  |  |  |
| builtins.update_settings | do | PUT `channels/{channelId}/builtins/{builtinKey}/settings` | rbac:commands:write, commands:write |  |  |  |
| builtins.set_speak_with_tts | do | PUT `channels/{channelId}/builtins/{builtinKey}/tts` | rbac:commands:write, commands:write |  |  |  |

## bundles (6 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| bundles.export | do | POST `channels/{channelId}/bundles/export` | rbac:bundles:export, bundles:export |  |  |  |
| bundles.import | do | POST `channels/{channelId}/bundles/import` | rbac:bundles:import, bundles:import |  |  |  |
| bundles.inspect | do | POST `channels/{channelId}/bundles/inspect` | rbac:bundles:import, bundles:import |  |  |  |
| bundles.list_installed | get | GET `channels/{channelId}/bundles/installed` | rbac:bundles:read, bundles:read |  |  |  |
| bundles.uninstall | do | DELETE `channels/{channelId}/bundles/installed/{id:guid}` | rbac:bundles:import, bundles:import |  | Y |  |
| bundles.get_uninstall_blast_radius | get | GET `channels/{channelId}/bundles/installed/{id:guid}/blast-radius` | rbac:bundles:read, bundles:read |  | Y |  |

## catalog (9 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| catalog.create_item | do | POST `channels/{channelId}/economy/catalog` | rbac:economy:catalog:create, economy:catalog:create |  |  |  |
| catalog.list_items | get | GET `channels/{channelId}/economy/catalog` | rbac:economy:catalog:read, economy:catalog:read |  |  |  |
| catalog.list_purchases | get | GET `channels/{channelId}/economy/catalog/purchases` | rbac:economy:catalog:purchases:read, economy:catalog:purchases:read |  |  |  |
| catalog.refund | do | POST `channels/{channelId}/economy/catalog/purchases/{purchaseId:long}/refund` | rbac:economy:catalog:refund, economy:catalog:refund |  |  |  |
| catalog.delete_item | do | DELETE `channels/{channelId}/economy/catalog/{itemId:guid}` | rbac:economy:catalog:delete, economy:catalog:delete |  | Y |  |
| catalog.get_item | get | GET `channels/{channelId}/economy/catalog/{itemId:guid}` | rbac:economy:catalog:read, economy:catalog:read |  |  |  |
| catalog.update_item | do | PATCH `channels/{channelId}/economy/catalog/{itemId:guid}` | rbac:economy:catalog:update, economy:catalog:update |  |  |  |
| catalog.get_delete_item_blast_radius | get | GET `channels/{channelId}/economy/catalog/{itemId:guid}/blast-radius` | rbac:economy:catalog:read, economy:catalog:read |  | Y |  |
| catalog.purchase | do | POST `channels/{channelId}/economy/catalog/{itemId:guid}/purchase` | rbac:economy:catalog:purchase, economy:catalog:purchase |  |  |  |

## channel_action_run (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| channel_action_run.run | do | POST `channels/{channelId}/actions/run` | rbac:pipelines:write, pipelines:write |  |  |  |

## channel_bot (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| channel_bot.disconnect_channel_bot | do | DELETE `channels/{channelId}/bot` | rbac:channelbot:disconnect, channelbot:disconnect |  |  |  |
| channel_bot.start_channel_bot_oauth | get | GET `channels/{channelId}/bot/connect` | rbac:channelbot:connect, channelbot:connect |  |  |  |
| channel_bot.get_channel_bot_status | get | GET `channels/{channelId}/bot/status` | rbac:channelbot:read, channelbot:read |  |  |  |
| channel_bot.get_scopes | get | GET `channels/{channelId}/scopes` | rbac:channelbot:read, channelbot:read |  |  |  |

## channel_federation (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| channel_federation.list | get | GET `channels/{channelId}/federation/opt-ins` | rbac:federation:optin:read, federation:optin:read |  |  |  |
| channel_federation.upsert | do | PUT `channels/{channelId}/federation/opt-ins` | rbac:federation:optin:write, federation:optin:write |  |  |  |
| channel_federation.disable | do | DELETE `channels/{channelId}/federation/opt-ins/{optInId:guid}` | rbac:federation:optin:delete, federation:optin:delete |  |  |  |

## channels (20 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| channels.list_channels | get | GET `channels` | (none) |  |  |  |
| channels.onboard_channel | do | POST `channels` | (none) |  |  |  |
| channels.search_directory | get | GET `channels/directory` | (none) |  |  |  |
| channels.get_moderated_channels | get | GET `channels/moderated` | (none) |  |  |  |
| channels.enter_moderated_channel | do | POST `channels/moderated/{twitchBroadcasterId}/enter` | rbac:dashboard:read, dashboard:read |  |  |  |
| channels.delete_channel | do | DELETE `channels/{channelId}` | rbac:setup:write, setup:write |  | Y |  |
| channels.get_channel | get | GET `channels/{channelId}` | rbac:dashboard:read, dashboard:read |  |  |  |
| channels.update_channel_settings | do | PUT `channels/{channelId}` | rbac:setup:write, setup:write |  |  |  |
| channels.preview_delete_channel | get | GET `channels/{channelId}/delete-preview` | rbac:setup:write, setup:write |  |  |  |
| channels.join_channel | do | POST `channels/{channelId}/join` | rbac:setup:write, setup:write |  |  |  |
| channels.leave_channel | do | POST `channels/{channelId}/leave` | rbac:setup:write, setup:write |  |  |  |
| channels.get_overlay_token | get | GET `channels/{channelId}/overlay-token` | rbac:widget:read, widget:read |  |  |  |
| channels.rotate_overlay_token | do | POST `channels/{channelId}/overlay-token/rotate` | rbac:widget:write, widget:write |  |  |  |
| channels.reset_channel | do | POST `channels/{channelId}/reset` | rbac:setup:write, setup:write |  |  |  |
| channels.preview_reset_channel | get | GET `channels/{channelId}/reset-preview` | rbac:setup:write, setup:write |  |  |  |
| channels.restore_channel | do | POST `channels/{channelId}/restore` | rbac:setup:write, setup:write |  |  |  |
| channels.get_basics | get | GET `channels/{channelId}/settings/basics` | rbac:dashboard:read, dashboard:read |  |  |  |
| channels.update_basics | do | PUT `channels/{channelId}/settings/basics` | rbac:setup:write, setup:write |  |  |  |
| channels.get_personality | get | GET `channels/{channelId}/settings/personality` | rbac:dashboard:read, dashboard:read |  |  |  |
| channels.set_personality | do | PUT `channels/{channelId}/settings/personality` | rbac:setup:write, setup:write |  |  |  |

## chat (12 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| chat.announce | do | POST `channels/{channelId}/chat/announce` | rbac:chat:announce, chat:announce |  |  |  |
| chat.get_emotes | get | GET `channels/{channelId}/chat/emotes` | rbac:chat:read, chat:read |  |  |  |
| chat.get_messages | get | GET `channels/{channelId}/chat/messages` | rbac:chat:read, chat:read |  |  |  |
| chat.send_message | do | POST `channels/{channelId}/chat/messages` | rbac:chat:send, chat:send |  |  |  |
| chat.delete_message | do | DELETE `channels/{channelId}/chat/messages/{messageId}` | rbac:moderation:delete_message, moderation:delete_message |  |  |  |
| chat.get_thread | get | GET `channels/{channelId}/chat/messages/{messageId}/thread` | rbac:chat:read, chat:read |  |  |  |
| chat.get_safety_status | get | GET `channels/{channelId}/chat/safety-status` | rbac:moderation:read, moderation:read |  |  |  |
| chat.search_messages | get | GET `channels/{channelId}/chat/search` | rbac:chat:read, chat:read |  |  |  |
| chat.get_settings | get | GET `channels/{channelId}/chat/settings` | rbac:moderation:chat:settings:read, moderation:chat:settings:read |  |  |  |
| chat.patch_settings | do | PATCH `channels/{channelId}/chat/settings` | rbac:moderation:chat:settings:write, moderation:chat:settings:write |  |  |  |
| chat.update_settings | do | PUT `channels/{channelId}/chat/settings` | rbac:moderation:chat:settings:write, moderation:chat:settings:write |  |  |  |
| chat.get_user_messages | get | GET `channels/{channelId}/chat/users/{userId}/messages` | rbac:chat:read, chat:read |  |  |  |

## chat_filters (6 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| chat_filters.create_filter | do | POST `channels/{channelId}/moderation/chat-filters` | rbac:moderation:filter:write, moderation:filter:write |  |  |  |
| chat_filters.list_filters | get | GET `channels/{channelId}/moderation/chat-filters` | rbac:moderation:filter:read, moderation:filter:read |  |  |  |
| chat_filters.test_filter | do | POST `channels/{channelId}/moderation/chat-filters/test` | rbac:moderation:filter:read, moderation:filter:read |  |  |  |
| chat_filters.delete_filter | do | DELETE `channels/{channelId}/moderation/chat-filters/{filterId:guid}` | rbac:moderation:filter:write, moderation:filter:write |  |  |  |
| chat_filters.get_filter | get | GET `channels/{channelId}/moderation/chat-filters/{filterId:guid}` | rbac:moderation:filter:read, moderation:filter:read |  |  |  |
| chat_filters.update_filter | do | PUT `channels/{channelId}/moderation/chat-filters/{filterId:guid}` | rbac:moderation:filter:write, moderation:filter:write |  |  |  |

## chat_identity (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| chat_identity.get | get | GET `channels/{channelId}/chat-identity` | rbac:chat:read, chat:read |  |  |  |
| chat_identity.set_color | do | PUT `channels/{channelId}/chat-identity/color` | rbac:chat:read, chat:read |  |  |  |

## chat_polls (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| chat_polls.list_polls | get | GET `channels/{channelId}/chat-polls` | rbac:chatpolls:read, chatpolls:read |  |  |  |
| chat_polls.open_poll | do | POST `channels/{channelId}/chat-polls` | rbac:chatpolls:write, chatpolls:write |  |  |  |
| chat_polls.get_poll | get | GET `channels/{channelId}/chat-polls/{pollId:guid}` | rbac:chatpolls:read, chatpolls:read |  |  |  |
| chat_polls.close_poll | do | POST `channels/{channelId}/chat-polls/{pollId:guid}/close` | rbac:chatpolls:write, chatpolls:write |  |  |  |

## chat_triggers (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| chat_triggers.create_trigger | do | POST `channels/{channelId}/chat-triggers` | rbac:chattriggers:write, chattriggers:write |  |  |  |
| chat_triggers.list_triggers | get | GET `channels/{channelId}/chat-triggers` | rbac:chattriggers:read, chattriggers:read |  |  |  |
| chat_triggers.delete_trigger | do | DELETE `channels/{channelId}/chat-triggers/{triggerId:guid}` | rbac:chattriggers:write, chattriggers:write |  |  |  |
| chat_triggers.update_trigger | do | PATCH `channels/{channelId}/chat-triggers/{triggerId:guid}` | rbac:chattriggers:write, chattriggers:write |  |  |  |

## clips (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| clips.get_clips | get | GET `channels/{channelId:guid}/clips` | rbac:live-ops:clips:write, live-ops:clips:write |  |  |  |
| clips.upload_to_you_tube | do | POST `channels/{channelId:guid}/clips/{clipId}/youtube` | rbac:live-ops:clips:write, live-ops:clips:write |  |  |  |

## code_scripts (14 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| code_scripts.create | do | POST `code-scripts` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.list | get | GET `code-scripts` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.list_test_triggers | get | GET `code-scripts/test-triggers` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.delete | do | DELETE `code-scripts/{id:guid}` | rbac:code:script:author, code:script:author |  | Y |  |
| code_scripts.get | get | GET `code-scripts/{id:guid}` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.get_delete_blast_radius | get | GET `code-scripts/{id:guid}/blast-radius` | rbac:code:script:author, code:script:author |  | Y |  |
| code_scripts.set_enabled | do | PATCH `code-scripts/{id:guid}/enabled` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.get_project | get | GET `code-scripts/{id:guid}/project` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.save_project | do | PUT `code-scripts/{id:guid}/project` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.test_run | do | POST `code-scripts/{id:guid}/test-run` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.create_version | do | POST `code-scripts/{id:guid}/versions` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.list_versions | get | GET `code-scripts/{id:guid}/versions` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.delete_version | do | DELETE `code-scripts/{id:guid}/versions/{versionId:guid}` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.publish | do | POST `code-scripts/{id:guid}/versions/{versionId:guid}/publish` | rbac:code:script:author, code:script:author |  |  |  |

## commands (8 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| commands.list_presets | get | GET `channels/{channelId}/command-presets` | rbac:commands:read, commands:read |  |  |  |
| commands.create_command | do | POST `channels/{channelId}/commands` | rbac:commands:write, commands:write |  |  |  |
| commands.list_commands | get | GET `channels/{channelId}/commands` | rbac:commands:read, commands:read |  |  |  |
| commands.delete_command | do | DELETE `channels/{channelId}/commands/{commandName}` | rbac:commands:write, commands:write |  |  |  |
| commands.get_command | get | GET `channels/{channelId}/commands/{commandName}` | rbac:commands:read, commands:read |  |  |  |
| commands.update_command | do | PUT `channels/{channelId}/commands/{commandName}` | rbac:commands:write, commands:write |  |  |  |
| commands.get_command_delete_blast_radius | get | GET `channels/{channelId}/commands/{commandName}/blast-radius` | rbac:commands:write, commands:write |  |  |  |
| commands.reset_to_preset | do | POST `channels/{channelId}/commands/{commandName}/reset-to-preset` | rbac:commands:write, commands:write |  |  |  |

## community (14 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| community.list_members | get | GET `channels/{channelId}/community` | rbac:community:read, community:read |  |  |  |
| community.get_bans | get | GET `channels/{channelId}/community/bans` | rbac:community:read, community:read |  |  |  |
| community.lookup_platform_viewer | get | GET `channels/{channelId}/community/lookup` | rbac:community:read, community:read |  |  |  |
| community.get_my_standing | get | GET `channels/{channelId}/community/me/standing` | (none) |  |  |  |
| community.search_viewers | get | GET `channels/{channelId}/community/search` | rbac:community:read, community:read |  |  |  |
| community.get_stats | get | GET `channels/{channelId}/community/stats` | rbac:community:read, community:read |  |  |  |
| community.get_person_emotes | get | GET `channels/{channelId}/community/{userId:guid}/emotes` | rbac:community:read, community:read |  |  |  |
| community.get_profile | get | GET `channels/{channelId}/community/{userId:guid}/profile` | rbac:community:read, community:read |  |  |  |
| community.get_user_detail | get | GET `channels/{channelId}/community/{userId}` | rbac:community:read, community:read |  |  |  |
| community.ban_user | do | POST `channels/{channelId}/community/{userId}/ban` | rbac:moderation:ban, moderation:ban |  |  |  |
| community.unban_user | do | DELETE `channels/{channelId}/community/{userId}/ban` | rbac:moderation:unban, moderation:unban |  |  |  |
| community.set_trust_level | do | PUT `channels/{channelId}/community/{userId}/trust` | rbac:community:trust:write, community:trust:write |  |  |  |
| community.add_vip | do | POST `channels/{channelId}/community/{userId}/vip` | rbac:moderation:vip, moderation:vip |  |  |  |
| community.remove_vip | do | DELETE `channels/{channelId}/community/{userId}/vip` | rbac:moderation:vip, moderation:vip |  |  |  |

## compliance (6 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| compliance.list_erasure_requests | get | GET `compliance/erasure` | audit:read |  |  |  |
| compliance.request_erasure | do | POST `compliance/erasure` | compliance:erasure |  | Y |  |
| compliance.preview_erasure | get | GET `compliance/erasure/preview` | compliance:erasure |  |  |  |
| compliance.get_erasure_request_summary | get | GET `compliance/erasure/summary` | audit:read |  |  |  |
| compliance.retry_erasure | do | POST `compliance/erasure/{erasureRequestId:guid}/retry` | compliance:erasure |  | Y |  |
| compliance.export_subject_data | get | GET `compliance/export` | compliance:erasure |  |  |  |

## currency (12 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| currency.list_accounts | get | GET `channels/{channelId}/economy/accounts` | rbac:economy:accounts:read, economy:accounts:read |  |  |  |
| currency.get_my_account | get | GET `channels/{channelId}/economy/accounts/me` | (none) |  |  |  |
| currency.get_account | get | GET `channels/{channelId}/economy/accounts/{viewerUserId:guid}` | rbac:economy:account:read, economy:account:read |  |  |  |
| currency.adjust | do | POST `channels/{channelId}/economy/accounts/{viewerUserId:guid}/adjust` | rbac:economy:account:adjust, economy:account:adjust |  |  |  |
| currency.freeze | do | POST `channels/{channelId}/economy/accounts/{viewerUserId:guid}/freeze` | rbac:economy:account:freeze, economy:account:freeze |  |  |  |
| currency.get_ledger | get | GET `channels/{channelId}/economy/accounts/{viewerUserId:guid}/ledger` | rbac:economy:ledger:read, economy:ledger:read |  |  |  |
| currency.get_config | get | GET `channels/{channelId}/economy/config` | rbac:economy:config:read, economy:config:read |  |  |  |
| currency.upsert_config | do | PUT `channels/{channelId}/economy/config` | rbac:economy:config:write, economy:config:write |  |  |  |
| currency.list_earning_rules | get | GET `channels/{channelId}/economy/earning-rules` | rbac:economy:earning-rules:read, economy:earning-rules:read |  |  |  |
| currency.upsert_earning_rule | do | PUT `channels/{channelId}/economy/earning-rules` | rbac:economy:earning-rules:write, economy:earning-rules:write |  |  |  |
| currency.delete_earning_rule | do | DELETE `channels/{channelId}/economy/earning-rules/{ruleId:guid}` | rbac:economy:earning-rules:delete, economy:earning-rules:delete |  |  |  |
| currency.transfer | do | POST `channels/{channelId}/economy/transfer` | rbac:economy:transfer:write, economy:transfer:write |  |  |  |

## custom_data_sources (10 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| custom_data_sources.create | do | POST `custom-data-sources` | rbac:customdata:write, customdata:write |  |  |  |
| custom_data_sources.list | get | GET `custom-data-sources` | rbac:customdata:read, customdata:read |  |  |  |
| custom_data_sources.list_presets | get | GET `custom-data-sources/presets` | rbac:customdata:read, customdata:read |  |  |  |
| custom_data_sources.search | get | GET `custom-data-sources/search` | rbac:customdata:read, customdata:read |  |  |  |
| custom_data_sources.delete | do | DELETE `custom-data-sources/{id:guid}` | rbac:customdata:write, customdata:write |  | Y |  |
| custom_data_sources.get | get | GET `custom-data-sources/{id:guid}` | rbac:customdata:read, customdata:read |  |  |  |
| custom_data_sources.update | do | PUT `custom-data-sources/{id:guid}` | rbac:customdata:write, customdata:write |  |  |  |
| custom_data_sources.get_delete_blast_radius | get | GET `custom-data-sources/{id:guid}/blast-radius` | rbac:customdata:write, customdata:write |  | Y |  |
| custom_data_sources.test | do | POST `custom-data-sources/{id:guid}/test` | rbac:customdata:write, customdata:write |  |  |  |
| custom_data_sources.test_fetch | do | POST `custom-data-sources/{id:guid}/test-fetch` | rbac:customdata:write, customdata:write |  |  |  |

## dashboard (7 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| dashboard.get_activity | get | GET `dashboard/{channelId}/activity` | rbac:dashboard:read, dashboard:read |  |  |  |
| dashboard.replay_activity | do | POST `dashboard/{channelId}/activity/{eventId}/replay` | rbac:dashboard:replay, dashboard:replay |  |  |  |
| dashboard.get_stats | get | GET `dashboard/{channelId}/stats` | rbac:dashboard:read, dashboard:read |  |  |  |
| dashboard.list_stream_recaps | get | GET `dashboard/{channelId}/stream-recaps` | rbac:dashboard:read, dashboard:read |  |  |  |
| dashboard.build_stream_recap | do | POST `dashboard/{channelId}/stream-recaps/{streamId}` | rbac:dashboard:recap:build, dashboard:recap:build |  |  |  |
| dashboard.get_stream_recap | get | GET `dashboard/{channelId}/stream-recaps/{streamId}` | rbac:dashboard:read, dashboard:read |  |  |  |
| dashboard.get_stream_stats | get | GET `dashboard/{channelId}/stream-stats` | rbac:dashboard:read, dashboard:read |  |  |  |

## discord (31 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| discord.delete_config | do | DELETE `channels/{channelId:guid}/discord/configs/{configId:guid}` | rbac:discord:config:write, discord:config:write |  |  |  |
| discord.update_config | do | PUT `channels/{channelId:guid}/discord/configs/{configId:guid}` | rbac:discord:config:write, discord:config:write |  |  |  |
| discord.preview_config | get | GET `channels/{channelId:guid}/discord/configs/{configId:guid}/preview` | rbac:discord:config:read, discord:config:read |  |  |  |
| discord.get_connections | get | GET `channels/{channelId:guid}/discord/connections` | rbac:discord:connection:read, discord:connection:read |  |  |  |
| discord.disconnect | do | DELETE `channels/{channelId:guid}/discord/connections/{connectionId:guid}` | rbac:discord:connection:write, discord:connection:write |  | Y |  |
| discord.get_connection | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}` | rbac:discord:connection:read, discord:connection:read |  |  |  |
| discord.get_disconnect_blast_radius | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/blast-radius` | rbac:discord:connection:read, discord:connection:read |  | Y |  |
| discord.create_config | do | POST `channels/{channelId:guid}/discord/connections/{connectionId:guid}/configs` | rbac:discord:config:write, discord:config:write |  |  |  |
| discord.get_configs | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/configs` | rbac:discord:config:read, discord:config:read |  |  |  |
| discord.get_dispatch_log | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/dispatch-log` | rbac:discord:dispatch:read, discord:dispatch:read |  |  |  |
| discord.get_guild | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/guild` | rbac:discord:connection:read, discord:connection:read |  |  |  |
| discord.get_guild_channels | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/guild/channels` | rbac:discord:connection:read, discord:connection:read |  |  |  |
| discord.get_postable_guild_channels | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/guild/channels/postable` | rbac:discord:connection:read, discord:connection:read |  |  |  |
| discord.get_guild_roles | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/guild/roles` | rbac:discord:role:read, discord:role:read |  |  |  |
| discord.get_assignable_guild_roles | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/guild/roles/assignable` | rbac:discord:role:read, discord:role:read |  |  |  |
| discord.create_live_role | do | POST `channels/{channelId:guid}/discord/connections/{connectionId:guid}/live-role` | rbac:discord:config:write, discord:config:write |  |  |  |
| discord.delete_live_role | do | DELETE `channels/{channelId:guid}/discord/connections/{connectionId:guid}/live-role` | rbac:discord:config:write, discord:config:write |  |  |  |
| discord.get_live_role | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/live-role` | rbac:discord:config:read, discord:config:read |  |  |  |
| discord.update_live_role | do | PUT `channels/{channelId:guid}/discord/connections/{connectionId:guid}/live-role` | rbac:discord:config:write, discord:config:write |  |  |  |
| discord.refresh_presence | do | POST `channels/{channelId:guid}/discord/connections/{connectionId:guid}/presence` | rbac:discord:connection:read, discord:connection:read |  |  |  |
| discord.create_role | do | POST `channels/{channelId:guid}/discord/connections/{connectionId:guid}/roles` | rbac:discord:role:write, discord:role:write |  |  |  |
| discord.get_roles | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/roles` | rbac:discord:role:read, discord:role:read |  |  |  |
| discord.approve_server_consent | do | POST `channels/{channelId:guid}/discord/connections/{connectionId:guid}/server-consent` | rbac:discord:connection:write, discord:connection:write |  |  |  |
| discord.revoke_server_consent | do | DELETE `channels/{channelId:guid}/discord/connections/{connectionId:guid}/server-consent` | rbac:discord:connection:write, discord:connection:write |  |  |  |
| discord.set_streamer_enabled | do | PUT `channels/{channelId:guid}/discord/connections/{connectionId:guid}/streamer-enabled` | rbac:discord:connection:write, discord:connection:write |  |  |  |
| discord.delete_role | do | DELETE `channels/{channelId:guid}/discord/roles/{roleId:guid}` | rbac:discord:role:write, discord:role:write |  |  |  |
| discord.update_role | do | PUT `channels/{channelId:guid}/discord/roles/{roleId:guid}` | rbac:discord:role:write, discord:role:write |  |  |  |
| discord.post_opt_in_button | do | POST `channels/{channelId:guid}/discord/roles/{roleId:guid}/button` | rbac:discord:role:write, discord:role:write |  |  |  |
| discord.opt_in | do | POST `channels/{channelId:guid}/discord/roles/{roleId:guid}/opt-in` | rbac:discord:optin:write, discord:optin:write |  |  |  |
| discord.opt_out | do | POST `channels/{channelId:guid}/discord/roles/{roleId:guid}/opt-out` | rbac:discord:optin:write, discord:optin:write |  |  |  |
| discord.get_triggers | get | GET `channels/{channelId:guid}/discord/triggers` | rbac:discord:config:read, discord:config:read |  |  |  |

## discord_interactions (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| discord_interactions.receive | do | POST `discord/interactions` | (anonymous) |  |  | Y |

## discord_oauth (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| discord_oauth.start_discord_oauth | get | GET `channels/{channelId}/integrations/discord/callback/start` | (anonymous) |  |  | Y |
| discord_oauth.handle_discord_callback | get | GET `integrations/discord/callback` | (anonymous) |  |  | Y |

## economy_leaderboards (8 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| economy_leaderboards.list_configs | get | GET `channels/{channelId}/economy/leaderboards/configs` | rbac:economy:leaderboards:config:read, economy:leaderboards:config:read |  |  |  |
| economy_leaderboards.upsert_config | do | PUT `channels/{channelId}/economy/leaderboards/configs` | rbac:economy:leaderboards:config:write, economy:leaderboards:config:write |  |  |  |
| economy_leaderboards.delete_config | do | DELETE `channels/{channelId}/economy/leaderboards/configs/{configId:guid}` | rbac:economy:leaderboards:config:delete, economy:leaderboards:config:delete |  | Y |  |
| economy_leaderboards.get_delete_config_blast_radius | get | GET `channels/{channelId}/economy/leaderboards/configs/{configId:guid}/blast-radius` | rbac:economy:leaderboards:read, economy:leaderboards:read |  | Y |  |
| economy_leaderboards.get_consent | get | GET `channels/{channelId}/economy/leaderboards/consent` | rbac:economy:leaderboards:opt-in, economy:leaderboards:opt-in |  |  |  |
| economy_leaderboards.opt_in | do | POST `channels/{channelId}/economy/leaderboards/opt-in/{viewerUserId:guid}` | rbac:economy:leaderboards:opt-in, economy:leaderboards:opt-in |  |  |  |
| economy_leaderboards.opt_out | do | POST `channels/{channelId}/economy/leaderboards/opt-out/{viewerUserId:guid}` | rbac:economy:leaderboards:opt-out, economy:leaderboards:opt-out |  |  |  |
| economy_leaderboards.get_ranking | get | GET `channels/{channelId}/economy/leaderboards/{configId:guid}` | rbac:economy:leaderboards:read, economy:leaderboards:read |  |  |  |

## egress_allowlist (5 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| egress_allowlist.create | do | POST `channels/{channelId:guid}/egress-allowlist` | rbac:egress:allowlist:write, egress:allowlist:write |  |  |  |
| egress_allowlist.list | get | GET `channels/{channelId:guid}/egress-allowlist` | rbac:egress:allowlist:read, egress:allowlist:read |  |  |  |
| egress_allowlist.delete | do | DELETE `channels/{channelId:guid}/egress-allowlist/{allowlistId:guid}` | rbac:egress:allowlist:write, egress:allowlist:write |  | Y |  |
| egress_allowlist.get_delete_blast_radius | get | GET `channels/{channelId:guid}/egress-allowlist/{allowlistId:guid}/blast-radius` | rbac:egress:allowlist:read, egress:allowlist:read |  | Y |  |
| egress_allowlist.set_enabled | do | PUT `channels/{channelId:guid}/egress-allowlist/{allowlistId:guid}/enabled` | rbac:egress:allowlist:write, egress:allowlist:write |  |  |  |

## engagement (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| engagement.get_config | get | GET `engagement/config` | rbac:engagement:read, engagement:read |  |  |  |
| engagement.update_config | do | PUT `engagement/config` | rbac:engagement:write, engagement:write |  |  |  |
| engagement.get_config_defaults | get | GET `engagement/config/defaults` | rbac:engagement:read, engagement:read |  |  |  |

## event_response_defaults_admin (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| event_response_defaults_admin.list | get | GET `admin/platform-defaults/event-responses` | platform:defaults:manage |  |  |  |
| event_response_defaults_admin.set | do | PUT `admin/platform-defaults/event-responses/{eventType}` | platform:defaults:manage |  |  |  |
| event_response_defaults_admin.preview | do | POST `admin/platform-defaults/event-responses/{eventType}/blast-radius` | platform:defaults:manage |  |  |  |

## event_responses (8 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| event_responses.list_event_responses | get | GET `channels/{channelId}/event-responses` | rbac:eventresponses:read, eventresponses:read |  |  |  |
| event_responses.get_alert_queue | get | GET `channels/{channelId}/event-responses/alert-queue` | rbac:eventresponses:read, eventresponses:read |  |  |  |
| event_responses.get_catalog | get | GET `channels/{channelId}/event-responses/catalog` | rbac:eventresponses:read, eventresponses:read |  |  |  |
| event_responses.get_overlay | get | GET `channels/{channelId}/event-responses/overlay` | rbac:eventresponses:read, eventresponses:read |  |  |  |
| event_responses.get_event_response | get | GET `channels/{channelId}/event-responses/{eventType}` | rbac:eventresponses:read, eventresponses:read |  |  |  |
| event_responses.upsert_event_response | do | PUT `channels/{channelId}/event-responses/{eventType}` | rbac:eventresponses:write, eventresponses:write |  |  |  |
| event_responses.reset_event_response | do | POST `channels/{channelId}/event-responses/{eventType}/reset` | rbac:eventresponses:write, eventresponses:write |  |  |  |
| event_responses.test_event_response | do | POST `channels/{channelId}/event-responses/{eventType}/test` | rbac:eventresponses:write, eventresponses:write |  |  |  |

## event_store (6 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| event_store.export | do | POST `event-store/channels/{channelId}/export` | rbac:eventstore:export, eventstore:export |  |  |  |
| event_store.import | do | POST `event-store/channels/{channelId}/import` | rbac:eventstore:import, eventstore:import |  |  |  |
| event_store.import_legacy | do | POST `event-store/channels/{channelId}/import-legacy` | rbac:eventstore:import:legacy, eventstore:import:legacy |  |  |  |
| event_store.read_journal | get | GET `event-store/channels/{channelId}/journal` | rbac:eventstore:journal:read, eventstore:journal:read |  |  |  |
| event_store.rebuild_projections | do | POST `event-store/channels/{channelId}/rebuild-projections` | rbac:eventstore:projection:rebuild, eventstore:projection:rebuild |  |  |  |
| event_store.replay | do | POST `event-store/channels/{channelId}/replay` | rbac:eventstore:replay:write, eventstore:replay:write |  |  |  |

## event_sub (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| event_sub.reconcile | do | POST `channels/{channelId}/eventsub/reconcile` | rbac:eventsub:subscribe, eventsub:subscribe |  |  |  |
| event_sub.create_subscription | do | POST `channels/{channelId}/eventsub/subscriptions` | rbac:eventsub:subscribe, eventsub:subscribe |  |  |  |
| event_sub.list_subscriptions | get | GET `channels/{channelId}/eventsub/subscriptions` | rbac:eventsub:read, eventsub:read |  |  |  |
| event_sub.delete_subscription | do | DELETE `channels/{channelId}/eventsub/subscriptions/{id:guid}` | rbac:eventsub:unsubscribe, eventsub:unsubscribe |  |  |  |

## favorite_emotes (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| favorite_emotes.add | do | PUT `users/me/favorite-emotes` | (none) |  |  |  |
| favorite_emotes.list | get | GET `users/me/favorite-emotes` | (none) |  |  |  |
| favorite_emotes.remove | do | DELETE `users/me/favorite-emotes/{provider}/{emoteId}` | (none) |  |  |  |

## feature_flag_admin (6 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| feature_flag_admin.list | get | GET `admin/feature-flags` | featureflag:write |  |  |  |
| feature_flag_admin.set_flag | do | PUT `admin/feature-flags` | featureflag:write |  |  |  |
| feature_flag_admin.list_overrides | get | GET `admin/feature-flags/overrides` | featureflag:write |  |  |  |
| feature_flag_admin.preview_global_toggle | get | GET `admin/feature-flags/{flagKey}/blast-radius` | featureflag:write |  |  |  |
| feature_flag_admin.remove_override | do | DELETE `admin/feature-flags/{flagKey}/overrides/{broadcasterId:guid}` | featureflag:write |  |  |  |
| feature_flag_admin.set_override | do | PUT `admin/feature-flags/{flagKey}/overrides/{broadcasterId:guid}` | featureflag:write |  |  |  |

## features (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| features.get_features | get | GET `channels/{channelId}/features` | rbac:feature:read, feature:read |  |  |  |
| features.toggle_feature | do | POST `channels/{channelId}/features/{featureKey}/toggle` | rbac:feature:write, feature:write |  |  |  |

## federation (7 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| federation.list_peers | get | GET `federation/peers` | audit:read |  |  |  |
| federation.register_peer | do | POST `federation/peers` | iam:manage |  |  |  |
| federation.get_peer | get | GET `federation/peers/{peerId:guid}` | audit:read |  |  |  |
| federation.add_peer_key | do | POST `federation/peers/{peerId:guid}/keys` | iam:manage |  |  |  |
| federation.deactivate_peer_key | do | DELETE `federation/peers/{peerId:guid}/keys/{keyId}` | iam:manage |  |  |  |
| federation.revoke_peer | do | POST `federation/peers/{peerId:guid}/revoke` | iam:manage |  |  |  |
| federation.trust_peer | do | POST `federation/peers/{peerId:guid}/trust` | iam:manage |  |  |  |

## game_sessions (5 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| game_sessions.list | get | GET `channels/{channelId}/games/sessions` | rbac:games:session:read, games:session:read |  |  |  |
| game_sessions.start | do | POST `channels/{channelId}/games/sessions` | rbac:games:session:start, games:session:start |  |  |  |
| game_sessions.get_active | get | GET `channels/{channelId}/games/sessions/active` | rbac:games:session:read, games:session:read |  |  |  |
| game_sessions.get_catalog | get | GET `channels/{channelId}/games/sessions/catalog` | rbac:games:session:read, games:session:read |  |  |  |
| game_sessions.cancel | do | DELETE `channels/{channelId}/games/sessions/{sessionId:guid}` | rbac:games:session:cancel, games:session:cancel |  |  |  |

## games (8 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| games.list_games | get | GET `channels/{channelId}/economy/games` | rbac:economy:games:read, economy:games:read |  |  |  |
| games.upsert_game | do | PUT `channels/{channelId}/economy/games` | rbac:economy:games:write, economy:games:write |  |  |  |
| games.grant_consent | do | POST `channels/{channelId}/economy/games/consent` | rbac:economy:consent:write, economy:consent:write |  |  |  |
| games.get_consent | get | GET `channels/{channelId}/economy/games/consent/{viewerUserId:guid}` | rbac:economy:consent:read, economy:consent:read |  |  |  |
| games.revoke_consent | do | DELETE `channels/{channelId}/economy/games/consent/{viewerUserId:guid}` | rbac:economy:consent:revoke, economy:consent:revoke |  |  |  |
| games.get_history | get | GET `channels/{channelId}/economy/games/history` | rbac:economy:games:history:read, economy:games:history:read |  |  |  |
| games.play | do | POST `channels/{channelId}/economy/games/{gameConfigId:guid}/play` | rbac:economy:games:play, economy:games:play |  |  |  |
| games.reset_game | do | POST `channels/{channelId}/economy/games/{gameType}/reset` | rbac:economy:games:write, economy:games:write |  |  |  |

## gdpr (9 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| gdpr.grant_consent | do | POST `gdpr/consents` | (none) |  |  |  |
| gdpr.list_consents | get | GET `gdpr/consents` | (none) |  |  |  |
| gdpr.withdraw_consent | do | DELETE `gdpr/consents/{consentType}` | (none) |  |  |  |
| gdpr.request_erasure | do | POST `gdpr/erasure` | (none) |  | Y |  |
| gdpr.preview_erasure | get | GET `gdpr/erasure/preview` | (none) |  |  |  |
| gdpr.export_data | get | GET `gdpr/export` | (none) |  |  |  |
| gdpr.request_opt_out | do | POST `gdpr/opt-out` | (none) |  |  |  |
| gdpr.list_requests | get | GET `gdpr/requests` | (none) |  |  |  |
| gdpr.get_request | get | GET `gdpr/requests/{id:guid}` | (none) |  |  |  |

## giveaway_code_pools (7 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| giveaway_code_pools.create | do | POST `giveaways/code-pools` | rbac:giveaways:codes:write, giveaways:codes:write |  |  |  |
| giveaway_code_pools.list | get | GET `giveaways/code-pools` | rbac:giveaways:codes:write, giveaways:codes:write |  |  |  |
| giveaway_code_pools.delete | do | DELETE `giveaways/code-pools/{poolId:guid}` | rbac:giveaways:codes:write, giveaways:codes:write |  | Y |  |
| giveaway_code_pools.get | get | GET `giveaways/code-pools/{poolId:guid}` | rbac:giveaways:codes:write, giveaways:codes:write |  |  |  |
| giveaway_code_pools.get_delete_blast_radius | get | GET `giveaways/code-pools/{poolId:guid}/blast-radius` | rbac:giveaways:codes:write, giveaways:codes:write |  | Y |  |
| giveaway_code_pools.add_codes | do | POST `giveaways/code-pools/{poolId:guid}/codes` | rbac:giveaways:codes:write, giveaways:codes:write |  |  |  |
| giveaway_code_pools.reveal_winner_code | get | GET `giveaways/{id:guid}/winners/{winnerId:guid}/code` | rbac:giveaways:codes:write, giveaways:codes:write |  |  |  |

## giveaways (12 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| giveaways.create | do | POST `giveaways` | rbac:giveaways:write, giveaways:write |  |  |  |
| giveaways.list | get | GET `giveaways` | rbac:giveaways:read, giveaways:read |  |  |  |
| giveaways.delete | do | DELETE `giveaways/{id:guid}` | rbac:giveaways:write, giveaways:write |  | Y |  |
| giveaways.get | get | GET `giveaways/{id:guid}` | rbac:giveaways:read, giveaways:read |  |  |  |
| giveaways.update | do | PUT `giveaways/{id:guid}` | rbac:giveaways:write, giveaways:write |  |  |  |
| giveaways.get_delete_blast_radius | get | GET `giveaways/{id:guid}/blast-radius` | rbac:giveaways:read, giveaways:read |  | Y |  |
| giveaways.close | do | POST `giveaways/{id:guid}/close` | rbac:giveaways:write, giveaways:write |  |  |  |
| giveaways.draw | do | POST `giveaways/{id:guid}/draw` | rbac:giveaways:write, giveaways:write |  |  |  |
| giveaways.entries | get | GET `giveaways/{id:guid}/entries` | rbac:giveaways:read, giveaways:read |  |  |  |
| giveaways.open | do | POST `giveaways/{id:guid}/open` | rbac:giveaways:write, giveaways:write |  |  |  |
| giveaways.winners | get | GET `giveaways/{id:guid}/winners` | rbac:giveaways:read, giveaways:read |  |  |  |
| giveaways.redraw | do | POST `giveaways/{id:guid}/winners/{winnerId:guid}/redraw` | rbac:giveaways:write, giveaways:write |  |  |  |

## guest_star (12 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| guest_star.create_session | do | POST `channels/{channelId:guid}/guest-star/session` | rbac:guest-star:write, guest-star:write |  |  |  |
| guest_star.get_session | get | GET `channels/{channelId:guid}/guest-star/session` | rbac:guest-star:read, guest-star:read |  |  |  |
| guest_star.end_session | do | DELETE `channels/{channelId:guid}/guest-star/sessions/{sessionId}` | rbac:guest-star:write, guest-star:write |  |  |  |
| guest_star.get_invites | get | GET `channels/{channelId:guid}/guest-star/sessions/{sessionId}/invites` | rbac:guest-star:read, guest-star:read |  |  |  |
| guest_star.send_invite | do | POST `channels/{channelId:guid}/guest-star/sessions/{sessionId}/invites` | rbac:guest-star:write, guest-star:write |  |  |  |
| guest_star.delete_invite | do | DELETE `channels/{channelId:guid}/guest-star/sessions/{sessionId}/invites/{guestTwitchUserId}` | rbac:guest-star:write, guest-star:write |  |  |  |
| guest_star.assign_slot | do | POST `channels/{channelId:guid}/guest-star/sessions/{sessionId}/slots` | rbac:guest-star:write, guest-star:write |  |  |  |
| guest_star.delete_slot | do | DELETE `channels/{channelId:guid}/guest-star/sessions/{sessionId}/slots/{slotId}` | rbac:guest-star:write, guest-star:write |  |  |  |
| guest_star.move_slot | do | PATCH `channels/{channelId:guid}/guest-star/sessions/{sessionId}/slots/{slotId}` | rbac:guest-star:write, guest-star:write |  |  |  |
| guest_star.update_slot_settings | do | PATCH `channels/{channelId:guid}/guest-star/sessions/{sessionId}/slots/{slotId}/settings` | rbac:guest-star:write, guest-star:write |  |  |  |
| guest_star.get_settings | get | GET `channels/{channelId:guid}/guest-star/settings` | rbac:guest-star:read, guest-star:read |  |  |  |
| guest_star.update_settings | do | PUT `channels/{channelId:guid}/guest-star/settings` | rbac:guest-star:write, guest-star:write |  |  |  |

## import (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| import.import_stream_elements | do | POST `channels/{channelId}/import/streamelements` | rbac:commands:write, commands:write |  |  |  |

## inbound_webhook (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| inbound_webhook.receive | do | POST `webhooks/in/{token}` | (anonymous) |  |  | Y |

## integration_oauth (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| integration_oauth.get_status | get | GET `channels/{channelId}/integrations/status` | rbac:integration:read, integration:read |  |  |  |
| integration_oauth.connect | do | POST `channels/{channelId}/integrations/{provider}/connect` | rbac:integration:write, integration:write |  |  |  |
| integration_oauth.disconnect | do | POST `channels/{channelId}/integrations/{provider}/disconnect` | rbac:integration:write, integration:write |  |  |  |
| integration_oauth.callback | get | GET `integrations/{provider}/callback` | (anonymous) |  |  | Y |

## integrations (6 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| integrations.list_integrations | get | GET `channels/{channelId}/integrations` | rbac:integration:read, integration:read |  |  |  |
| integrations.clear_spotify_credentials | do | DELETE `channels/{channelId}/integrations/spotify/credentials` | rbac:integration:write, integration:write |  |  |  |
| integrations.get_spotify_credentials | get | GET `channels/{channelId}/integrations/spotify/credentials` | rbac:integration:read, integration:read |  |  |  |
| integrations.set_spotify_credentials | do | PUT `channels/{channelId}/integrations/spotify/credentials` | rbac:integration:write, integration:write |  |  |  |
| integrations.disconnect | do | DELETE `channels/{channelId}/integrations/{integrationId}` | rbac:integration:write, integration:write |  | Y |  |
| integrations.get_disconnect_blast_radius | get | GET `channels/{channelId}/integrations/{integrationId}/blast-radius` | rbac:integration:read, integration:read |  | Y |  |

## invites (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| invites.get_invite | get | GET `billing/invites/{code}` | (anonymous) |  |  | Y |

## ipc_dev_mode (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| ipc_dev_mode.get_enabled | get | GET `system/ipc` | system:ipc:manage |  |  |  |
| ipc_dev_mode.create_key | do | POST `system/ipc/keys` | system:ipc:manage |  |  |  |
| ipc_dev_mode.list_keys | get | GET `system/ipc/keys` | system:ipc:manage |  |  |  |
| ipc_dev_mode.revoke_key | do | DELETE `system/ipc/keys/{keyId:guid}` | system:ipc:manage |  |  |  |

## kick_webhook (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| kick_webhook.receive | do | POST `webhooks/kick` | (anonymous) |  |  | Y |

## live_ops (22 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| live_ops.start_commercial | do | POST `channels/{channelId}/live-ops/ads/commercial` | rbac:live-ops:ads:write, live-ops:ads:write |  |  |  |
| live_ops.get_ad_schedule | get | GET `channels/{channelId}/live-ops/ads/schedule` | rbac:live-ops:ads:read, live-ops:ads:read |  |  |  |
| live_ops.snooze_next_ad | do | POST `channels/{channelId}/live-ops/ads/snooze` | rbac:live-ops:ads:write, live-ops:ads:write |  |  |  |
| live_ops.create_clip | do | POST `channels/{channelId}/live-ops/clips` | rbac:live-ops:clips:write, live-ops:clips:write |  |  |  |
| live_ops.create_stream_marker | do | POST `channels/{channelId}/live-ops/markers` | rbac:live-ops:marker:create, live-ops:marker:create |  |  |  |
| live_ops.create_poll | do | POST `channels/{channelId}/live-ops/polls` | rbac:live-ops:polls:write, live-ops:polls:write |  |  |  |
| live_ops.get_polls | get | GET `channels/{channelId}/live-ops/polls` | rbac:live-ops:polls:read, live-ops:polls:read |  |  |  |
| live_ops.end_poll | do | PATCH `channels/{channelId}/live-ops/polls/{pollId}/end` | rbac:live-ops:polls:write, live-ops:polls:write |  |  |  |
| live_ops.create_prediction | do | POST `channels/{channelId}/live-ops/predictions` | rbac:live-ops:predictions:write, live-ops:predictions:write |  |  |  |
| live_ops.get_predictions | get | GET `channels/{channelId}/live-ops/predictions` | rbac:live-ops:predictions:read, live-ops:predictions:read |  |  |  |
| live_ops.end_prediction | do | PATCH `channels/{channelId}/live-ops/predictions/{predictionId}/end` | rbac:live-ops:predictions:write, live-ops:predictions:write |  |  |  |
| live_ops.cancel_raid | do | DELETE `channels/{channelId}/live-ops/raids` | rbac:live-ops:raids:write, live-ops:raids:write |  |  |  |
| live_ops.start_raid | do | POST `channels/{channelId}/live-ops/raids` | rbac:live-ops:raids:write, live-ops:raids:write |  |  |  |
| live_ops.get_raid_scoring_rules | get | GET `channels/{channelId}/live-ops/raids/scoring-rules` | rbac:live-ops:raids:read, live-ops:raids:read |  |  |  |
| live_ops.update_raid_scoring_rules | do | PUT `channels/{channelId}/live-ops/raids/scoring-rules` | rbac:live-ops:raids:write, live-ops:raids:write |  |  |  |
| live_ops.get_schedule | get | GET `channels/{channelId}/live-ops/schedule` | rbac:live-ops:schedule:read, live-ops:schedule:read |  |  |  |
| live_ops.get_schedule_icalendar | get | GET `channels/{channelId}/live-ops/schedule/icalendar` | rbac:live-ops:schedule:read, live-ops:schedule:read |  |  |  |
| live_ops.subscribe_schedule_icalendar | get | GET `channels/{channelId}/live-ops/schedule/icalendar/subscribe` | (anonymous) |  |  | Y |
| live_ops.create_schedule_segment | do | POST `channels/{channelId}/live-ops/schedule/segment` | rbac:live-ops:schedule:write, live-ops:schedule:write |  |  |  |
| live_ops.delete_schedule_segment | do | DELETE `channels/{channelId}/live-ops/schedule/segment/{segmentId}` | rbac:live-ops:schedule:write, live-ops:schedule:write |  |  |  |
| live_ops.update_schedule_segment | do | PATCH `channels/{channelId}/live-ops/schedule/segment/{segmentId}` | rbac:live-ops:schedule:write, live-ops:schedule:write |  |  |  |
| live_ops.update_schedule_settings | do | PUT `channels/{channelId}/live-ops/schedule/settings` | rbac:live-ops:schedule:write, live-ops:schedule:write |  |  |  |

## marketplace (8 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| marketplace.search_items | get | GET `channels/{channelId}/marketplace/items` | rbac:bundles:read, bundles:read |  |  |  |
| marketplace.get_item | get | GET `channels/{channelId}/marketplace/items/{itemId}` | rbac:bundles:read, bundles:read |  |  |  |
| marketplace.install_item | do | POST `channels/{channelId}/marketplace/items/{itemId}/install` | rbac:bundles:import, bundles:import |  |  |  |
| marketplace.publish | do | POST `channels/{channelId}/marketplace/publish` | rbac:bundles:publish, bundles:publish |  |  |  |
| marketplace.clear_publisher_token | do | DELETE `channels/{channelId}/marketplace/publisher-token` | rbac:bundles:publish, bundles:publish |  |  |  |
| marketplace.get_publisher_token_status | get | GET `channels/{channelId}/marketplace/publisher-token` | rbac:bundles:publish, bundles:publish |  |  |  |
| marketplace.set_publisher_token | do | PUT `channels/{channelId}/marketplace/publisher-token` | rbac:bundles:publish, bundles:publish |  |  |  |
| marketplace.get_submission | get | GET `channels/{channelId}/marketplace/submissions/{submissionId}` | rbac:bundles:publish, bundles:publish |  |  |  |

## media_share (10 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| media_share.get_config | get | GET `media-share/config` | rbac:media:read, media:read |  |  |  |
| media_share.update_config | do | PUT `media-share/config` | rbac:media:write, media:write |  |  |  |
| media_share.get_next | get | GET `media-share/next` | rbac:media:read, media:read |  |  |  |
| media_share.get_player | get | GET `media-share/player` | rbac:media:read, media:read |  |  |  |
| media_share.get_queue | get | GET `media-share/queue` | rbac:media:read, media:read |  |  |  |
| media_share.approve | do | POST `media-share/{id:guid}/approve` | rbac:media:moderate, media:moderate |  |  |  |
| media_share.mark_played | do | POST `media-share/{id:guid}/played` | rbac:media:moderate, media:moderate |  |  |  |
| media_share.reject | do | POST `media-share/{id:guid}/reject` | rbac:media:moderate, media:moderate |  |  |  |
| media_share.reorder | do | POST `media-share/{id:guid}/reorder` | rbac:media:moderate, media:moderate |  |  |  |
| media_share.skip | do | POST `media-share/{id:guid}/skip` | rbac:media:moderate, media:moderate |  |  |  |

## moderation (80 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| moderation.list_actions | get | GET `channels/{channelId}/moderation/actions` | rbac:moderation:action:read, moderation:action:read |  |  |  |
| moderation.perform_action | do | POST `channels/{channelId}/moderation/actions` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.ban_user | do | POST `channels/{channelId}/moderation/actions/ban` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.mass_ban | do | POST `channels/{channelId}/moderation/actions/mass-ban` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.list_mass_ban_batches | get | GET `channels/{channelId}/moderation/actions/mass-ban/batches` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.preview_mass_ban | get | GET `channels/{channelId}/moderation/actions/mass-ban/channels` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.list_mass_ban_opt_ins | get | GET `channels/{channelId}/moderation/actions/mass-ban/opt-ins` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.opt_in_mass_ban_channel | do | PUT `channels/{channelId}/moderation/actions/mass-ban/opt-ins/{broadcasterLogin}` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.remove_mass_ban_opt_in | do | DELETE `channels/{channelId}/moderation/actions/mass-ban/opt-ins/{broadcasterLogin}` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.unban_user_scoped | do | POST `channels/{channelId}/moderation/actions/unban` | rbac:moderation:unban, moderation:unban |  |  |  |
| moderation.get_auto_shoutout | get | GET `channels/{channelId}/moderation/auto-shoutout` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.set_auto_shoutout | do | PUT `channels/{channelId}/moderation/auto-shoutout` | rbac:moderation:shoutout, moderation:shoutout |  |  |  |
| moderation.get_automod_config | get | GET `channels/{channelId}/moderation/automod` | rbac:moderation:automod:read, moderation:automod:read |  |  |  |
| moderation.save_automod_config | do | POST `channels/{channelId}/moderation/automod` | rbac:moderation:automod:write, moderation:automod:write |  |  |  |
| moderation.list_auto_mod_queue | get | GET `channels/{channelId}/moderation/automod/queue` | rbac:moderation:queue:read, moderation:queue:read |  |  |  |
| moderation.resolve_auto_mod_queue_item | do | POST `channels/{channelId}/moderation/automod/queue/{queueItemId:guid}/resolve` | rbac:moderation:queue:resolve, moderation:queue:resolve |  |  |  |
| moderation.get_twitch_auto_mod_settings | get | GET `channels/{channelId}/moderation/automod/twitch` | rbac:moderation:automod:twitch:read, moderation:automod:twitch:read |  |  |  |
| moderation.update_twitch_auto_mod_settings | do | PUT `channels/{channelId}/moderation/automod/twitch` | rbac:moderation:automod:twitch:manage, moderation:automod:twitch:manage |  |  |  |
| moderation.get_banned_users | get | GET `channels/{channelId}/moderation/bans` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.unban_user | do | DELETE `channels/{channelId}/moderation/bans/{userId}` | rbac:moderation:unban, moderation:unban |  |  |  |
| moderation.add_blocked_term | do | POST `channels/{channelId}/moderation/blocked-terms` | rbac:moderation:blocklist:write, moderation:blocklist:write |  |  |  |
| moderation.get_blocked_terms | get | GET `channels/{channelId}/moderation/blocked-terms` | rbac:moderation:filter:read, moderation:filter:read |  |  |  |
| moderation.add_blocked_term_everywhere | do | POST `channels/{channelId}/moderation/blocked-terms/all-moderated` | rbac:moderation:blocklist:write, moderation:blocklist:write |  |  |  |
| moderation.remove_blocked_term_everywhere | do | DELETE `channels/{channelId}/moderation/blocked-terms/all-moderated/{term}` | rbac:moderation:blocklist:write, moderation:blocklist:write |  |  |  |
| moderation.remove_blocked_term | do | DELETE `channels/{channelId}/moderation/blocked-terms/{term}` | rbac:moderation:blocklist:write, moderation:blocklist:write |  |  |  |
| moderation.clear_chat | do | POST `channels/{channelId}/moderation/chat/clear` | rbac:moderation:delete_message, moderation:delete_message |  |  |  |
| moderation.get_escalation_policy | get | GET `channels/{channelId}/moderation/escalation` | rbac:moderation:escalation:read, moderation:escalation:read |  |  |  |
| moderation.upsert_escalation_policy | do | PUT `channels/{channelId}/moderation/escalation` | rbac:moderation:escalation:write, moderation:escalation:write |  |  |  |
| moderation.reset_escalation | do | POST `channels/{channelId}/moderation/escalation/users/{userId:guid}/reset` | rbac:moderation:escalation:write, moderation:escalation:write |  |  |  |
| moderation.get_history | get | GET `channels/{channelId}/moderation/history` | rbac:moderation:history:read, moderation:history:read |  |  |  |
| moderation.get_history_for_user | get | GET `channels/{channelId}/moderation/history/{userId:guid}` | rbac:moderation:history:read, moderation:history:read |  |  |  |
| moderation.add_history_note | do | POST `channels/{channelId}/moderation/history/{userId:guid}/notes` | rbac:moderation:history:write, moderation:history:write |  |  |  |
| moderation.get_mod_log | get | GET `channels/{channelId}/moderation/log` | rbac:moderation:action:read, moderation:action:read |  |  |  |
| moderation.get_mass_ban_opt_in | get | GET `channels/{channelId}/moderation/mass-ban-opt-in` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.set_mass_ban_opt_in | do | PUT `channels/{channelId}/moderation/mass-ban-opt-in` | rbac:moderation:massban:optout, moderation:massban:optout |  |  |  |
| moderation.add_moderator | do | POST `channels/{channelId}/moderation/moderators` | rbac:moderation:moderator:write, moderation:moderator:write |  |  |  |
| moderation.get_moderators | get | GET `channels/{channelId}/moderation/moderators` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.remove_moderator | do | DELETE `channels/{channelId}/moderation/moderators/{userId}` | rbac:moderation:moderator:write, moderation:moderator:write |  |  |  |
| moderation.get_network_block_opt_in | get | GET `channels/{channelId}/moderation/network-block-opt-in` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.set_network_block_opt_in | do | PUT `channels/{channelId}/moderation/network-block-opt-in` | rbac:moderation:networkblock:optin, moderation:networkblock:optin |  |  |  |
| moderation.delete_user_note | do | DELETE `channels/{channelId}/moderation/notes/{noteId:int}` | rbac:moderation:note:write, moderation:note:write |  |  |  |
| moderation.update_user_note | do | PUT `channels/{channelId}/moderation/notes/{noteId:int}` | rbac:moderation:note:write, moderation:note:write |  |  |  |
| moderation.list_nuke_batches | get | GET `channels/{channelId}/moderation/nuke` | rbac:moderation:nuke:read, moderation:nuke:read |  |  |  |
| moderation.nuke | do | POST `channels/{channelId}/moderation/nuke` | rbac:moderation:nuke, moderation:nuke |  |  |  |
| moderation.revert_nuke | do | POST `channels/{channelId}/moderation/nuke/{batchId:guid}/revert` | rbac:moderation:nuke, moderation:nuke |  |  |  |
| moderation.get_protection_status | get | GET `channels/{channelId}/moderation/protection-status` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.file_report | do | POST `channels/{channelId}/moderation/reports` | rbac:moderation:report:file, moderation:report:file |  |  |  |
| moderation.list_reports | get | GET `channels/{channelId}/moderation/reports` | rbac:moderation:report:read, moderation:report:read |  |  |  |
| moderation.resolve_report | do | PATCH `channels/{channelId}/moderation/reports/{reportId:guid}` | rbac:moderation:report:triage, moderation:report:triage |  |  |  |
| moderation.create_rule | do | POST `channels/{channelId}/moderation/rules` | rbac:moderation:filter:write, moderation:filter:write |  |  |  |
| moderation.list_rules | get | GET `channels/{channelId}/moderation/rules` | rbac:moderation:filter:read, moderation:filter:read |  |  |  |
| moderation.delete_rule | do | DELETE `channels/{channelId}/moderation/rules/{ruleId:int}` | rbac:moderation:filter:write, moderation:filter:write |  |  |  |
| moderation.update_rule | do | PUT `channels/{channelId}/moderation/rules/{ruleId:int}` | rbac:moderation:filter:write, moderation:filter:write |  |  |  |
| moderation.get_shared_ban_settings | get | GET `channels/{channelId}/moderation/shared-bans` | rbac:moderation:sharedban:read, moderation:sharedban:read |  |  |  |
| moderation.save_shared_ban_settings | do | PUT `channels/{channelId}/moderation/shared-bans` | rbac:moderation:sharedban:write, moderation:sharedban:write |  |  |  |
| moderation.add_shared_ban_trusted_channel | do | POST `channels/{channelId}/moderation/shared-bans/trusted` | rbac:moderation:sharedban:write, moderation:sharedban:write |  |  |  |
| moderation.remove_shared_ban_trusted_channel | do | DELETE `channels/{channelId}/moderation/shared-bans/trusted/{trustedChannelId:guid}` | rbac:moderation:sharedban:write, moderation:sharedban:write |  |  |  |
| moderation.get_shield_mode | get | GET `channels/{channelId}/moderation/shield` | rbac:moderation:shieldmode:read, moderation:shieldmode:read |  |  |  |
| moderation.set_shield_mode | do | PATCH `channels/{channelId}/moderation/shield` | rbac:moderation:shieldmode:write, moderation:shieldmode:write |  |  |  |
| moderation.shoutout | do | POST `channels/{channelId}/moderation/shoutout` | rbac:moderation:shoutout, moderation:shoutout |  |  |  |
| moderation.get_shoutout_overrides | get | GET `channels/{channelId}/moderation/shoutout-overrides` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.set_shoutout_override | do | PUT `channels/{channelId}/moderation/shoutout-overrides` | rbac:moderation:shoutout, moderation:shoutout |  |  |  |
| moderation.delete_shoutout_override | do | DELETE `channels/{channelId}/moderation/shoutout-overrides/{targetTwitchUserId}` | rbac:moderation:shoutout, moderation:shoutout |  |  |  |
| moderation.get_shoutout_suggestions | get | GET `channels/{channelId}/moderation/shoutout-suggestions` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.dismiss_shoutout_suggestion | do | POST `channels/{channelId}/moderation/shoutout-suggestions/{twitchUserId}/dismiss` | rbac:moderation:shoutout, moderation:shoutout |  |  |  |
| moderation.get_shoutout_template | get | GET `channels/{channelId}/moderation/shoutout-template` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.set_shoutout_template | do | PUT `channels/{channelId}/moderation/shoutout-template` | rbac:moderation:shoutout, moderation:shoutout |  |  |  |
| moderation.get_own_name_spam_removal | get | GET `channels/{channelId}/moderation/spam-defense/own-name-removal` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.set_own_name_spam_removal | do | PUT `channels/{channelId}/moderation/spam-defense/own-name-removal` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.get_stats | get | GET `channels/{channelId}/moderation/stats` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.set_suspicious_status | do | POST `channels/{channelId}/moderation/suspicious` | rbac:moderation:suspicioususer:write, moderation:suspicioususer:write |  |  |  |
| moderation.clear_suspicious_status | do | DELETE `channels/{channelId}/moderation/suspicious/{userId}` | rbac:moderation:suspicioususer:write, moderation:suspicioususer:write |  |  |  |
| moderation.get_unban_requests | get | GET `channels/{channelId}/moderation/unban-requests` | rbac:moderation:unbanrequest:read, moderation:unbanrequest:read |  |  |  |
| moderation.resolve_unban_request | do | POST `channels/{channelId}/moderation/unban-requests/{unbanRequestId}/resolve` | rbac:moderation:unbanrequest:resolve, moderation:unbanrequest:resolve |  |  |  |
| moderation.get_user_context | get | GET `channels/{channelId}/moderation/users/{userId}/context` | rbac:moderation:usercontext:read, moderation:usercontext:read |  |  |  |
| moderation.add_user_note | do | POST `channels/{channelId}/moderation/users/{userId}/notes` | rbac:moderation:note:write, moderation:note:write |  |  |  |
| moderation.list_user_notes | get | GET `channels/{channelId}/moderation/users/{userId}/notes` | rbac:moderation:usercontext:read, moderation:usercontext:read |  |  |  |
| moderation.clear_moderation_standing | do | DELETE `channels/{channelId}/moderation/users/{userId}/standing` | rbac:moderation:suspicioususer:write, moderation:suspicioususer:write |  |  |  |
| moderation.set_moderation_standing | do | POST `channels/{channelId}/moderation/users/{userId}/standing` | rbac:moderation:suspicioususer:write, moderation:suspicioususer:write |  |  |  |
| moderation.warn_user | do | POST `channels/{channelId}/moderation/warn` | rbac:moderation:warn, moderation:warn |  |  |  |

## music (31 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| music.block_track | do | POST `channels/{channelId}/music/blocked-tracks` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.list_blocked_tracks | get | GET `channels/{channelId}/music/blocked-tracks` | rbac:music:config:read, music:config:read |  |  |  |
| music.unblock_track | do | DELETE `channels/{channelId}/music/blocked-tracks/{blockedTrackId:guid}` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.get_config | get | GET `channels/{channelId}/music/config` | rbac:music:config:read, music:config:read |  |  |  |
| music.update_config | do | PUT `channels/{channelId}/music/config` | rbac:music:config:write, music:config:write |  |  |  |
| music.get_config_defaults | get | GET `channels/{channelId}/music/config/defaults` | rbac:music:config:read, music:config:read |  |  |  |
| music.get_devices | get | GET `channels/{channelId}/music/devices` | rbac:music:remote:control, music:remote:control |  |  |  |
| music.get_history | get | GET `channels/{channelId}/music/history` | rbac:music:config:read, music:config:read |  |  |  |
| music.get_now_playing | get | GET `channels/{channelId}/music/now-playing` | rbac:music:queue:read, music:queue:read |  |  |  |
| music.pause | do | POST `channels/{channelId}/music/pause` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.play_context | do | POST `channels/{channelId}/music/play-context` | rbac:music:remote:control, music:remote:control |  |  |  |
| music.get_playlists | get | GET `channels/{channelId}/music/playlists` | rbac:music:library:write, music:library:write |  |  |  |
| music.previous | do | POST `channels/{channelId}/music/previous` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.add_to_queue | do | POST `channels/{channelId}/music/queue` | rbac:music:request:submit, music:request:submit |  |  |  |
| music.get_queue | get | GET `channels/{channelId}/music/queue` | rbac:music:queue:read, music:queue:read |  |  |  |
| music.remove_requester_songs | do | POST `channels/{channelId}/music/queue/remove-by-requester` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.set_requests_open | do | PUT `channels/{channelId}/music/queue/requests-open` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.remove_from_queue | do | DELETE `channels/{channelId}/music/queue/{position:int}` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.ban_queued_track | do | POST `channels/{channelId}/music/queue/{position:int}/ban` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.move_in_queue | do | POST `channels/{channelId}/music/queue/{position:int}/move` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.promote_to_top | do | POST `channels/{channelId}/music/queue/{position:int}/promote` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.set_repeat | do | PATCH `channels/{channelId}/music/repeat` | rbac:music:remote:control, music:remote:control |  |  |  |
| music.resume | do | POST `channels/{channelId}/music/resume` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.seek | do | POST `channels/{channelId}/music/seek` | rbac:music:remote:control, music:remote:control |  |  |  |
| music.set_shuffle | do | PATCH `channels/{channelId}/music/shuffle` | rbac:music:remote:control, music:remote:control |  |  |  |
| music.skip | do | POST `channels/{channelId}/music/skip` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.get_sr_page_token | get | GET `channels/{channelId}/music/sr-page-token` | rbac:music:token:read, music:token:read |  |  |  |
| music.rotate_sr_page_token | do | POST `channels/{channelId}/music/sr-page-token/rotate` | rbac:music:token:rotate, music:token:rotate |  |  |  |
| music.get_top_requesters | get | GET `channels/{channelId}/music/top-requesters` | rbac:music:config:read, music:config:read |  |  |  |
| music.transfer | do | POST `channels/{channelId}/music/transfer` | rbac:music:remote:control, music:remote:control |  |  |  |
| music.set_volume | do | PUT `channels/{channelId}/music/volume` | rbac:music:remote:control, music:remote:control |  |  |  |

## notifications (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| notifications.get_action_required_items | get | GET `channels/{channelId}/notifications/action-required` | rbac:dashboard:read, dashboard:read |  |  |  |
| notifications.dismiss_action_required_items | do | POST `channels/{channelId}/notifications/action-required/dismiss` | rbac:notifications:dismiss, notifications:dismiss |  |  |  |

## oauth_relay (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| oauth_relay.get | get | GET `oauth-relay` | (anonymous) |  |  | Y |
| oauth_relay.get_script | get | GET `oauth-relay.js` | (anonymous) |  |  | Y |

## obs (44 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| obs.rotate_bridge_token | do | POST `channels/{channelId:guid}/obs/bridge/rotate-token` | rbac:obs:config:write, obs:config:write |  |  |  |
| obs.get_bridge_setup | get | GET `channels/{channelId:guid}/obs/bridge/setup` | rbac:obs:config:write, obs:config:write |  |  |  |
| obs.get_bridge_status | get | GET `channels/{channelId:guid}/obs/bridge/status` | rbac:obs:config:read, obs:config:read |  |  |  |
| obs.get_connection | get | GET `channels/{channelId:guid}/obs/connection` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.upsert_connection | do | PUT `channels/{channelId:guid}/obs/connection` | rbac:obs:config:write, obs:config:write |  |  |  |
| obs.get_hotkeys | get | GET `channels/{channelId:guid}/obs/hotkeys` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.trigger_hotkey | do | POST `channels/{channelId:guid}/obs/hotkeys/trigger` | rbac:obs:control, obs:control |  |  |  |
| obs.get_inputs | get | GET `channels/{channelId:guid}/obs/inputs` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.trigger_media_action | do | POST `channels/{channelId:guid}/obs/inputs/media` | rbac:obs:control, obs:control |  |  |  |
| obs.set_input_mute | do | POST `channels/{channelId:guid}/obs/inputs/mute` | rbac:obs:control, obs:control |  |  |  |
| obs.refresh_browser_input | do | POST `channels/{channelId:guid}/obs/inputs/refresh-browser` | rbac:obs:control, obs:control |  |  |  |
| obs.set_input_volume | do | POST `channels/{channelId:guid}/obs/inputs/volume` | rbac:obs:control, obs:control |  |  |  |
| obs.install_overlays | do | POST `channels/{channelId:guid}/obs/overlays/install` | rbac:obs:control, obs:control |  |  |  |
| obs.probe | get | GET `channels/{channelId:guid}/obs/probe` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.get_profiles | get | GET `channels/{channelId:guid}/obs/profiles` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.set_current_profile | do | POST `channels/{channelId:guid}/obs/profiles/current` | rbac:obs:control, obs:control |  |  |  |
| obs.set_recording | do | POST `channels/{channelId:guid}/obs/recording` | rbac:obs:control:broadcast, obs:control:broadcast |  |  |  |
| obs.set_replay_buffer | do | POST `channels/{channelId:guid}/obs/replay-buffer` | rbac:obs:control, obs:control |  |  |  |
| obs.save_replay_buffer | do | POST `channels/{channelId:guid}/obs/replay-buffer/save` | rbac:obs:control, obs:control |  |  |  |
| obs.raw_request | do | POST `channels/{channelId:guid}/obs/request` | rbac:obs:control:broadcast, obs:control:broadcast |  |  |  |
| obs.raw_request_batch | do | POST `channels/{channelId:guid}/obs/request/batch` | rbac:obs:control:broadcast, obs:control:broadcast |  |  |  |
| obs.call_vendor | do | POST `channels/{channelId:guid}/obs/request/vendor` | rbac:obs:control:broadcast, obs:control:broadcast |  |  |  |
| obs.switch_scene | do | POST `channels/{channelId:guid}/obs/scene` | rbac:obs:control, obs:control |  |  |  |
| obs.get_scene_collections | get | GET `channels/{channelId:guid}/obs/scene-collections` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.set_current_scene_collection | do | POST `channels/{channelId:guid}/obs/scene-collections/current` | rbac:obs:control, obs:control |  |  |  |
| obs.get_scene_items | get | GET `channels/{channelId:guid}/obs/scene-items` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.set_scene_item_enabled | do | POST `channels/{channelId:guid}/obs/scene-items/enabled` | rbac:obs:control, obs:control |  |  |  |
| obs.set_scene_item_locked | do | POST `channels/{channelId:guid}/obs/scene-items/locked` | rbac:obs:control, obs:control |  |  |  |
| obs.set_source_visibility | do | POST `channels/{channelId:guid}/obs/scene-items/visibility` | rbac:obs:control, obs:control |  |  |  |
| obs.get_scene_transitions | get | GET `channels/{channelId:guid}/obs/scene-transitions` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.set_current_transition | do | POST `channels/{channelId:guid}/obs/scene-transitions/current` | rbac:obs:control, obs:control |  |  |  |
| obs.set_preview_scene | do | POST `channels/{channelId:guid}/obs/scene/preview` | rbac:obs:control, obs:control |  |  |  |
| obs.get_scenes | get | GET `channels/{channelId:guid}/obs/scenes` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.get_source_filters | get | GET `channels/{channelId:guid}/obs/source-filters` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.set_filter_enabled | do | POST `channels/{channelId:guid}/obs/source-filters/enabled` | rbac:obs:control, obs:control |  |  |  |
| obs.capture_screenshot | do | POST `channels/{channelId:guid}/obs/source-screenshot` | rbac:obs:control, obs:control |  |  |  |
| obs.get_state | get | GET `channels/{channelId:guid}/obs/state` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.get_stats | get | GET `channels/{channelId:guid}/obs/stats` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.set_streaming | do | POST `channels/{channelId:guid}/obs/streaming` | rbac:obs:control:broadcast, obs:control:broadcast |  |  |  |
| obs.get_studio_mode | get | GET `channels/{channelId:guid}/obs/studio-mode` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.set_studio_mode | do | POST `channels/{channelId:guid}/obs/studio-mode` | rbac:obs:control, obs:control |  |  |  |
| obs.trigger_studio_transition | do | POST `channels/{channelId:guid}/obs/studio-mode/transition` | rbac:obs:control, obs:control |  |  |  |
| obs.set_virtual_cam | do | POST `channels/{channelId:guid}/obs/virtual-cam` | rbac:obs:control, obs:control |  |  |  |
| obs.get_virtual_cam_status | get | GET `channels/{channelId:guid}/obs/virtual-cam/status` | rbac:obs:scene:read, obs:scene:read |  |  |  |

## obs_bridge_host (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| obs_bridge_host.get | get | GET `obs-bridge` | (anonymous) |  |  | Y |

## overlay (8 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay.get_bundle | get | GET `overlay/bundle/{widgetId}` | (anonymous) |  |  | Y |
| overlay.get_manifest | get | GET `overlay/manifest` | (anonymous) |  |  | Y |
| overlay.get_now_playing_snapshot | get | GET `overlay/now-playing` | (anonymous) |  |  | Y |
| overlay.get_queue_snapshot | get | GET `overlay/queue` | (anonymous) |  |  | Y |
| overlay.get_spotify_playback_token | get | GET `overlay/spotify-token` | (anonymous) |  |  | Y |
| overlay.get_script_storage_value | get | GET `overlay/storage/{key}` | (anonymous) |  |  | Y |
| overlay.get_stream_stats | get | GET `overlay/stream-stats` | (anonymous) |  |  | Y |
| overlay.render_template | get | GET `overlay/template-render` | (anonymous) |  |  | Y |

## overlay_drop_pack (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay_drop_pack.get | get | GET `overlay/drop-packs/{packId}/{file}` | (anonymous) |  |  | Y |

## overlay_host (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay_host.get | get | GET `overlay` | (anonymous) |  |  | Y |

## overlay_images (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay_images.get | get | GET `overlay/images` | (anonymous) |  |  | Y |

## overlay_sdk (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay_sdk.get | get | GET `overlay/sdk.js` | (anonymous) |  |  | Y |

## overlay_theme (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay_theme.get_stylesheet | get | GET `overlay/theme.css` | (anonymous) |  |  | Y |
| overlay_theme.get_font | get | GET `overlay/theme/font-{range}.woff2` | (anonymous) |  |  | Y |

## overlay_theme_color (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay_theme_color.get | get | GET `overlay-theme-color` | rbac:widget:read, widget:read |  |  |  |
| overlay_theme_color.update | do | PUT `overlay-theme-color` | rbac:widget:write, widget:write |  |  |  |

## overlay_ticket (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay_ticket.issue_ticket | do | POST `overlay/ticket` | (anonymous) |  |  | Y |

## overlay_vue_runtime (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay_vue_runtime.get | get | GET `overlay/vue.js` | (anonymous) |  |  | Y |

## permissions (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| permissions.grant_permission | do | POST `channels/{channelId}/permissions` | rbac:roles:manage, roles:manage |  |  |  |
| permissions.list_permissions | get | GET `channels/{channelId}/permissions` | rbac:roles:read, roles:read |  |  |  |
| permissions.revoke_permission | do | DELETE `channels/{channelId}/permissions/{userId}` | rbac:roles:manage, roles:manage |  |  |  |

## permits (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| permits.list | get | GET `channels/{channelId}/permits` | rbac:roles:read, roles:read |  |  |  |
| permits.grant_capability | do | POST `channels/{channelId}/permits/capability` | rbac:permit:issue, permit:issue |  |  |  |
| permits.grant_role | do | POST `channels/{channelId}/permits/role` | rbac:permit:issue, permit:issue |  |  |  |
| permits.revoke | do | DELETE `channels/{channelId}/permits/{userId:guid}` | rbac:permit:issue, permit:issue |  |  |  |

## pick_lists (7 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| pick_lists.create_pick_list | do | POST `picklists` | rbac:picklists:write, picklists:write |  |  |  |
| pick_lists.list_pick_lists | get | GET `picklists` | rbac:picklists:read, picklists:read |  |  |  |
| pick_lists.delete_pick_list | do | DELETE `picklists/{id:guid}` | rbac:picklists:delete, picklists:delete |  | Y |  |
| pick_lists.get_pick_list | get | GET `picklists/{id:guid}` | rbac:picklists:read, picklists:read |  |  |  |
| pick_lists.update_pick_list | do | PUT `picklists/{id:guid}` | rbac:picklists:write, picklists:write |  |  |  |
| pick_lists.get_delete_blast_radius | get | GET `picklists/{id:guid}/blast-radius` | rbac:picklists:read, picklists:read |  | Y |  |
| pick_lists.preview_pick | get | GET `picklists/{id:guid}/pick` | rbac:picklists:read, picklists:read |  |  |  |

## pipeline_executions (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| pipeline_executions.list_executions | get | GET `channels/{channelId}/pipeline-executions` | rbac:pipelines:read, pipelines:read |  |  |  |
| pipeline_executions.get_execution | get | GET `channels/{channelId}/pipeline-executions/{id:long}` | rbac:pipelines:read, pipelines:read |  |  |  |

## pipeline_options (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| pipeline_options.get_options | get | GET `pipelines/options/{kind}` | rbac:pipelines:read, pipelines:read |  |  |  |

## pipelines (11 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| pipelines.create_pipeline | do | POST `channels/{channelId}/pipelines` | rbac:pipelines:write, pipelines:write |  |  |  |
| pipelines.list_pipelines | get | GET `channels/{channelId}/pipelines` | rbac:pipelines:read, pipelines:read |  |  |  |
| pipelines.list_action_catalogue | get | GET `channels/{channelId}/pipelines/actions` | rbac:pipelines:read, pipelines:read |  |  |  |
| pipelines.validate_pipeline | do | POST `channels/{channelId}/pipelines/validate` | rbac:pipelines:validate, pipelines:validate |  |  |  |
| pipelines.delete_pipeline | do | DELETE `channels/{channelId}/pipelines/{id:guid}` | rbac:pipelines:write, pipelines:write |  | Y |  |
| pipelines.get_pipeline | get | GET `channels/{channelId}/pipelines/{id:guid}` | rbac:pipelines:read, pipelines:read |  |  |  |
| pipelines.update_pipeline | do | PUT `channels/{channelId}/pipelines/{id:guid}` | rbac:pipelines:write, pipelines:write |  |  |  |
| pipelines.get_pipeline_blast_radius | get | GET `channels/{channelId}/pipelines/{id:guid}/blast-radius` | rbac:pipelines:write, pipelines:write |  | Y |  |
| pipelines.get_platform_default | get | GET `channels/{channelId}/pipelines/{id:guid}/platform-default` | rbac:pipelines:read, pipelines:read |  |  |  |
| pipelines.restore_platform_default | do | POST `channels/{channelId}/pipelines/{id:guid}/platform-default/restore` | rbac:pipelines:write, pipelines:write |  |  |  |
| pipelines.test_run_pipeline | do | POST `channels/{channelId}/pipelines/{id:guid}/test-run` | rbac:pipelines:write, pipelines:write |  |  |  |

## platform_admin (19 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| platform_admin.end_tenant_access | do | DELETE `admin/access/{accessGrantId:guid}` | tenant:access |  |  |  |
| platform_admin.search_audit | get | GET `admin/audit` | audit:read |  |  |  |
| platform_admin.end_impersonation | do | DELETE `admin/impersonation/{accessGrantId:guid}` | user:impersonate |  |  |  |
| platform_admin.get_support_contact | get | GET `admin/support-contact` | tenant:read |  |  |  |
| platform_admin.set_support_contact | do | PUT `admin/support-contact` | tenant:suspend |  |  |  |
| platform_admin.list_tenants | get | GET `admin/tenants` | tenant:read |  |  |  |
| platform_admin.get_tenant | get | GET `admin/tenants/{broadcasterId:guid}` | tenant:read |  |  |  |
| platform_admin.begin_tenant_access | do | POST `admin/tenants/{broadcasterId:guid}/access` | tenant:access |  |  |  |
| platform_admin.erase_tenant | do | POST `admin/tenants/{broadcasterId:guid}/erase` | tenant:erase |  | Y |  |
| platform_admin.preview_erase_tenant | get | GET `admin/tenants/{broadcasterId:guid}/erase/preview` | tenant:erase |  |  |  |
| platform_admin.export_tenant | get | GET `admin/tenants/{broadcasterId:guid}/export` | tenant:erase |  |  |  |
| platform_admin.list_tenant_limit_overrides | get | GET `admin/tenants/{broadcasterId:guid}/limits` | tenant:read |  |  |  |
| platform_admin.set_tenant_limit_override | do | PUT `admin/tenants/{broadcasterId:guid}/limits` | tenant:quota:manage |  |  |  |
| platform_admin.clear_tenant_limit_override | do | DELETE `admin/tenants/{broadcasterId:guid}/limits/{limitKey}` | tenant:quota:manage |  |  |  |
| platform_admin.list_tenant_members | get | GET `admin/tenants/{broadcasterId:guid}/members` | tenant:read |  |  |  |
| platform_admin.reinstate_tenant | do | POST `admin/tenants/{broadcasterId:guid}/reinstate` | tenant:suspend |  |  |  |
| platform_admin.force_remigration | do | POST `admin/tenants/{broadcasterId:guid}/remigrate` | tenant:remigrate |  |  |  |
| platform_admin.suspend_tenant | do | POST `admin/tenants/{broadcasterId:guid}/suspend` | tenant:suspend |  |  |  |
| platform_admin.impersonate | do | POST `admin/users/{userId:guid}/impersonate` | user:impersonate |  |  |  |

## platform_analytics (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| platform_analytics.get_stats | get | GET `platform/analytics/stats` | platform:analytics:read |  |  |  |

## platform_audio_assets (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| platform_audio_assets.list | get | GET `platform/content/audio-assets` | content:read |  |  |  |
| platform_audio_assets.upload | do | POST `platform/content/audio-assets` | content:author |  |  |  |
| platform_audio_assets.delete | do | DELETE `platform/content/audio-assets/{id:guid}` | content:author |  |  |  |

## platform_content (10 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| platform_content.create_definition | do | POST `platform/content/definitions` | content:author |  |  |  |
| platform_content.list_definitions | get | GET `platform/content/definitions` | content:read |  |  |  |
| platform_content.get_definition | get | GET `platform/content/definitions/{id:guid}` | content:read |  |  |  |
| platform_content.retire_definition | do | DELETE `platform/content/definitions/{id:guid}` | content:author |  |  |  |
| platform_content.draft_version | do | POST `platform/content/definitions/{id:guid}/versions` | content:author |  |  |  |
| platform_content.get_version | get | GET `platform/content/definitions/{id:guid}/versions/{versionId:guid}` | content:read |  |  |  |
| platform_content.publish | do | POST `platform/content/definitions/{id:guid}/versions/{versionId:guid}/publish` | content:publish |  |  |  |
| platform_content.preview_publish | do | POST `platform/content/definitions/{id:guid}/versions/{versionId:guid}/publish-preview` | content:author |  |  |  |
| platform_content.list_event_response_types | get | GET `platform/content/event-response-types` | content:read |  |  |  |
| platform_content.get_publish_job | get | GET `platform/content/publish-jobs/{id:guid}` | content:read |  |  |  |

## platform_iam (8 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| platform_iam.assign_role | do | POST `platform/iam/assignments` | iam:manage |  |  |  |
| platform_iam.revoke_assignment | do | DELETE `platform/iam/assignments/{assignmentId:guid}` | iam:manage |  |  |  |
| platform_iam.create_principal | do | POST `platform/iam/principals` | iam:principal:create |  |  |  |
| platform_iam.list_principals | get | GET `platform/iam/principals` | iam:manage |  |  |  |
| platform_iam.deactivate_principal | do | POST `platform/iam/principals/{principalId:guid}/deactivate` | iam:manage |  |  |  |
| platform_iam.get_effective_permissions | get | GET `platform/iam/principals/{principalId:guid}/permissions` | iam:manage |  |  |  |
| platform_iam.reactivate_principal | do | POST `platform/iam/principals/{principalId:guid}/reactivate` | iam:manage |  |  |  |
| platform_iam.list_roles | get | GET `platform/iam/roles` | iam:manage |  |  |  |

## platform_templates (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| platform_templates.list | get | GET `channels/{channelId}/platform-templates` | rbac:dashboard:read, dashboard:read |  |  |  |
| platform_templates.list_updates | get | GET `channels/{channelId}/platform-templates/updates` | rbac:dashboard:read, dashboard:read |  |  |  |
| platform_templates.apply_update | do | POST `channels/{channelId}/platform-templates/{definitionId:guid}/copies/{rowId:guid}/update` | (none) |  |  |  |
| platform_templates.install | do | POST `channels/{channelId}/platform-templates/{definitionId:guid}/install` | (none) |  |  |  |

## player_buttons (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| player_buttons.get | get | GET `channels/{channelId}/music/player-buttons` | rbac:music:queue:read, music:queue:read |  |  |  |
| player_buttons.replace | do | PUT `channels/{channelId}/music/player-buttons` | rbac:music:config:write, music:config:write |  |  |  |

## poll_prediction_history (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| poll_prediction_history.get_history | get | GET `channels/{channelId}/live-ops/history` | rbac:live-ops:polls:read, live-ops:polls:read |  |  |  |

## pronouns (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| pronouns.get_catalog | get | GET `pronouns/catalog` | (anonymous) |  |  | Y |
| pronouns.get_me | get | GET `pronouns/me` | (none) |  |  |  |
| pronouns.put_me | do | PUT `pronouns/me` | rbac:pronouns:self:write, pronouns:self:write |  |  |  |

## public_song_request (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| public_song_request.get_page_by_channel | get | GET `public/sr/by-channel/{channelName}` | (anonymous) |  |  | Y |
| public_song_request.submit_by_channel | do | POST `public/sr/by-channel/{channelName}` | (anonymous) |  |  | Y |
| public_song_request.get_page | get | GET `public/sr/{token}` | (anonymous) |  |  | Y |
| public_song_request.submit | do | POST `public/sr/{token}` | (anonymous) |  |  | Y |

## quotes (6 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| quotes.add_quote | do | POST `quotes` | rbac:quotes:write, quotes:write |  |  |  |
| quotes.list_quotes | get | GET `quotes` | rbac:quotes:read, quotes:read |  |  |  |
| quotes.get_random_quote | get | GET `quotes/random` | rbac:quotes:read, quotes:read |  |  |  |
| quotes.delete_quote | do | DELETE `quotes/{number:int}` | rbac:quotes:delete, quotes:delete |  |  |  |
| quotes.edit_quote | do | PUT `quotes/{number:int}` | rbac:quotes:write, quotes:write |  |  |  |
| quotes.get_quote | get | GET `quotes/{number:int}` | rbac:quotes:read, quotes:read |  |  |  |

## raid_assessments (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| raid_assessments.list_assessments | get | GET `channels/{channelId}/moderation/raid-assessments` | rbac:moderation:queue:read, moderation:queue:read |  |  |  |

## read_aloud (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| read_aloud.speak | do | POST `api/v1/public/read-aloud` | (anonymous) |  |  | Y |
| read_aloud.speak_cached | get | GET `api/v1/public/read-aloud` | (anonymous) |  |  | Y |

## render_manifest (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| render_manifest.get_manifest | get | GET `channels/{channelId}/render-manifest` | (none) |  |  |  |

## rewards (20 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| rewards.create_reward | do | POST `channels/{channelId}/rewards` | rbac:reward:manage, reward:manage |  |  |  |
| rewards.list_rewards | get | GET `channels/{channelId}/rewards` | rbac:reward:read, reward:read |  |  |  |
| rewards.get_availability | get | GET `channels/{channelId}/rewards/availability` | rbac:reward:read, reward:read |  |  |  |
| rewards.import_rewards | do | POST `channels/{channelId}/rewards/import` | rbac:reward:sync, reward:sync |  |  |  |
| rewards.get_leaderboard | get | GET `channels/{channelId}/rewards/leaderboard` | rbac:reward:read, reward:read |  |  |  |
| rewards.list_redemption_timers | get | GET `channels/{channelId}/rewards/redemption-timers` | rbac:reward:read, reward:read |  |  |  |
| rewards.cancel_redemption_timer | do | POST `channels/{channelId}/rewards/redemption-timers/{timerId:guid}/cancel` | rbac:reward:manage, reward:manage |  |  |  |
| rewards.complete_redemption_timer | do | POST `channels/{channelId}/rewards/redemption-timers/{timerId:guid}/complete` | rbac:reward:manage, reward:manage |  |  |  |
| rewards.pause_redemption_timer | do | POST `channels/{channelId}/rewards/redemption-timers/{timerId:guid}/pause` | rbac:reward:manage, reward:manage |  |  |  |
| rewards.resume_redemption_timer | do | POST `channels/{channelId}/rewards/redemption-timers/{timerId:guid}/resume` | rbac:reward:manage, reward:manage |  |  |  |
| rewards.list_redemptions | get | GET `channels/{channelId}/rewards/redemptions` | rbac:reward:read, reward:read |  |  |  |
| rewards.fulfill_redemption | do | POST `channels/{channelId}/rewards/redemptions/{redemptionId}/fulfill` | rbac:reward:redemption:fulfill, reward:redemption:fulfill |  |  |  |
| rewards.refund_redemption | do | POST `channels/{channelId}/rewards/redemptions/{redemptionId}/refund` | rbac:reward:redemption:refund, reward:redemption:refund |  |  |  |
| rewards.sync_rewards | do | POST `channels/{channelId}/rewards/sync` | rbac:reward:sync, reward:sync |  |  |  |
| rewards.delete_reward | do | DELETE `channels/{channelId}/rewards/{rewardId}` | rbac:reward:manage, reward:manage |  | Y |  |
| rewards.get_reward | get | GET `channels/{channelId}/rewards/{rewardId}` | rbac:reward:read, reward:read |  |  |  |
| rewards.patch_reward | do | PATCH `channels/{channelId}/rewards/{rewardId}` | rbac:reward:manage, reward:manage |  |  |  |
| rewards.update_reward | do | PUT `channels/{channelId}/rewards/{rewardId}` | rbac:reward:manage, reward:manage |  |  |  |
| rewards.get_reward_delete_blast_radius | get | GET `channels/{channelId}/rewards/{rewardId}/blast-radius` | rbac:reward:manage, reward:manage |  | Y |  |
| rewards.recreate_reward | do | POST `channels/{channelId}/rewards/{rewardId}/recreate` | rbac:reward:sync, reward:sync |  |  |  |

## roles (5 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| roles.list | get | GET `channels/{channelId}/roles` | rbac:roles:read, roles:read |  |  |  |
| roles.set_role | do | PUT `channels/{channelId}/roles` | rbac:roles:manage, roles:manage |  |  |  |
| roles.effective_me | get | GET `channels/{channelId}/roles/effective/me` | (none) |  |  |  |
| roles.effective | get | GET `channels/{channelId}/roles/effective/{userId:guid}` | rbac:roles:read, roles:read |  |  |  |
| roles.remove_role | do | DELETE `channels/{channelId}/roles/{userId:guid}` | rbac:roles:manage, roles:manage |  |  |  |

## savings_jars (12 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| savings_jars.create_jar | do | POST `channels/{channelId}/economy/jars` | rbac:economy:jars:create, economy:jars:create |  |  |  |
| savings_jars.list_jars | get | GET `channels/{channelId}/economy/jars` | rbac:economy:jars:read, economy:jars:read |  |  |  |
| savings_jars.revoke_membership | do | DELETE `channels/{channelId}/economy/jars/memberships/{membershipId:guid}` | rbac:economy:jars:membership:revoke, economy:jars:membership:revoke |  |  |  |
| savings_jars.accept_membership | do | POST `channels/{channelId}/economy/jars/memberships/{membershipId:guid}/accept` | rbac:economy:jars:membership:accept, economy:jars:membership:accept |  |  |  |
| savings_jars.delete_jar | do | DELETE `channels/{channelId}/economy/jars/{jarId:guid}` | rbac:economy:jars:delete, economy:jars:delete |  | Y |  |
| savings_jars.get_jar | get | GET `channels/{channelId}/economy/jars/{jarId:guid}` | rbac:economy:jars:read, economy:jars:read |  |  |  |
| savings_jars.update_jar | do | PATCH `channels/{channelId}/economy/jars/{jarId:guid}` | rbac:economy:jars:update, economy:jars:update |  |  |  |
| savings_jars.get_delete_jar_blast_radius | get | GET `channels/{channelId}/economy/jars/{jarId:guid}/blast-radius` | rbac:economy:jars:read, economy:jars:read |  | Y |  |
| savings_jars.contribute | do | POST `channels/{channelId}/economy/jars/{jarId:guid}/contribute` | rbac:economy:jars:contribute, economy:jars:contribute |  |  |  |
| savings_jars.get_history | get | GET `channels/{channelId}/economy/jars/{jarId:guid}/history` | rbac:economy:jars:history:read, economy:jars:history:read |  |  |  |
| savings_jars.invite | do | POST `channels/{channelId}/economy/jars/{jarId:guid}/invite` | rbac:economy:jars:invite, economy:jars:invite |  |  |  |
| savings_jars.withdraw | do | POST `channels/{channelId}/economy/jars/{jarId:guid}/withdraw` | rbac:economy:jars:withdraw, economy:jars:withdraw |  |  |  |

## sdk (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| sdk.get_event_catalog | get | GET `sdk/event-catalog` | rbac:sdk:read, sdk:read |  |  |  |
| sdk.get_types | get | GET `sdk/types.d.ts` | rbac:sdk:read, sdk:read |  |  |  |

## sound_clips (9 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| sound_clips.list | get | GET `sound-clips` | rbac:sounds:read, sounds:read |  |  |  |
| sound_clips.upload | do | POST `sound-clips` | rbac:sounds:write, sounds:write |  |  |  |
| sound_clips.stop | do | POST `sound-clips/stop` | rbac:sounds:write, sounds:write |  |  |  |
| sound_clips.stream | get | GET `sound-clips/stream/{*storageKey}` | (anonymous) |  |  | Y |
| sound_clips.delete | do | DELETE `sound-clips/{id:guid}` | rbac:sounds:write, sounds:write |  | Y |  |
| sound_clips.get | get | GET `sound-clips/{id:guid}` | rbac:sounds:read, sounds:read |  |  |  |
| sound_clips.update | do | PUT `sound-clips/{id:guid}` | rbac:sounds:write, sounds:write |  |  |  |
| sound_clips.get_delete_blast_radius | get | GET `sound-clips/{id:guid}/blast-radius` | rbac:sounds:write, sounds:write |  | Y |  |
| sound_clips.preview | do | POST `sound-clips/{id:guid}/preview` | rbac:sounds:write, sounds:write |  |  |  |

## spam_defense (10 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| spam_defense.get_campaigns | get | GET `channels/{channelId}/spam-defense/campaigns` | rbac:spam:detections:read, spam:detections:read |  |  |  |
| spam_defense.get_detections | get | GET `channels/{channelId}/spam-defense/detections` | rbac:spam:detections:read, spam:detections:read |  |  |  |
| spam_defense.overturn_detection | do | POST `channels/{channelId}/spam-defense/detections/{detectionId}/overturn` | rbac:spam:detections:manage, spam:detections:manage |  |  |  |
| spam_defense.get_follow_bot_blocks | get | GET `channels/{channelId}/spam-defense/follow-bot-blocks` | rbac:spam:detections:read, spam:detections:read |  |  |  |
| spam_defense.restore_follow_bot_batch | do | POST `channels/{channelId}/spam-defense/follow-bot-blocks/{batchId}/restore` | rbac:spam:detections:manage, spam:detections:manage |  |  |  |
| spam_defense.engage_lockdown | do | POST `channels/{channelId}/spam-defense/lockdown` | rbac:spam:lockdown:manage, spam:lockdown:manage |  |  |  |
| spam_defense.get_lockdown | get | GET `channels/{channelId}/spam-defense/lockdown` | rbac:spam:lockdown:read, spam:lockdown:read |  |  |  |
| spam_defense.end_lockdown | do | POST `channels/{channelId}/spam-defense/lockdown/end` | rbac:spam:lockdown:manage, spam:lockdown:manage |  |  |  |
| spam_defense.get_policy | get | GET `channels/{channelId}/spam-defense/policy` | rbac:spam:policy:read, spam:policy:read |  |  |  |
| spam_defense.update_policy | do | PUT `channels/{channelId}/spam-defense/policy` | rbac:spam:policy:manage, spam:policy:manage |  |  |  |

## stream (8 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| stream.get_stream_info | get | GET `channels/{channelId}/stream` | rbac:stream:read, stream:read |  |  |  |
| stream.update_stream_info | do | PUT `channels/{channelId}/stream` | rbac:channel:title:write, channel:title:write |  |  |  |
| stream.search_categories | get | GET `channels/{channelId}/stream/categories` | rbac:stream:read, stream:read |  |  |  |
| stream.search_channels | get | GET `channels/{channelId}/stream/channels` | rbac:stream:read, stream:read |  |  |  |
| stream.update_game | do | PATCH `channels/{channelId}/stream/game` | rbac:channel:game:write, channel:game:write |  |  |  |
| stream.get_status | get | GET `channels/{channelId}/stream/status` | rbac:stream:read, stream:read |  |  |  |
| stream.update_tags | do | PATCH `channels/{channelId}/stream/tags` | rbac:channel:tags:write, channel:tags:write |  |  |  |
| stream.update_title | do | PATCH `channels/{channelId}/stream/title` | rbac:channel:title:write, channel:title:write |  |  |  |

## stream_playlist (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| stream_playlist.playlist | get | GET `api/v1/stream/playlist/{encoded}/index.m3u8` | (anonymous) |  |  | Y |

## supporters (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| supporters.list_connections | get | GET `supporters/connections` | rbac:supporters:read, supporters:read |  |  |  |
| supporters.upsert_connection | do | PUT `supporters/connections` | rbac:supporters:config:write, supporters:config:write |  |  |  |
| supporters.delete_connection | do | DELETE `supporters/connections/{sourceKey}` | rbac:supporters:config:write, supporters:config:write |  |  |  |
| supporters.list_events | get | GET `supporters/events` | rbac:supporters:read, supporters:read |  |  |  |

## system (12 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| system.get_pronouns | get | GET `system/pronouns` | (anonymous) |  |  | Y |
| system.get_bot_oauth_url | get | GET `system/setup/bot/oauth-url` | (anonymous) |  |  | Y |
| system.get_bot_status | get | GET `system/setup/bot/status` | (anonymous) |  |  | Y |
| system.complete_setup | do | POST `system/setup/complete` | (anonymous) |  |  | Y |
| system.save_discord_credentials | do | PUT `system/setup/credentials/discord` | (anonymous) |  |  | Y |
| system.save_kick_credentials | do | PUT `system/setup/credentials/kick` | (anonymous) |  |  | Y |
| system.save_spotify_credentials | do | PUT `system/setup/credentials/spotify` | (anonymous) |  |  | Y |
| system.save_twitch_credentials | do | PUT `system/setup/credentials/twitch` | (anonymous) |  |  | Y |
| system.use_shared_twitch_app | do | POST `system/setup/credentials/twitch/use-shared` | (anonymous) |  |  | Y |
| system.save_you_tube_credentials | do | PUT `system/setup/credentials/youtube` | (anonymous) |  |  | Y |
| system.get_wizard | get | GET `system/setup/wizard` | (anonymous) |  |  | Y |
| system.get_status | get | GET `system/status` | (anonymous) |  |  | Y |

## templates (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| templates.get_helpers | get | GET `templates/helpers` | rbac:commands:read, commands:read |  |  |  |

## timers (8 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| timers.create_timer | do | POST `channels/{channelId}/timers` | rbac:timers:write, timers:write |  |  |  |
| timers.list_timers | get | GET `channels/{channelId}/timers` | rbac:timers:read, timers:read |  |  |  |
| timers.delete_timer | do | DELETE `channels/{channelId}/timers/{id:guid}` | rbac:timers:write, timers:write |  |  |  |
| timers.get_timer | get | GET `channels/{channelId}/timers/{id:guid}` | rbac:timers:read, timers:read |  |  |  |
| timers.update_timer | do | PUT `channels/{channelId}/timers/{id:guid}` | rbac:timers:write, timers:write |  |  |  |
| timers.get_platform_default | get | GET `channels/{channelId}/timers/{id:guid}/platform-default` | rbac:timers:read, timers:read |  |  |  |
| timers.restore_platform_default | do | POST `channels/{channelId}/timers/{id:guid}/platform-default/restore` | rbac:timers:write, timers:write |  |  |  |
| timers.toggle_timer | do | POST `channels/{channelId}/timers/{id:guid}/toggle` | rbac:timers:write, timers:write |  |  |  |

## trust_policy (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| trust_policy.get_trust_policy | get | GET `channels/{channelId}/trust/policy` | rbac:trust:policy:read, trust:policy:read |  |  |  |
| trust_policy.update_trust_policy | do | PUT `channels/{channelId}/trust/policy` | rbac:trust:policy:manage, trust:policy:manage |  |  |  |
| trust_policy.get_trust_policy_defaults | get | GET `channels/{channelId}/trust/policy/defaults` | rbac:trust:policy:read, trust:policy:read |  |  |  |

## tts_config (26 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| tts_config.get_config | get | GET `channels/{channelId}/tts/config` | rbac:tts:config:read, tts:config:read |  |  |  |
| tts_config.update_config | do | PUT `channels/{channelId}/tts/config` | rbac:tts:config:write, tts:config:write |  |  |  |
| tts_config.clear_byok_key | do | DELETE `channels/{channelId}/tts/config/byok/{provider}` | rbac:tts:config:write, tts:config:write |  |  |  |
| tts_config.set_byok_key | do | PUT `channels/{channelId}/tts/config/byok/{provider}` | rbac:tts:config:write, tts:config:write |  |  |  |
| tts_config.get_config_defaults | get | GET `channels/{channelId}/tts/config/defaults` | rbac:tts:config:read, tts:config:read |  |  |  |
| tts_config.get_config_options | get | GET `channels/{channelId}/tts/config/options` | rbac:tts:config:read, tts:config:read |  |  |  |
| tts_config.reset_config | do | POST `channels/{channelId}/tts/config/reset` | rbac:tts:config:write, tts:config:write |  |  |  |
| tts_config.create_lexicon_entry | do | POST `channels/{channelId}/tts/lexicon` | rbac:tts:config:write, tts:config:write |  |  |  |
| tts_config.get_lexicon | get | GET `channels/{channelId}/tts/lexicon` | rbac:tts:config:read, tts:config:read |  |  |  |
| tts_config.delete_lexicon_entry | do | DELETE `channels/{channelId}/tts/lexicon/{entryId}` | rbac:tts:config:write, tts:config:write |  |  |  |
| tts_config.update_lexicon_entry | do | PUT `channels/{channelId}/tts/lexicon/{entryId}` | rbac:tts:config:write, tts:config:write |  |  |  |
| tts_config.clear_own_voice | do | DELETE `channels/{channelId}/tts/me/voice` | (none) |  |  |  |
| tts_config.get_own_voice | get | GET `channels/{channelId}/tts/me/voice` | (none) |  |  |  |
| tts_config.set_own_voice | do | PUT `channels/{channelId}/tts/me/voice` | (none) |  |  |  |
| tts_config.get_overlay | get | GET `channels/{channelId}/tts/overlay` | rbac:tts:config:read, tts:config:read |  |  |  |
| tts_config.test_overlay | do | POST `channels/{channelId}/tts/overlay/test` | rbac:tts:voice:test, tts:voice:test |  |  |  |
| tts_config.clear_playback | do | POST `channels/{channelId}/tts/playback/clear` | rbac:tts:playback:control, tts:playback:control |  |  |  |
| tts_config.pause_playback | do | POST `channels/{channelId}/tts/playback/pause` | rbac:tts:playback:control, tts:playback:control |  |  |  |
| tts_config.resume_playback | do | POST `channels/{channelId}/tts/playback/resume` | rbac:tts:playback:control, tts:playback:control |  |  |  |
| tts_config.skip_playback | do | POST `channels/{channelId}/tts/playback/skip` | rbac:tts:playback:control, tts:playback:control |  |  |  |
| tts_config.test_voice | do | POST `channels/{channelId}/tts/test` | rbac:tts:voice:test, tts:voice:test |  |  |  |
| tts_config.clear_user_voice | do | DELETE `channels/{channelId}/tts/users/{userId}/voice` | rbac:tts:uservoice:write, tts:uservoice:write |  |  |  |
| tts_config.get_user_voice | get | GET `channels/{channelId}/tts/users/{userId}/voice` | rbac:tts:voice:read, tts:voice:read |  |  |  |
| tts_config.set_user_voice | do | PUT `channels/{channelId}/tts/users/{userId}/voice` | rbac:tts:uservoice:write, tts:uservoice:write |  |  |  |
| tts_config.get_voices | get | GET `channels/{channelId}/tts/voices` | rbac:tts:voice:read, tts:voice:read |  |  |  |
| tts_config.import_voice_assignments | do | POST `channels/{channelId}/tts/voices/assignments/import` | rbac:tts:config:write, tts:config:write |  |  |  |

## tts_history (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| tts_history.list | get | GET `channels/{channelId}/tts/history` | rbac:tts:config:read, tts:config:read |  |  |  |

## tts_name_pronunciation (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| tts_name_pronunciation.get | get | GET `channels/{channelId}/tts/name-pronunciation` | rbac:tts:config:read, tts:config:read |  |  |  |
| tts_name_pronunciation.set | do | PUT `channels/{channelId}/tts/name-pronunciation` | rbac:tts:config:write, tts:config:write |  |  |  |

## tts_queue (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| tts_queue.get_queue | get | GET `channels/{channelId}/tts/queue` | rbac:tts:queue:review, tts:queue:review |  |  |  |
| tts_queue.approve | do | POST `channels/{channelId}/tts/queue/{entryId:guid}/approve` | rbac:tts:queue:review, tts:queue:review |  |  |  |
| tts_queue.reject | do | POST `channels/{channelId}/tts/queue/{entryId:guid}/reject` | rbac:tts:queue:review, tts:queue:review |  |  |  |

## tts_voice_defaults_admin (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| tts_voice_defaults_admin.get | get | GET `admin/platform-defaults/tts-voice` | platform:defaults:manage |  |  |  |
| tts_voice_defaults_admin.set | do | PUT `admin/platform-defaults/tts-voice` | platform:defaults:manage |  |  |  |
| tts_voice_defaults_admin.preview | do | POST `admin/platform-defaults/tts-voice/blast-radius` | platform:defaults:manage |  |  |  |
| tts_voice_defaults_admin.candidates | get | GET `admin/platform-defaults/tts-voice/candidates` | platform:defaults:manage |  |  |  |

## twitch_diagnostics (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| twitch_diagnostics.get_missing_scopes | get | GET `twitch/diagnostics/missing-scopes` | rbac:twitch:diagnostics:read, twitch:diagnostics:read |  |  |  |
| twitch_diagnostics.start_scope_regrant | do | POST `twitch/diagnostics/regrant` | rbac:twitch:diagnostics:read, twitch:diagnostics:read |  |  |  |
| twitch_diagnostics.get_scope_diagnostics | get | GET `twitch/diagnostics/scopes` | rbac:twitch:diagnostics:read, twitch:diagnostics:read |  |  |  |

## users (6 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| users.search_users | get | GET `users` | rbac:community:read, community:read |  |  |  |
| users.get_user | get | GET `users/{userId}` | (none) |  |  |  |
| users.get_user_channels | get | GET `users/{userId}/channels` | (none) |  |  |  |
| users.get_user_profile | get | GET `users/{userId}/profile` | (none) |  |  |  |
| users.update_user_profile | do | PUT `users/{userId}/profile` | (none) |  |  |  |
| users.get_user_stats | get | GET `users/{userId}/stats` | (none) |  |  |  |

## viewer_chat (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| viewer_chat.get_emotes | get | GET `channels/{channelId}/chat/viewer/emotes` | rbac:chat:viewer:read, chat:viewer:read |  |  |  |
| viewer_chat.get_messages | get | GET `channels/{channelId}/chat/viewer/messages` | rbac:chat:viewer:read, chat:viewer:read |  |  |  |
| viewer_chat.send_message | do | POST `channels/{channelId}/chat/viewer/messages` | rbac:chat:viewer:send, chat:viewer:send |  |  |  |
| viewer_chat.get_thread | get | GET `channels/{channelId}/chat/viewer/messages/{messageId}/thread` | rbac:chat:viewer:read, chat:viewer:read |  |  |  |

## viewer_data (3 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| viewer_data.list | get | GET `viewers/{viewerId}/data` | rbac:viewerdata:read, viewerdata:read |  |  |  |
| viewer_data.delete | do | DELETE `viewers/{viewerId}/data/{key}` | rbac:viewerdata:write, viewerdata:write |  |  |  |
| viewer_data.set | do | PUT `viewers/{viewerId}/data/{key}` | rbac:viewerdata:write, viewerdata:write |  |  |  |

## viewer_profile (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| viewer_profile.get_profile | get | GET `channels/{channelId}/chat/viewer/users/{userId}/profile` | rbac:chat:viewer:read, chat:viewer:read |  |  |  |

## viewer_self (5 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| viewer_self.get_my_summary | get | GET `channels/{channelId:guid}/viewer/me` | (none) |  |  |  |
| viewer_self.get_my_commands | get | GET `channels/{channelId:guid}/viewer/me/commands` | (none) |  |  |  |
| viewer_self.get_my_messages | get | GET `channels/{channelId:guid}/viewer/me/messages` | (none) |  |  |  |
| viewer_self.get_my_queue | get | GET `channels/{channelId:guid}/viewer/me/queue` | (none) |  |  |  |
| viewer_self.get_watched_channels | get | GET `me/watched-channels` | (none) |  |  |  |

## voice_listener_page (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| voice_listener_page.get | get | GET `voice-listener` | (anonymous) |  |  | Y |

## voice_trigger_report (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| voice_trigger_report.report | do | POST `overlay/voice-trigger/report` | (anonymous) |  |  | Y |

## voice_triggers (5 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| voice_triggers.create_trigger | do | POST `channels/{channelId}/voice-triggers` | rbac:voicetriggers:write, voicetriggers:write |  |  |  |
| voice_triggers.list_triggers | get | GET `channels/{channelId}/voice-triggers` | rbac:voicetriggers:read, voicetriggers:read |  |  |  |
| voice_triggers.get_listener_link | get | GET `channels/{channelId}/voice-triggers/listener-link` | rbac:voicetriggers:read, voicetriggers:read |  |  |  |
| voice_triggers.delete_trigger | do | DELETE `channels/{channelId}/voice-triggers/{triggerId:guid}` | rbac:voicetriggers:write, voicetriggers:write |  |  |  |
| voice_triggers.update_trigger | do | PATCH `channels/{channelId}/voice-triggers/{triggerId:guid}` | rbac:voicetriggers:write, voicetriggers:write |  |  |  |

## vts (6 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| vts.get_connection | get | GET `channels/{channelId:guid}/vts/connection` | rbac:vts:config:read, vts:config:read |  |  |  |
| vts.upsert_connection | do | PUT `channels/{channelId:guid}/vts/connection` | rbac:vts:config:write, vts:config:write |  |  |  |
| vts.authorize | do | POST `channels/{channelId:guid}/vts/connection/authorize` | rbac:vts:config:write, vts:config:write |  |  |  |
| vts.rotate_bridge_token | do | POST `channels/{channelId:guid}/vts/connection/rotate-bridge-token` | rbac:vts:config:write, vts:config:write |  |  |  |
| vts.control | do | POST `channels/{channelId:guid}/vts/control` | rbac:vts:control, vts:control |  |  |  |
| vts.get_inventory | get | GET `channels/{channelId:guid}/vts/inventory` | rbac:vts:config:read, vts:config:read |  |  |  |

## webhooks (19 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| webhooks.create_inbound | do | POST `channels/{channelId:guid}/webhooks/inbound` | rbac:webhooks:inbound:write, webhooks:inbound:write |  |  |  |
| webhooks.list_inbound | get | GET `channels/{channelId:guid}/webhooks/inbound` | rbac:webhooks:inbound:read, webhooks:inbound:read |  |  |  |
| webhooks.delete_inbound | do | DELETE `channels/{channelId:guid}/webhooks/inbound/{endpointId:guid}` | rbac:webhooks:inbound:write, webhooks:inbound:write |  | Y |  |
| webhooks.get_inbound | get | GET `channels/{channelId:guid}/webhooks/inbound/{endpointId:guid}` | rbac:webhooks:inbound:read, webhooks:inbound:read |  |  |  |
| webhooks.update_inbound | do | PUT `channels/{channelId:guid}/webhooks/inbound/{endpointId:guid}` | rbac:webhooks:inbound:write, webhooks:inbound:write |  |  |  |
| webhooks.get_delete_inbound_blast_radius | get | GET `channels/{channelId:guid}/webhooks/inbound/{endpointId:guid}/blast-radius` | rbac:webhooks:inbound:read, webhooks:inbound:read |  | Y |  |
| webhooks.rotate_inbound_token | do | POST `channels/{channelId:guid}/webhooks/inbound/{endpointId:guid}/rotate-token` | rbac:webhooks:inbound:write, webhooks:inbound:write |  |  |  |
| webhooks.create_outbound | do | POST `channels/{channelId:guid}/webhooks/outbound` | rbac:webhooks:outbound:write, webhooks:outbound:write |  |  |  |
| webhooks.list_outbound | get | GET `channels/{channelId:guid}/webhooks/outbound` | rbac:webhooks:outbound:read, webhooks:outbound:read |  |  |  |
| webhooks.get_outbound_event_catalogue | get | GET `channels/{channelId:guid}/webhooks/outbound/event-catalogue` | rbac:webhooks:outbound:read, webhooks:outbound:read |  |  |  |
| webhooks.delete_outbound | do | DELETE `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}` | rbac:webhooks:outbound:write, webhooks:outbound:write |  | Y |  |
| webhooks.get_outbound | get | GET `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}` | rbac:webhooks:outbound:read, webhooks:outbound:read |  |  |  |
| webhooks.update_outbound | do | PUT `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}` | rbac:webhooks:outbound:write, webhooks:outbound:write |  |  |  |
| webhooks.get_outbound_blast_radius | get | GET `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}/blast-radius` | rbac:webhooks:outbound:read, webhooks:outbound:read |  | Y |  |
| webhooks.list_outbound_deliveries | get | GET `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}/deliveries` | rbac:webhooks:outbound:read, webhooks:outbound:read |  |  |  |
| webhooks.retry_outbound_delivery | do | POST `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}/deliveries/{deliveryId:long}/retry` | rbac:webhooks:outbound:write, webhooks:outbound:write |  |  |  |
| webhooks.reenable_outbound | do | POST `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}/reenable` | rbac:webhooks:outbound:write, webhooks:outbound:write |  |  |  |
| webhooks.rotate_outbound_secret | do | POST `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}/rotate-secret` | rbac:webhooks:outbound:write, webhooks:outbound:write |  |  |  |
| webhooks.test_outbound | do | POST `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}/test` | rbac:webhooks:outbound:write, webhooks:outbound:write |  |  |  |

## widget_gallery (5 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| widget_gallery.list_gallery_items | get | GET `widget-gallery` | (anonymous) |  |  | Y |
| widget_gallery.submit_gallery_item | do | POST `widget-gallery` | (none) |  |  |  |
| widget_gallery.get_gallery_item | get | GET `widget-gallery/{galleryItemId}` | (anonymous) |  |  | Y |
| widget_gallery.update_gallery_item_pin | do | POST `widget-gallery/{galleryItemId}/pin` | gallery:review |  |  |  |
| widget_gallery.review_gallery_item | do | POST `widget-gallery/{galleryItemId}/review` | gallery:review |  |  |  |

## widget_preview_action (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| widget_preview_action.run | do | POST `channels/{channelId}/widgets/preview-action` | rbac:widget:write, widget:write |  |  |  |

## widget_test_event (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| widget_test_event.samples | get | GET `channels/{channelId}/widgets/test-event/samples` | rbac:widget:read, widget:read |  |  |  |
| widget_test_event.fire | do | POST `channels/{channelId}/widgets/{widgetId}/test-event` | rbac:widget:write, widget:write |  |  |  |

## widgets (19 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| widgets.get_required_overlays | get | GET `channels/{channelId}/overlays/required` | rbac:widget:read, widget:read |  |  |  |
| widgets.create_widget | do | POST `channels/{channelId}/widgets` | rbac:widget:write, widget:write |  |  |  |
| widgets.list_widgets | get | GET `channels/{channelId}/widgets` | rbac:widget:read, widget:read |  |  |  |
| widgets.clone_widget | do | POST `channels/{channelId}/widgets/clone` | rbac:widget:write, widget:write |  |  |  |
| widgets.install_widget | do | POST `channels/{channelId}/widgets/install/{galleryItemId}` | rbac:widget:install, widget:install |  |  |  |
| widgets.list_widget_templates | get | GET `channels/{channelId}/widgets/templates` | rbac:widget:read, widget:read |  |  |  |
| widgets.delete_widget | do | DELETE `channels/{channelId}/widgets/{widgetId}` | rbac:widget:write, widget:write |  | Y |  |
| widgets.get_widget | get | GET `channels/{channelId}/widgets/{widgetId}` | rbac:widget:read, widget:read |  |  |  |
| widgets.update_widget | do | PUT `channels/{channelId}/widgets/{widgetId}` | rbac:widget:write, widget:write |  |  |  |
| widgets.get_widget_delete_blast_radius | get | GET `channels/{channelId}/widgets/{widgetId}/blast-radius` | rbac:widget:write, widget:write |  | Y |  |
| widgets.compile_widget | do | POST `channels/{channelId}/widgets/{widgetId}/compile` | rbac:widget:compile, widget:compile |  |  |  |
| widgets.rotate_widget_overlay_token | do | POST `channels/{channelId}/widgets/{widgetId}/overlay-token/rotate` | rbac:widget:write, widget:write |  |  |  |
| widgets.get_widget_project | get | GET `channels/{channelId}/widgets/{widgetId}/project` | rbac:widget:read, widget:read |  |  |  |
| widgets.save_widget_project | do | PUT `channels/{channelId}/widgets/{widgetId}/project` | rbac:widget:write, widget:write |  |  |  |
| widgets.rollback_widget | do | POST `channels/{channelId}/widgets/{widgetId}/rollback/{versionId}` | rbac:widget:rollback, widget:rollback |  |  |  |
| widgets.get_widget_settings_schema | get | GET `channels/{channelId}/widgets/{widgetId}/settings-schema` | rbac:widget:read, widget:read |  |  |  |
| widgets.update_widget_from_gallery | do | POST `channels/{channelId}/widgets/{widgetId}/update-from-gallery` | rbac:widget:write, widget:write |  |  |  |
| widgets.list_widget_versions | get | GET `channels/{channelId}/widgets/{widgetId}/versions` | rbac:widget:version:read, widget:version:read |  |  |  |
| widgets.get_widget_version | get | GET `channels/{channelId}/widgets/{widgetId}/versions/{versionId}` | rbac:widget:version:read, widget:version:read |  |  |  |

## you_tube_members (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| you_tube_members.get_members | get | GET `channels/{channelId:guid}/community/youtube/members` | rbac:community:read, community:read |  |  |  |
| you_tube_members.get_member_count | get | GET `channels/{channelId:guid}/community/youtube/members/count` | rbac:community:read, community:read |  |  |  |

Totals: 996 routes, 137 domains, 66 with no IAM key and not anonymous, 72 anonymous.
