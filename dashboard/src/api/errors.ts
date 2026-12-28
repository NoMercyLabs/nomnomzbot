// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

// Pre-defined API errors, after the PlayerError of nomercy-player-core: every failure has a code, an origin
// (the API module it came from), a message key for the screen, and the details the server sent. The server
// answers with Microsoft ProblemDetails (RFC 9457) and ValidationProblemDetails; `parseProblem` reads them.

import { merge } from '@/lib/array';
import type { BuildError } from '@/composables/useEditorBridge';
import type { JsonObject } from '@/lib/json';

// The API module an error comes from. It is the first part of the code.
export type ApiOrigin =
  | 'access' |
  'actionRequired' |
  'admin' |
  'analytics' |
  'chat' |
  'codeScripts' |
  'commands' |
  'community' |
  'discord' |
  'economy' |
  'engagement' |
  'favoriteEmotes' |
  'games' |
  'home' |
  'liveOps' |
  'moderation' |
  'modTools' |
  'music' |
  'obs' |
  'vts' |
  'supporters' |
  'people' |
  'pipelineRuns' |
  'pipelines' |
  'rewards' |
  'shield' |
  'settings' |
  'setup' |
  'shoutouts' |
  'stream' |
  'tts' |
  'viewer' |
  'widgets';

// The catalog: every operation that can fail, and the module it belongs to. A new operation is added here
// first; the type of `failed` and `refusal` then accepts it.
export const apiOperations = {
  'channel access': 'access',
  'client flags': 'access',
  'current user': 'access',
  arrival: 'access',
  'arrival intent': 'access',
  'arrival channel': 'access',
  'action required': 'actionRequired',
  'action-required-dismiss': 'actionRequired',
  'admin tenants': 'admin',
  'admin tenant': 'admin',
  'admin channel choices': 'admin',
  'admin channel diagnostics': 'admin',
  'admin channel run': 'admin',
  'admin stats': 'admin',
  'admin users': 'admin',
  'support people': 'admin',
  'support person': 'admin',
  'support history': 'admin',
  'support commands': 'admin',
  'support pipelines': 'admin',
  'billing tiers': 'admin',
  'billing invites': 'admin',
  'billing priced units': 'admin',
  'billing invoices': 'admin',
  'billing grants': 'admin',
  'billing tier preview': 'admin',
  'billing grant preview': 'admin',
  'billing tier save': 'admin',
  'billing tier create': 'admin',
  'billing invite create': 'admin',
  'billing invite revoke': 'admin',
  'billing tier grant': 'admin',
  'billing founder grant': 'admin',
  'billing founder remove': 'admin',
  'billing refund': 'admin',
  'billing grant issue': 'admin',
  'billing grant end': 'admin',
  'billing priced unit': 'admin',
  'admin spam defaults': 'admin',
  'admin eventsub health': 'admin',
  'admin webhook deliveries': 'admin',
  'admin webhook replay': 'admin',
  'admin jobs': 'admin',
  'admin job retry': 'admin',
  'platform defaults actions': 'admin',
  'platform defaults replies': 'admin',
  'platform defaults events': 'admin',
  'platform defaults voice': 'admin',
  'admin usage': 'admin',
  'admin error budget': 'admin',
  'access principals': 'admin',
  'access roles': 'admin',
  'access assign': 'admin',
  'access revoke': 'admin',
  'access deactivate': 'admin',
  'access reactivate': 'admin',
  'access end': 'admin',
  'access impersonate': 'admin',
  'data requests list': 'admin',
  'data requests summary': 'admin',
  'data requests preview': 'admin',
  'data requests retry': 'admin',
  'event replay projections': 'admin',
  'event replay history': 'admin',
  'event replay preview': 'admin',
  'event replay execute': 'admin',
  'admin system': 'admin',
  'admin key rotation': 'admin',
  'platform bot': 'admin',
  'platform bot preview': 'admin',
  'platform bot reconnect': 'admin',
  'platform bot reconnect poll': 'admin',
  'admin audit': 'admin',
  'content definitions': 'admin',
  'content definition': 'admin',
  'content definition create': 'admin',
  'content version draft': 'admin',
  'content version': 'admin',
  'content publish preview': 'admin',
  'content publish': 'admin',
  'content publish job': 'admin',
  'content definition retire': 'admin',
  'platform audio assets': 'admin',
  'platform audio asset upload': 'admin',
  'platform audio asset delete': 'admin',
  'trust safety review queue': 'admin',
  'trust safety signals': 'admin',
  'trust safety network blocks': 'admin',
  'trust safety block preview': 'admin',
  'trust safety confirm': 'admin',
  'trust safety overturn': 'admin',
  'trust safety block apply': 'admin',
  'trust safety block lift': 'admin',
  'admin feature flags': 'admin',
  'admin flag overrides': 'admin',
  'admin flag blast radius': 'admin',
  'admin providers': 'admin',
  'admin provider save': 'admin',
  'admin provider clear': 'admin',
  suspend: 'admin',
  reinstate: 'admin',
  'begin access': 'admin',
  impersonate: 'admin',
  'exit act as': 'admin',
  'tenant members': 'admin',
  'tenant limits': 'admin',
  'tenant limit save': 'admin',
  'tenant limit clear': 'admin',
  'tenant remigrate': 'admin',
  'tenant erase preview': 'admin',
  'tenant erase': 'admin',
  'tenant export': 'admin',
  'operator notices': 'admin',
  'operator notice send': 'admin',
  'operator notice take back': 'admin',
  'support contact': 'admin',
  'save support contact': 'admin',
  'analytics summary': 'analytics',
  'analytics daily': 'analytics',
  'analytics chat hours': 'analytics',
  'analytics monthly chatters': 'analytics',
  'analytics streams': 'analytics',
  'analytics youtube': 'analytics',
  'stream recaps': 'analytics',
  'chat emotes': 'chat',
  'chat history': 'chat',
  'chat sender options': 'chat',
  'chat search': 'chat',
  'chat thread': 'chat',
  'chat participants': 'chat',
  'user chat': 'chat',
  'chat send': 'chat',
  'viewer chat': 'chat',
  'viewer chat emotes': 'chat',
  'viewer chat send': 'chat',
  'chat delete': 'chat',
  'chat timeout': 'chat',
  'chat ban': 'chat',
  'chat unban': 'chat',
  'chat announce': 'chat',
  'chat whisper': 'chat',
  'chat identity': 'chat',
  'chat color': 'chat',
  'scope regrant': 'chat',
  'chat message too long': 'chat',
  'code scripts': 'codeScripts',
  'code script': 'codeScripts',
  'code script switch': 'codeScripts',
  'save script settings': 'codeScripts',
  'rename code script': 'codeScripts',
  'create code script': 'codeScripts',
  'blast radius': 'codeScripts',
  'delete code script': 'codeScripts',
  'test run': 'codeScripts',
  'test triggers': 'codeScripts',
  'script project': 'codeScripts',
  'script versions': 'codeScripts',
  'publish version': 'codeScripts',
  'delete version': 'codeScripts',
  commands: 'commands',
  'built-in commands': 'commands',
  'command presets': 'commands',
  'save command': 'commands',
  'delete command': 'commands',
  'command blast radius': 'commands',
  'create command': 'commands',
  'reset command': 'commands',
  'built-in command': 'commands',
  'template helpers': 'commands',
  'community emotes': 'community',
  community: 'community',
  'vip change': 'community',
  'moderator change': 'community',
  'community ban': 'community',
  'community member': 'community',
  'viewer search': 'community',
  'twitch lookup': 'community',
  'discord connections': 'discord',
  'discord channels': 'discord',
  'discord roles': 'discord',
  'discord rules': 'discord',
  'discord triggers': 'discord',
  'save discord rule': 'discord',
  'create discord rule': 'discord',
  'discord preview': 'discord',
  'discord dispatch log': 'discord',
  'set discord streamer enabled': 'discord',
  'refresh discord presence': 'discord',
  'discord notify roles': 'discord',
  'create discord notify role': 'discord',
  'save discord notify role': 'discord',
  'post discord role button': 'discord',
  'discord live role': 'discord',
  'save discord live role': 'discord',
  'delete discord live role': 'discord',
  'delete discord notify role': 'discord',
  'delete discord rule': 'discord',
  'discord disconnect blast radius': 'discord',
  'disconnect discord server': 'discord',
  'withdraw discord server approval': 'discord',
  'currency config': 'economy',
  'save currency': 'economy',
  'earning rules': 'economy',
  'save earning rule': 'economy',
  'delete earning rule': 'economy',
  'savings jars': 'economy',
  'create savings jar': 'economy',
  'save savings jar': 'economy',
  'delete savings jar': 'economy',
  'jar invites': 'economy',
  'accept jar invite': 'economy',
  'catalog items': 'economy',
  'create catalog item': 'economy',
  'save catalog item': 'economy',
  'delete catalog item': 'economy',
  'leaderboard configs': 'economy',
  'save leaderboard config': 'economy',
  'delete leaderboard config': 'economy',
  'invite jar channel': 'economy',
  wallets: 'economy',
  'adjust wallet': 'economy',
  'freeze wallet': 'economy',
  'automation tokens': 'settings',
  'create automation token': 'settings',
  'rotate automation token': 'settings',
  'revoke automation token': 'settings',
  'change automation token steps': 'settings',
  'automation event catalog': 'settings',
  'mint pairing code': 'settings',
  'pending device': 'settings',
  'approve device': 'settings',
  'engagement config': 'engagement',
  'engagement defaults': 'engagement',
  'save engagement config': 'engagement',
  'live game catalog': 'games',
  'active live game': 'games',
  'live game history': 'games',
  'start live game': 'games',
  'cancel live game': 'games',
  'game configs': 'games',
  'save game config': 'games',
  'favorite emotes': 'favoriteEmotes',
  'favorite emote change': 'favoriteEmotes',
  stats: 'home',
  'review queue': 'home',
  connections: 'home',
  'bot status': 'home',
  activity: 'home',
  'activity replay': 'home',
  resolve: 'home',
  polls: 'liveOps',
  'poll history': 'liveOps',
  giveaways: 'liveOps',
  'giveaway winners': 'liveOps',
  'open giveaway': 'liveOps',
  'close giveaway': 'liveOps',
  'draw giveaway': 'liveOps',
  'redraw winner': 'liveOps',
  'winner code': 'liveOps',
  'giveaway entries': 'liveOps',
  'code pools': 'liveOps',
  'create code pool': 'liveOps',
  'add codes to code pool': 'liveOps',
  'save giveaway': 'liveOps',
  'delete giveaway': 'liveOps',
  'giveaway blast radius': 'liveOps',
  'code pool blast radius': 'liveOps',
  'delete code pool': 'liveOps',
  quotes: 'liveOps',
  'random quote': 'liveOps',
  'save quote': 'liveOps',
  'delete quote': 'liveOps',
  'pick lists': 'commands',
  'save pick list': 'commands',
  'delete pick list': 'commands',
  'pick list blast radius': 'commands',
  'pick list rename blast radius': 'commands',
  'sound clips': 'widgets',
  'upload sound clip': 'widgets',
  'save sound clip': 'widgets',
  'delete sound clip': 'widgets',
  'sound clip blast radius': 'widgets',
  'media files': 'widgets',
  'upload media file': 'widgets',
  'delete media file': 'widgets',
  'media file blast radius': 'widgets',
  'custom event feeds': 'settings',
  'custom event feed presets': 'settings',
  'save custom event feed': 'settings',
  'delete custom event feed': 'settings',
  'custom event feed blast radius': 'settings',
  'test custom event feed': 'settings',
  'fetch custom event feed': 'settings',
  'data requests': 'settings',
  consents: 'settings',
  'erasure preview': 'settings',
  'export data': 'settings',
  'request erasure': 'settings',
  'opt out of processing': 'settings',
  'opt back in': 'settings',
  'opt-out state': 'settings',
  'change consent': 'settings',
  'federation opt-ins': 'settings',
  'save federation opt-in': 'settings',
  'disable federation opt-in': 'settings',
  'federation servers': 'settings',
  'own server fingerprint': 'settings',
  'start server connection': 'settings',
  'server connection progress': 'settings',
  'join server': 'settings',
  'trust server': 'settings',
  'revoke server': 'settings',
  'accept server key': 'settings',
  'refuse server key': 'settings',
  'mass ban opt-in': 'settings',
  'save mass ban opt-in': 'settings',
  'network block opt-in': 'settings',
  'save network block opt-in': 'settings',
  timers: 'liveOps',
  'event responses': 'liveOps',
  'event response': 'liveOps',
  'save event response': 'liveOps',
  'reset event response': 'liveOps',
  'timer-toggle': 'liveOps',
  timer: 'liveOps',
  'create timer': 'liveOps',
  'save timer': 'liveOps',
  'media share': 'liveOps',
  'media share config': 'liveOps',
  'media share player': 'liveOps',
  'save media share config': 'liveOps',
  'media share action': 'liveOps',
  'delete timer': 'liveOps',
  'chat triggers': 'liveOps',
  'create chat trigger': 'liveOps',
  'save chat trigger': 'liveOps',
  'delete chat trigger': 'liveOps',
  'voice triggers': 'liveOps',
  'voice listener link': 'liveOps',
  'voice listener state': 'liveOps',
  stickers: 'liveOps',
  'create voice trigger': 'liveOps',
  'save voice trigger': 'liveOps',
  'delete voice trigger': 'liveOps',
  'timer default': 'liveOps',
  'restore timer default': 'liveOps',
  'poll-start': 'liveOps',
  predictions: 'liveOps',
  'prediction-start': 'liveOps',
  'prediction-end': 'liveOps',
  'poll-end': 'liveOps',
  schedule: 'liveOps',
  'schedule-settings': 'liveOps',
  'schedule-segment': 'liveOps',
  'raid-rules': 'liveOps',
  'raid-rules-save': 'liveOps',
  commercial: 'liveOps',
  'moderation history': 'moderation',
  'moderation standing': 'moderation',
  'suspicious status': 'moderation',
  'escalation policy': 'moderation',
  'save escalation policy': 'moderation',
  'content purge setting': 'moderation',
  'save content purge setting': 'moderation',
  'spam defense policy': 'moderation',
  'spam defense defaults': 'moderation',
  'save spam defense policy': 'moderation',
  automod: 'moderation',
  'twitch automod': 'moderation',
  'save twitch automod': 'moderation',
  'save automod': 'moderation',
  'auto shoutout': 'shoutouts',
  'save auto shoutout': 'shoutouts',
  'shoutout template': 'shoutouts',
  'save shoutout template': 'shoutouts',
  'revoke permit': 'people',
  reports: 'moderation',
  'resolve report': 'moderation',
  'guest star settings': 'liveOps',
  'save guest star settings': 'liveOps',
  'guest star session': 'liveOps',
  'start guest star session': 'liveOps',
  'end guest star session': 'liveOps',
  'guest star invites': 'liveOps',
  'invite guest star guest': 'liveOps',
  'remove guest star invite': 'liveOps',
  'assign guest star slot': 'liveOps',
  'move guest star slot': 'liveOps',
  'remove guest star slot': 'liveOps',
  'save guest star slot settings': 'liveOps',
  'start raid': 'liveOps',
  'cancel raid': 'liveOps',
  'outgoing raid': 'liveOps',
  'stream marker': 'liveOps',
  'channel search': 'liveOps',
  bans: 'moderation',
  'unban from list': 'moderation',
  'spam catches': 'moderation',
  'undo spam catch': 'moderation',
  'follow bot blocks': 'moderation',
  'restore follow bots': 'moderation',
  'unban requests': 'moderation',
  'resolve unban request': 'moderation',
  'chat filters': 'moderation',
  'relay accounts': 'moderation',
  'mark relay account': 'moderation',
  'save chat filter': 'moderation',
  'delete chat filter': 'moderation',
  'test chat filter': 'moderation',
  'blocked terms': 'moderation',
  'add blocked term': 'moderation',
  'remove blocked term': 'moderation',
  'chat settings': 'modTools',
  'raid assessments': 'modTools',
  'raid waves': 'modTools',
  'release raid wave': 'modTools',
  'mass ban': 'modTools',
  'mass ban channels': 'modTools',
  'mass ban lists': 'modTools',
  'take back mass ban': 'modTools',
  'clear chat': 'modTools',
  'spam removal': 'modTools',
  lockdown: 'modTools',
  'protection status': 'modTools',
  'supporter events': 'supporters',
  'supporter connections': 'supporters',
  'supporter connection': 'supporters',
  'music queue': 'music',
  'blocked tracks': 'music',
  'music config': 'music',
  'music control': 'music',
  'song requests': 'music',
  promote: 'music',
  move: 'music',
  'remove song': 'music',
  'restore song': 'music',
  'remove requester songs': 'music',
  'ban song': 'music',
  'block song': 'music',
  'unblock song': 'music',
  'save music config': 'music',
  'player buttons': 'music',
  'save player buttons': 'music',
  'run action': 'music',
  'music history': 'music',
  'music playlists': 'music',
  'music devices': 'music',
  'top requesters': 'music',
  'community list': 'people',
  'youtube members': 'people',
  'viewer profile': 'people',
  'user notes': 'people',
  'add note': 'people',
  'edit note': 'people',
  'delete note': 'people',
  shoutout: 'people',
  timeout: 'people',
  'timeout refused': 'people',
  warn: 'people',
  'warn refused': 'people',
  unban: 'people',
  'lift ban': 'people',
  'pipeline runs': 'pipelineRuns',
  'pipeline run': 'pipelineRuns',
  pipelines: 'pipelines',
  pipeline: 'pipelines',
  'create pipeline': 'pipelines',
  'pipeline delete': 'pipelines',
  'pipeline blast radius': 'pipelines',
  'pipeline catalog': 'pipelines',
  'pipeline options': 'pipelines',
  'pipeline test run': 'pipelines',
  rewards: 'rewards',
  redemptions: 'rewards',
  'update reward': 'rewards',
  'create reward': 'rewards',
  'reward blast radius': 'rewards',
  'delete reward': 'rewards',
  'fulfill redemption': 'rewards',
  'refund redemption': 'rewards',
  'sync rewards': 'rewards',
  'take over reward': 'rewards',
  'reward timers': 'rewards',
  'change reward timer': 'rewards',
  shield: 'shield',
  'setup wizard': 'setup',
  'setup save': 'setup',
  'setup bot': 'setup',
  'setup complete': 'setup',
  'twitch scopes': 'setup',
  'twitch missing scopes': 'setup',
  'twitch regrant': 'setup',
  'eventsub reconcile': 'setup',
  'shoutout suggestions': 'shoutouts',
  'dismiss suggestion': 'shoutouts',
  'set shoutout line': 'shoutouts',
  'remove shoutout line': 'shoutouts',
  stream: 'stream',
  'ad schedule': 'stream',
  snooze: 'stream',
  'stream history': 'stream',
  categories: 'stream',
  'stream info': 'stream',
  clips: 'stream',
  'clip upload': 'stream',
  connect: 'stream',
  'obs connection': 'obs',
  'obs connection status': 'obs',
  'obs bridge': 'obs',
  'obs probe': 'obs',
  'obs state': 'obs',
  'obs scenes': 'obs',
  'obs scene layout': 'obs',
  'obs switch scene': 'obs',
  'obs studio mode': 'obs',
  'obs preview scene': 'obs',
  'obs studio transition': 'obs',
  'obs transitions': 'obs',
  'obs set transition': 'obs',
  'obs save connection': 'obs',
  'obs hotkeys': 'obs',
  'obs hotkey': 'obs',
  'obs screenshot': 'obs',
  'obs inputs': 'obs',
  'obs input mute': 'obs',
  'obs input volume': 'obs',
  'obs input sync offset': 'obs',
  'obs scene sound delays': 'obs',
  'obs save scene sound delay': 'obs',
  'obs forget scene sound delay': 'obs',
  'obs install overlays': 'obs',
  'obs overlay stream state': 'obs',
  'obs send to stream': 'obs',
  'obs stats': 'obs',
  'obs virtual cam': 'obs',
  'obs output': 'obs',
  'obs scene items': 'obs',
  'obs source filters': 'obs',
  'obs scene item enabled': 'obs',
  'obs scene item locked': 'obs',
  'obs filter enabled': 'obs',
  'vts connection': 'vts',
  'vts inventory': 'vts',
  'vts save connection': 'vts',
  'vts authorize': 'vts',
  'vts control': 'vts',
  'tts config': 'tts',
  'tts voices': 'tts',
  'tts history': 'tts',
  'person voice': 'tts',
  'tts sample': 'tts',
  'tts lexicon': 'tts',
  'tts key': 'tts',
  'name pronunciation': 'tts',
  'viewer channel': 'viewer',
  'viewer summary': 'viewer',
  'viewer queue': 'viewer',
  'viewer messages': 'viewer',
  'watched channels': 'viewer',
  'pronoun catalog': 'viewer',
  'my pronouns': 'viewer',
  'set my pronouns': 'viewer',
  'my identities': 'viewer',
  'unlink identity': 'viewer',
  'link identity': 'viewer',
  'sign-in providers': 'viewer',
  'set main sign-in': 'viewer',
  'my standing': 'viewer',
  'my voice': 'viewer',
  'set my voice': 'viewer',
  'clear my voice': 'viewer',
  'public profile': 'community',
  widgets: 'widgets',
  'required overlays': 'widgets',
  'audio mix': 'widgets',
  'overlay theme color': 'widgets',
  'widget settings': 'widgets',
  'widget test': 'widgets',
  'widget project': 'widgets',
  'widget build': 'widgets',
  'save widget project': 'widgets',
  'widget samples': 'widgets',
  'widget preview action': 'widgets',
  'widget versions': 'widgets',
  'rollback widget': 'widgets',
  'switch widget': 'widgets',
  'rename widget': 'widgets',
  'save widget settings': 'widgets',
  'create widget': 'widgets',
  'duplicate widget': 'widgets',
  'update widget from gallery': 'widgets',
  'rotate overlay key': 'widgets',
  'rotate widget address': 'widgets',
  'widget gallery': 'widgets',
  'install widget': 'widgets',
  'widget blast radius': 'widgets',
  'delete widget': 'widgets',
  'personality settings': 'settings',
  'save personality': 'settings',
  'basics settings': 'settings',
  'save basics': 'settings',
  'resource limits': 'settings',
  'plan usage': 'settings',
  'plan entitlement': 'settings',
  'start bot login': 'settings',
  'poll bot login': 'settings',
  'start bot browser login': 'settings',
  'choose bot': 'settings',
  'disconnect bot': 'settings',
  'bot setup': 'settings',
  'say hello': 'settings',
  'channel features': 'settings',
  'toggle feature': 'settings',
  integrations: 'settings',
  'disconnect impact': 'settings',
  'disconnect integration': 'settings',
  'revoke all integrations': 'settings',
  'connect integration': 'settings',
  'spotify credentials': 'settings',
  'save spotify credentials': 'settings',
  'clear spotify credentials': 'settings',
  'billing subscription': 'settings',
  'channel billing tiers': 'settings',
  'channel billing invoices': 'settings',
  'billing founders badge': 'settings',
  'start checkout': 'settings',
  'change plan': 'settings',
  'cancel plan': 'settings',
  'resume plan': 'settings',
  'billing portal': 'settings',
  'check invite code': 'settings',
  'read invite': 'settings',
  'redeem invite code': 'settings',
  'export event journal': 'settings',
  'read event journal': 'settings',
  'import event journal': 'settings',
  'replay imported events': 'settings',
  'import legacy history': 'settings',
  'rebuild projections': 'settings',
  'allowed hosts': 'settings',
  'add allowed host': 'settings',
  'switch allowed host': 'settings',
  'allowed host blast radius': 'settings',
  'remove allowed host': 'settings',
  'outbound webhooks': 'settings',
  'inbound webhooks': 'settings',
  'webhook event catalog': 'settings',
  'save outbound webhook': 'settings',
  'delete outbound webhook': 'settings',
  'reenable outbound webhook': 'settings',
  'save inbound webhook': 'settings',
  'delete inbound webhook': 'settings',
  'inbound webhook blast radius': 'settings',
  'outbound webhook blast radius': 'settings',
  'rotate inbound webhook link': 'settings',
  'rotate outbound webhook secret': 'settings',
  'test outbound webhook': 'settings',
  'outbound webhook deliveries': 'settings',
  'retry outbound delivery': 'settings',
  'my channels': 'settings',
  'moderated channels': 'settings',
  'channel directory': 'settings',
  'enter moderated channel': 'settings',
  'channel info': 'settings',
  'deleted channels': 'settings',
  'join channel': 'settings',
  'leave channel': 'settings',
  'channel delete preview': 'settings',
  'delete channel': 'settings',
  'channel reset preview': 'settings',
  'reset channel': 'settings',
  'restore channel': 'settings',
  'management roles': 'settings',
  'set management role': 'settings',
  'remove management role': 'settings',
  'action permission matrix': 'settings',
  'set action level': 'settings',
  'reset action level': 'settings',
  'person grants': 'settings',
  'grant person capability': 'settings',
  'trust policy': 'settings',
  'trust policy defaults': 'settings',
  'save trust policy': 'settings',
  'ad scheduler': 'settings',
  'save ad scheduler': 'settings',
} as const satisfies Record<string, ApiOrigin>;

