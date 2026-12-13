# R4: first-pass matrix by domain (script-generated)

Generated 2026-11-28 by `scratch-r0/matrix.mjs` from the R1 dump. Domain = REST path segment, action namespace, event prefix. The match is by normalized name, so near-misses are listed as separate domains. Counts, not per-capability cells. `0` in a column next to a non-zero REST count is a candidate gap, not a proven one.

| domain | REST | actions | script grants | events | built-in cmds | note |
|---|---|---|---|---|---|---|
| moderation | 87 | 3 | 3 | 32 | 2 | routes >> actions |
| economy | 49 | 5 | 6 | 17 | 0 |  |
| ob | 44 | 21 | 21 | 7 | 0 |  |
| billing | 33 | 1 | 1 | 9 | 0 | routes >> actions |
| music | 33 | 38 | 40 | 13 | 0 |  |
| discord | 32 | 1 | 1 | 4 | 0 | routes >> actions |
| tt | 32 | 6 | 11 | 5 | 1 |  |
| auth | 28 | 0 | 0 | 0 | 0 | REST only (no action) |
| automation | 27 | 0 | 0 | 2 | 0 | REST only (no action) |
| webhook | 23 | 1 | 1 | 5 | 0 | routes >> actions |
| liveop | 23 | 0 | 0 | 0 | 0 | REST only (no action) |
| platform | 22 | 8 | 8 | 6 | 0 |  |
| widget | 21 | 2 | 3 | 9 | 0 | routes >> actions |
| reward | 20 | 2 | 4 | 17 | 0 |  |
| giveaway | 19 | 3 | 3 | 3 | 0 |  |
| overlay | 18 | 0 | 0 | 0 | 0 | REST only (no action) |
| system | 17 | 0 | 0 | 0 | 0 | REST only (no action) |
| chat | 17 | 4 | 6 | 16 | 0 |  |
| community | 16 | 0 | 0 | 19 | 0 | REST only (no action) |
| analytic | 14 | 0 | 0 | 0 | 0 | REST only (no action) |
| codescript | 14 | 0 | 0 | 0 | 0 | REST only (no action) |
| platformdefault | 13 | 0 | 0 | 0 | 0 | REST only (no action) |
| tenant | 13 | 0 | 0 | 0 | 0 | REST only (no action) |
| spamdefense | 12 | 0 | 0 | 0 | 0 | REST only (no action) |
| gueststar | 12 | 0 | 0 | 0 | 0 | REST only (no action) |
| integration | 12 | 0 | 0 | 6 | 0 | REST only (no action) |
| pipeline | 12 | 0 | 0 | 0 | 0 | REST only (no action) |
| channel | 10 | 0 | 0 | 0 | 0 | REST only (no action) |
| user | 10 | 0 | 2 | 0 | 0 | REST only (no action) |
| federation | 10 | 0 | 0 | 6 | 0 | REST only (no action) |
| customdatasource | 10 | 0 | 0 | 0 | 0 | REST only (no action) |
| mediashare | 10 | 2 | 2 | 4 | 2 |  |
| stream | 9 | 4 | 4 | 18 | 0 |  |
| eventstore | 9 | 0 | 0 | 2 | 0 | REST only (no action) |
| builtin | 9 | 0 | 0 | 0 | 0 | REST only (no action) |
| gdpr | 9 | 0 | 0 | 0 | 0 | REST only (no action) |
| soundclip | 9 | 0 | 0 | 0 | 0 | REST only (no action) |
| trustsafety | 8 | 0 | 0 | 0 | 0 | REST only (no action) |
| eventresponse | 8 | 0 | 0 | 0 | 0 | REST only (no action) |
| marketplace | 8 | 0 | 0 | 1 | 0 | REST only (no action) |
| timer | 8 | 0 | 0 | 0 | 0 | REST only (no action) |
| viewer | 7 | 0 | 0 | 0 | 0 | REST only (no action) |
| command | 7 | 3 | 3 | 4 | 27 |  |
| dashboard | 7 | 0 | 0 | 0 | 0 | REST only (no action) |
| picklist | 7 | 1 | 1 | 0 | 0 |  |
| featureflag | 6 | 0 | 0 | 0 | 0 | REST only (no action) |
| asset | 6 | 0 | 0 | 0 | 0 | REST only (no action) |
| vt | 6 | 6 | 6 | 2 | 0 |  |
| bundle | 6 | 0 | 0 | 0 | 0 | REST only (no action) |
| compliance | 6 | 0 | 0 | 0 | 0 | REST only (no action) |
| quote | 6 | 1 | 1 | 1 | 1 |  |
| eventsub | 5 | 0 | 0 | 0 | 0 | REST only (no action) |
| support | 5 | 0 | 0 | 0 | 0 | REST only (no action) |
| egressallowlist | 5 | 0 | 0 | 0 | 0 | REST only (no action) |
| game | 5 | 2 | 2 | 0 | 0 |  |
| role | 5 | 0 | 0 | 0 | 0 | REST only (no action) |
| voicetrigger | 5 | 0 | 0 | 0 | 0 | REST only (no action) |
| widgetgallery | 5 | 0 | 0 | 0 | 0 | REST only (no action) |
| platformbot | 4 | 0 | 0 | 0 | 0 | REST only (no action) |
| chatpoll | 4 | 0 | 0 | 0 | 0 | REST only (no action) |
| chattrigger | 4 | 0 | 0 | 0 | 0 | REST only (no action) |
| permit | 4 | 0 | 0 | 0 | 0 | REST only (no action) |
| platformtemplate | 4 | 0 | 0 | 0 | 0 | REST only (no action) |
| setting | 4 | 0 | 0 | 0 | 0 | REST only (no action) |
| sr | 4 | 0 | 0 | 0 | 0 | REST only (no action) |
| supporter | 4 | 0 | 0 | 1 | 0 | REST only (no action) |
| provider | 3 | 0 | 0 | 0 | 0 | REST only (no action) |
| actionpermission | 3 | 0 | 0 | 0 | 0 | REST only (no action) |
| bot | 3 | 0 | 0 | 0 | 0 | REST only (no action) |
| permission | 3 | 0 | 0 | 0 | 0 | REST only (no action) |
| trust | 3 | 0 | 0 | 0 | 0 | REST only (no action) |
| engagement | 3 | 0 | 0 | 3 | 0 | REST only (no action) |
| pronoun | 3 | 0 | 0 | 0 | 0 | REST only (no action) |
| twitch | 3 | 0 | 0 | 8 | 0 | REST only (no action) |
| readaloud | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| job | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| supportcontact | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| audiomix | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| clip | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| chatidentity | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| feature | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| notification | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| overlaytoken | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| pipelineexecution | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| overlaythemecolor | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| sdk | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| acces | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| audit | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| errorbudget | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| event | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| health | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| impersonation | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| security | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| stat | 1 | 0 | 2 | 0 | 0 | REST only (no action) |
| usage | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| twitchbroadcasterid | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| action | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| commandpreset | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| deletepreview | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| import | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| join | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| leave | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| rendermanifest | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| reset | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| resetpreview | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| restore | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| scope | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| me | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| template | 1 | 0 | 1 | 0 | 0 | REST only (no action) |
| oauthrelay | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| oauthrelayj | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| obsbridge | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| voicelistener | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| customcode | 0 | 1 | 1 | 2 | 0 |  |
| identity | 0 | 5 | 5 | 32 | 7 |  |
| sound | 0 | 2 | 2 | 0 | 0 |  |
| stage | 0 | 1 | 1 | 0 | 0 |  |
| viewerdata | 0 | 3 | 3 | 0 | 2 |  |
| customevent | 0 | 0 | 0 | 2 | 0 |  |
| platformcontent | 0 | 0 | 0 | 1 | 0 |  |
| var | 0 | 0 | 2 | 0 | 0 |  |
| arg | 0 | 0 | 1 | 0 | 0 |  |
| http | 0 | 0 | 1 | 0 | 0 |  |
| storage | 0 | 0 | 4 | 0 | 0 |  |
| schedule | 0 | 0 | 1 | 0 | 0 |  |
| **total** | 996 | 126 | 153 | 257 | 42 | |

Domains with REST routes and no pipeline action: 93 of 113. Routes in them: 514 of 996.