export type ApiOperation = keyof typeof apiOperations;

// Why a save was refused, as data: the i18n key of the message and the request field to mark. The bot's
// validators send it in the `data` member of the 400 body.
export type ApiViolation = {
  key: string;
  field: string;
};

// One broken rule from a refusal that lists them all: a stable reason key, the group it is about, the name the
// owner gave the rule, and the number and limit the reason may use.
export type ApiFieldProblem = {
  reason: string;
  field: string;
  subject: string;
  value?: number;
  limit?: number;
  // The accepted range of an out-of-range value, when the server states one.
  minimum?: number;
  maximum?: number;
};

// The members of a ProblemDetails body, plus the `errors` of a ValidationProblemDetails, the `traceId`
// extension ASP.NET adds and the bot's `data` violation. Every member is optional: a proxy error page has
// none of them.
export type ApiProblem = {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  errors?: Record<string, string[]>;
  traceId?: string;
  // The random ID the bot logs for the request; the client copies it here from the X-Request-Id header.
  requestId?: string;
  violation?: ApiViolation;
  problems?: ApiFieldProblem[];
  // The compile errors of a refused script project, each with the file, line and column it names.
  buildErrors?: BuildError[];
  // The bot's own error code (for example DISCORD_BOT_TOKEN_NOT_CONFIGURED), when it sent one.
  serverCode?: string;
  // The Twitch permission the signed-in person has not given yet. A gap in the channel's permission has none.
  ownPermission?: string;
};

function isRecord(value: unknown): value is JsonObject {
  return typeof value === 'object' && value !== null;
}

function textOf(body: JsonObject, key: string): string | undefined {
  const value = body[key];

  return typeof value === 'string' && value !== ''
    ? value
    : undefined;
}

function statusOf(body: JsonObject): number | undefined {
  const value = Number(body.status);

  return Number.isInteger(value) && value > 0
    ? value
    : undefined;
}

function fieldErrorsOf(body: JsonObject): Record<string, string[]> | undefined {
  const value = body.errors;

  if (!isRecord(value))
    return undefined;

  const entries = Object.entries(value).filter((entry): entry is [string, string[]] =>
    Array.isArray(entry[1]),
  );

  return entries.length > 0
    ? Object.fromEntries(entries)
    : undefined;
}

function violationOf(body: JsonObject): ApiViolation | undefined {
  const data = body.data;

  if (!isRecord(data))
    return undefined;

  const key = textOf(data, 'key');
  const field = textOf(data, 'field');

  return key !== undefined && field !== undefined
    ? { key, field }
    : undefined;
}

function ownPermissionIn(body: JsonObject): string | undefined {
  const data = body.data;

  return isRecord(data)
    ? textOf(data, 'ownPermission')
    : undefined;
}

function numberOf(body: JsonObject, key: string): number | undefined {
  const value = body[key];

  return typeof value === 'number'
    ? value
    : undefined;
}

// eslint-disable-next-line no-restricted-syntax -- one element of a parsed JSON array can be anything
function fieldProblemOf(entry: unknown): ApiFieldProblem | undefined {
  if (!isRecord(entry))
    return undefined;

  const reason = textOf(entry, 'reason');
  const field = textOf(entry, 'field');

  if (reason === undefined || field === undefined)
    return undefined;

  return {
    reason,
    field,
    subject: textOf(entry, 'subject') ?? '',
    value: numberOf(entry, 'value'),
    limit: numberOf(entry, 'limit'),
  };
}

// One entry of a `violations` list: the key is the reason, and the accepted range rides along when stated.
// eslint-disable-next-line no-restricted-syntax -- one element of a parsed JSON array can be anything
function violationProblemOf(entry: unknown): ApiFieldProblem | undefined {
  if (!isRecord(entry))
    return undefined;

  const reason = textOf(entry, 'key');
  const field = textOf(entry, 'field');

  if (reason === undefined || field === undefined)
    return undefined;

  return {
    reason,
    field,
    subject: '',
    minimum: numberOf(entry, 'minimum'),
    maximum: numberOf(entry, 'maximum'),
  };
}

function problemsOf(body: JsonObject): ApiFieldProblem[] | undefined {
  const data = body.data;

  if (!isRecord(data))
    return undefined;

  const listed = Array.isArray(data.problems)
    ? data.problems.map(fieldProblemOf)
    : [];

  const violations = Array.isArray(data.violations)
    ? data.violations.map(violationProblemOf)
    : [];

  const found = merge(listed, violations).filter(
    (problem): problem is ApiFieldProblem => problem !== undefined,
  );

  return found.length > 0
    ? found
    : undefined;
}

// One entry of the `data.errors` list of a refused script project.
// eslint-disable-next-line no-restricted-syntax -- one element of a parsed JSON array can be anything
function buildErrorOf(entry: unknown): BuildError | undefined {
  if (!isRecord(entry))
    return undefined;

  const message = textOf(entry, 'message');

  if (message === undefined)
    return undefined;

  return Object.fromEntries(
    Object.entries({
      code: textOf(entry, 'code'),
      message,
      file: textOf(entry, 'file'),
      line: numberOf(entry, 'line'),
      column: numberOf(entry, 'column'),
    }).filter(([, value]) => value !== undefined),
  ) as BuildError;
}

function buildErrorsOf(body: JsonObject): BuildError[] | undefined {
  const data = body.data;

  if (!isRecord(data) || !Array.isArray(data.errors))
    return undefined;

  const found = data.errors
    .map(buildErrorOf)
    .filter((error): error is BuildError => error !== undefined);

  return found.length > 0
    ? found
    : undefined;
}

// Reads a response body into a problem. The bot's own refusals carry `message` instead of `detail`.
// eslint-disable-next-line no-restricted-syntax -- every endpoint's error body has a different generated type, so the input must accept any of them
export function parseProblem(body: unknown) {
  if (!isRecord(body))
    return {} as const satisfies ApiProblem;

  const problem: ApiProblem = {
    type: textOf(body, 'type'),
    title: textOf(body, 'title'),
    status: statusOf(body),
    detail: textOf(body, 'detail') ?? textOf(body, 'message'),
    instance: textOf(body, 'instance'),
    errors: fieldErrorsOf(body),
    traceId: textOf(body, 'traceId'),
    requestId: textOf(body, 'requestId'),
    violation: violationOf(body),
    problems: problemsOf(body),
    buildErrors: buildErrorsOf(body),
    serverCode: textOf(body, 'code'),
    ownPermission: ownPermissionIn(body),
  };

  return Object.fromEntries(Object.entries(problem).filter(([, value]) => value !== undefined));
}

function messageKeyOf(status: number | undefined, detail: string | undefined): string {
  if (status === undefined)
    return detail === undefined
      ? 'errors.failed'
      : 'errors.refused';

  if (status === 404)
    return 'errors.notFound';

  if (status === 401 || status === 403)
    return 'errors.forbidden';

  if (status === 429)
    return 'errors.rateLimited';

  if (status === 400 || status === 409 || status === 422)
    return 'errors.invalid';

  return status >= 500
    ? 'errors.server'
    : 'errors.failed';
}

// The bot gave no answer: no internet, or the bot is down. A screen shows errors.unreachable.
export class UnreachableError extends Error {
  override readonly name = 'UnreachableError';

  constructor(cause: Error) {
    super('The bot did not answer.', { cause });
  }
}

export class ApiError extends Error {
  override readonly name = 'ApiError';
  // `<origin>/<operation>`, for example `music/music-queue`. Stable: logs and tests can match on it.
  readonly code: string;
  readonly origin: ApiOrigin;
  readonly operation: ApiOperation;
  // The i18n key of the text a screen shows; the raw message below is for logs.
  readonly messageKey: string;
  readonly status?: number;
  readonly type?: string;
  readonly title?: string;
  readonly detail?: string;
  readonly instance?: string;
  readonly errors?: Record<string, string[]>;
  readonly traceId?: string;
  readonly requestId?: string;
  readonly violation?: ApiViolation;
  readonly problems?: ApiFieldProblem[];
  readonly buildErrors?: BuildError[];
  readonly serverCode?: string;
  readonly ownPermission?: string;

  constructor(operation: ApiOperation, status?: number, problem: ApiProblem = {}) {
    const origin = apiOperations[operation];
    const code = `${origin}/${operation.replaceAll(' ', '-')}`;

    super(problem.detail ?? (status === undefined
      ? operation
      : `${operation} ${status}`));

    this.code = code;
    this.origin = origin;
    this.operation = operation;
    this.status = status ?? problem.status;
    this.messageKey = messageKeyOf(status ?? problem.status, problem.detail);
    this.type = problem.type;
    this.title = problem.title;
    this.detail = problem.detail;
    this.instance = problem.instance;
    this.errors = problem.errors;
    this.traceId = problem.traceId;
    this.requestId = problem.requestId;
    this.violation = problem.violation;
    this.problems = problem.problems;
    this.buildErrors = problem.buildErrors;
    this.serverCode = problem.serverCode;
    this.ownPermission = problem.ownPermission;
  }
}

// A response with an error status and the body the server sent with it, when it sent one.
// eslint-disable-next-line no-restricted-syntax -- every endpoint's error body has a different generated type, so the input must accept any of them
export function failed(operation: ApiOperation, status: number, body?: unknown): ApiError {
  return new ApiError(operation, status, parseProblem(body));
}

// The same, for a body the caller already holds.
// eslint-disable-next-line no-restricted-syntax -- every endpoint's error body has a different generated type, so the input must accept any of them
export function problemError(operation: ApiOperation, status: number, body: unknown): ApiError {
  return failed(operation, status, body);
}

// The bot answered 200 and still refused; its message says why.
export function refused(operation: ApiOperation, reason?: string | null): ApiError {
  return new ApiError(operation, undefined, { detail: reason ?? undefined });
}
