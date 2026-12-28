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

using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Controllers;

namespace NomNomzBot.Api.Tests.Authorization;

/// <summary>
/// The durable endpoint-authorization invariant: since Gate 1 became pure entry (any authenticated caller
/// resolves any existing channel's tenant scope), an action without an explicit gate is reachable by EVERY
/// authenticated user. So every controller action must carry <c>[RequireAction]</c> (Gate 2), be explicitly
/// <c>[AllowAnonymous]</c>, carry an <c>[Authorize]</c> with Roles or a named Policy (Plane-C IAM), or appear
/// on the allowlist below — one entry per endpoint, each stating WHY it is exempt (self-scoped body check,
/// token-scoped public surface, auth flow, or a spec-cited Everyone floor with no seeded key). Adding a new
/// ungated endpoint fails this test; so does a stale allowlist entry, so the list can never rot.
/// </summary>
public sealed class EndpointAuthorizationInvariantTests
{
    /// <summary>
    /// Endpoints deliberately outside the attribute gates. Key = <c>{Controller}.{ActionMethod}</c>.
    /// The value documents WHY — every entry must hold a real, verified justification.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> Allowlist = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        ["ChannelsController.RestoreChannel"] =
            "owner-only: the tenant middleware (OwnerOfDeletedTenant) and the service both let nobody but the channel's owner through",
        // ── Self-scoped in the action body: subject bound to the JWT caller (self-or-Gate-2 / self-only) ──
        ["WidgetGalleryController.SubmitGalleryItem"] =
            "any authenticated user submits a community widget (widgets-overlays.md §5c); moderation is the gated review step",
        ["OwnNameSpamRemovalController.Get"] =
            "self-only: reads the JWT caller's own account-wide spam removal switch; no route or body subject",
        ["OwnNameSpamRemovalController.Set"] =
            "self-only: writes the JWT caller's own switch; the service refuses a support session",
        ["FavoriteEmotesController.List"] =
            "self-only: the list is filtered to the JWT caller's user id, never to a route or body subject",
        ["FavoriteEmotesController.Add"] =
            "self-only: the row is bound to the JWT caller's user id, never to a route or body subject",
        ["FavoriteEmotesController.Remove"] =
            "self-only: the delete is scoped to the JWT caller's user id, so another user's favorite is untouchable",
        ["AnalyticsController.GetViewer"] =
            "self-or-Gate-2 in body via CanReadViewerAsync (analytics.md §5 row: analytics:viewer:read, self-or-Gate-2)",
        ["AnalyticsController.GetViewerEngagement"] =
            "self-or-Gate-2 in body via CanReadViewerAsync (analytics.md §5)",
        ["AnalyticsController.GetViewerStreak"] =
            "self-or-Gate-2 in body via CanReadViewerAsync (analytics.md §5)",
        ["AnalyticsController.SetViewerOptOut"] =
            "self-or-Gate-2 in body via CanReadViewerAsync (analytics.md §5; viewer's own opt-out is self-service)",
        ["UsersController.GetUser"] =
            "self-or-Gate-2 in body via CanReadUserAsync (own row always; another user needs community:read)",
        ["UsersController.GetUserProfile"] =
            "self-or-Gate-2 in body via CanReadUserAsync (Me page reads own profile; managers hold community:read)",
        ["UsersController.UpdateUserProfile"] =
            "self-only write enforced in body (caller==userId or admin) — a manager never edits another user's identity",
        ["UsersController.GetUserChannels"] =
            "self-only in body (caller==userId or admin): the caller's own channel list",
        ["UsersController.GetUserStats"] =
            "self-only in body (caller==userId): GDPR data summary of the caller's own data",
        ["PlatformTemplatesController.Install"] =
            "Gate-2 in the service: PlatformTemplateCatalogService checks the template kind's own write key (e.g. eventresponses:write) in the target channel — one route serves every kind, so the key is not static",
        ["PlatformTemplatesController.ApplyUpdate"] =
            "Gate-2 in the service: PlatformTemplateUpdateService checks the template kind's own write key in the target channel, exactly as Install does — one route serves every kind",
        // ── GDPR self-service my-data plane: Gate-1 only, subject ALWAYS forced to the JWT sub (never body/route) ──
        ["GdprController.ExportData"] =
            "self-scoped in body: subject forced to JWT sub — gdpr-crypto.md §5.1 (right of access on own data)",
        ["GdprController.PreviewErasure"] =
            "self-scoped in body: counted erasure preview for the JWT sub only (read-only) — gdpr-crypto.md §5.1",
        ["GdprController.RequestErasure"] =
            "self-scoped in body: subject + RequestedBy forced to JWT sub / self_service — gdpr-crypto.md §5.1",
        ["GdprController.RequestOptOut"] =
            "self-scoped in body: subject forced to JWT sub — gdpr-crypto.md §5.1 (legitimate-interest opt-out)",
        ["GdprController.GetOptOutState"] =
            "Reads only the caller's own opt-out flags (subject forced to the JWT sub).",
        ["GdprController.OptBackIn"] =
            "self-scoped in body: subject forced to JWT sub — lifts only the caller's own privacy opt-out",
        ["GdprController.ListRequests"] =
            "self-scoped in body: list filtered to the caller's own requests — gdpr-crypto.md §5.1",
        ["GdprController.GetRequest"] =
            "self-scoped in body: a foreign subject's request 404s (existence is personal data) — gdpr-crypto.md §5.1",
        ["GdprController.ListConsents"] =
            "self-scoped in body: the caller's own consent ledger (subject = JWT sub) — gdpr-crypto.md §5.1",
        ["GdprController.GrantConsent"] =
            "self-scoped in body: SubjectUserId overwritten with JWT sub before the service call — gdpr-crypto.md §5.1",
        ["GdprController.WithdrawConsent"] =
            "self-scoped in body: withdraws the caller's own consent (subject = JWT sub) — gdpr-crypto.md §5.1",
        ["ChannelsController.ListChannels"] =
            "JWT-self-scoped in body: lists channels the CALLER owns/moderates (ids from the caller's claims only)",
        ["ChannelsController.GetModeratedChannels"] =
            "JWT-self-scoped in body: the caller's own moderated-channel list from their broadcaster_id claim",
        ["ChannelsController.SearchDirectory"] =
            "public directory for any signed-in user: active channels with only the public fields every visitor sees (chat-client.md §9a)",
        ["ChannelsController.OnboardChannel"] =
            "self-scoped in body (caller==request.BroadcasterId or admin): a user onboards only their own channel",
        ["CommunityController.GetMyStanding"] =
            "self-scoped: the caller's own community standing on the tenant (subject = JWT sub)",
        ["RolesController.EffectiveMe"] =
            "self-scoped: the caller's own resolved access breakdown (subject = JWT sub)",
        ["RenderManifestController.GetManifest"] =
            "self-scoped shell bootstrap (like RolesController.EffectiveMe): Gate-1 self-introspection so a "
            + "participant can boot; each aggregated section is disclosed in the body ONLY where the caller's own "
            + "resolved HeldActionKeys clear that surface's Gate-2 floor (feature:read / integration:read / twitch:diagnostics:read)",
        ["PronounsController.GetMe"] =
            "self-scoped: the caller's own pronoun state (subject = JWT sub)",
        ["PronounsController.PutMe"] =
            "self-scoped: the caller sets their own pronouns (subject = JWT sub); account-level, no channel needed",
        ["CurrencyController.GetMyAccount"] =
            "self-bound: only ever returns the CALLER's wallet (economy.md §5 accounts/me, community / Everyone)",
        ["ViewerSelfController.GetWatchedChannels"] =
            "self-bound: lists only channels where the CALLER has viewer activity (user id from the token, never the route)",
        ["ViewerSelfController.GetMySummary"] =
            "self-bound: returns only the CALLER's own tiles in the channel (user id from the token, never the route)",
        ["ViewerSelfController.GetMyMessages"] =
            "self-bound: returns only the CALLER's own chat lines in the channel (user id from the token, never the route)",
        ["ViewerSelfController.GetMyCommands"] =
            "self-bound: lists commands at or below the CALLER's own level with the CALLER's own last use (user id from the token)",
        ["ViewerSelfController.GetMyQueue"] =
            "self-bound: returns only the CALLER's own songs in the queue (user id from the token, never the route)",
        ["TtsConfigController.GetOwnVoice"] =
            "self-scoped in body: resolves the caller's OWN on-provider external id (JWT sub → UserIdentity) — a viewer reads only their own voice (tts.md §5 /tts/me/voice)",
        ["TtsConfigController.GetOwnVoices"] =
            "self-scoped: the voice list a viewer picks their OWN voice from; no viewer data, toggle-gated in the service",
        ["TtsConfigController.SetOwnVoice"] =
            "self-scoped in body: caller picks their OWN voice keyed on their JWT-resolved external id; the service enforces the ViewerVoiceSelfServiceEnabled toggle (tts.md §5 /tts/me/voice)",
        ["TtsConfigController.ClearOwnVoice"] =
            "self-scoped in body: caller resets their OWN voice keyed on their JWT-resolved external id; toggle-gated in the service (tts.md §5 /tts/me/voice)",
        // ── Own-session auth surface (identity-auth.md §5: '— (any authenticated user, own session)') ──
        ["AuthController.GetCurrentUser"] =
            "own session: auth/me returns the caller's own identity (identity-auth.md §5)",
        ["ArrivalController.GetArrival"] =
            "own session: auth/arrival returns where the caller themselves can go",
        ["ArrivalChannelController.CreateArrivalChannel"] =
            "own account: makes the caller's own channel; it takes no other person or channel",
        ["ArrivalController.SetArrivalIntent"] =
            "own account: stores the caller's own answer, which gives no right",
        ["AuthController.GetMyIdentities"] =
            "own account: auth/identities lists the caller's own linked identities (platform-identity.md §5)",
        ["AuthController.StartIdentityLink"] =
            "own account: begins linking a platform identity to the caller (subject = JWT sub) (platform-identity.md §4)",
        ["AuthController.PollIdentityLink"] =
            "own account: completes a device-grant link onto the caller (subject = JWT sub) (platform-identity.md §4)",
        ["AuthController.UnlinkIdentity"] =
            "own account: unlinks one of the caller's own identities (self-scoped by JWT sub) (platform-identity.md §4)",
        ["AuthController.SetPrimaryIdentity"] =
            "own account: sets one of the caller's own identities primary (self-scoped by JWT sub) (platform-identity.md §4)",
        ["AuthController.Logout"] =
            "own session: revokes the caller's own session tokens (identity-auth.md §5)",
        ["AuthController.LogoutAll"] =
            "own sessions: revokes every session of the caller themselves (identity-auth.md §5)",
        ["AuthController.ExitImpersonation"] =
            "own session: ends only the act-as session the caller's own token runs under (its sid + act claim, operator verified against the grant); INVALID_STATE for any other token",
        // ── Automation data plane: token-scheme authed, scope-gated in the service (automation-api.md D4) ──
        ["AutomationDataController.GetInfo"] =
            "API-token plane: [Authorize(AuthenticationSchemes=AutomationToken)] + scope 'read' enforced in AutomationCommandService (automation-api.md §4.1; no Gate-2 by design)",
        ["AutomationDataController.ListPipelines"] =
            "API-token plane: token scheme + scope 'read' + allowlist enforced in AutomationCommandService (automation-api.md §4.1)",
        ["AutomationDataController.ListSteps"] =
            "API-token plane: token scheme + scope 'read' + the key's own steps enforced in AutomationCommandService (automation-api.md §4.1)",
        ["AutomationDataController.ListStepOptions"] =
            "API-token plane: token scheme + scope 'read' + the key's own steps and its maker's rights enforced in AutomationStepOptionService (automation-api.md §4.1)",
        ["AutomationDataController.ListCommands"] =
            "API-token plane: token scheme + scope 'read' enforced in AutomationCommandService (automation-api.md §4.1)",
        ["AutomationDataController.GetEventHistory"] =
            "API-token plane: token scheme + scope 'events' and channel-bound history enforced in AutomationHistoryService",
        ["AutomationDataController.Invoke"] =
            "API-token plane: token scheme + scope 'invoke' + pipeline allowlist enforced in AutomationCommandService (automation-api.md §4.1/D5)",
        ["AutomationDataController.SendChat"] =
            "API-token plane: token scheme + scope 'chat' enforced in AutomationCommandService (automation-api.md §4.1)",
        ["AutomationDataController.Refresh"] =
            "API-token plane: token scheme only, no scope requirement — the presented token IS the credential being self-refreshed (stream-deck.md D8; not a management operation)",
        ["AutomationDataController.GetNowPlaying"] =
            "API-token plane: token scheme + scope 'read' enforced in AutomationCommandService (music-automation-controls.md §4)",
        ["AutomationDataController.GetMusicDevices"] =
            "API-token plane: token scheme + scope 'read' enforced in AutomationCommandService (music-automation-controls.md §4)",
        ["AutomationDataController.GetMusicPlaylists"] =
            "API-token plane: token scheme + scope 'read' enforced in AutomationCommandService (music-automation-controls.md §4)",
        ["AutomationDataController.GetObsScenes"] =
            "API-token plane: token scheme + scope 'read' enforced in AutomationCommandService (S-STREAMDECK-OBS-REMAINDER; obs-control.md §7 pattern mirrored onto the automation plane)",
        ["AutomationDataController.GetObsInputs"] =
            "API-token plane: token scheme + scope 'read' enforced in AutomationCommandService (S-STREAMDECK-OBS-REMAINDER; obs-control.md §7 pattern mirrored onto the automation plane)",
        ["AutomationDataController.GetObsSceneItems"] =
            "API-token plane: token scheme + scope 'read' enforced in AutomationCommandService (S-STREAMDECK-OBS-REMAINDER; obs-control.md §7 pattern mirrored onto the automation plane)",
        ["AutomationDataController.GetObsSceneTransitions"] =
            "API-token plane: token scheme + scope 'read' enforced in AutomationCommandService (S-STREAMDECK-OBS-REMAINDER; obs-control.md §7 pattern mirrored onto the automation plane)",
        ["AutomationDataController.GetObsSourceFilters"] =
            "API-token plane: token scheme + scope 'read' enforced in AutomationCommandService (S-STREAMDECK-OBS-REMAINDER; obs-control.md §7 pattern mirrored onto the automation plane)",
        ["AutomationDataController.GetObsState"] =
            "API-token plane: token scheme + scope 'read' enforced in AutomationCommandService (S-STREAMDECK-OBS-REMAINDER; obs-control.md §7 pattern mirrored onto the automation plane)",
    };

    private static bool IsExplicitlyGated(MemberInfo member)
    {
        if (member.GetCustomAttributes<RequireActionAttribute>(inherit: true).Any())
            return true;
        if (member.GetCustomAttributes<AllowAnonymousAttribute>(inherit: true).Any())
            return true;
        return member
            .GetCustomAttributes<AuthorizeAttribute>(inherit: true)
            .Any(a => !string.IsNullOrEmpty(a.Roles) || !string.IsNullOrEmpty(a.Policy));
    }

    private static IReadOnlyList<Type> ControllerTypes() =>
        [
            .. typeof(BaseController)
                .Assembly.GetTypes()
                .Where(t =>
                    t is { IsAbstract: false, IsPublic: true }
                    && typeof(ControllerBase).IsAssignableFrom(t)
                ),
        ];

    private static IReadOnlyList<MethodInfo> ActionMethods(Type controller) =>
        [
            .. controller
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m =>
                    !m.IsSpecialName
                    && m.GetCustomAttribute<NonActionAttribute>() is null
                    && m.GetCustomAttributes<HttpMethodAttribute>().Any()
                ),
        ];

    [Fact]
    public void Every_controller_action_is_explicitly_gated_or_allowlisted_with_a_reason()
    {
        List<string> violations = [];

        foreach (Type controller in ControllerTypes())
        {
            bool classGated = IsExplicitlyGated(controller);
            foreach (MethodInfo action in ActionMethods(controller))
            {
                string key = $"{controller.Name}.{action.Name}";
                bool gated = classGated || IsExplicitlyGated(action);
                if (!gated && !Allowlist.ContainsKey(key))
                    violations.Add(key);
            }
        }

        // Joined into one string so a failure prints EVERY offending endpoint, not "at least one item".
        string.Join(Environment.NewLine, violations)
            .Should()
            .BeEmpty(
                "every endpoint must carry [RequireAction] / [AllowAnonymous] / [Authorize(Roles|Policy)] "
                    + "or be allowlisted here with a documented reason — an ungated endpoint is reachable by "
                    + "ANY authenticated user now that Gate 1 is pure entry"
            );
    }

    [Fact]
    public void Allowlist_carries_no_stale_entries()
    {
        HashSet<string> knownUngated = [];
        foreach (Type controller in ControllerTypes())
        {
            bool classGated = IsExplicitlyGated(controller);
            foreach (MethodInfo action in ActionMethods(controller))
            {
                if (!classGated && !IsExplicitlyGated(action))
                    knownUngated.Add($"{controller.Name}.{action.Name}");
            }
        }

        IReadOnlyList<string> stale = [.. Allowlist.Keys.Where(k => !knownUngated.Contains(k))];
        string.Join(Environment.NewLine, stale)
            .Should()
            .BeEmpty(
                "an allowlist entry whose endpoint no longer exists (or is now gated) must be removed, "
                    + "so the list always reflects reality"
            );
    }

    private const string DeletePreview =
        "the count that the delete confirm shows: only who may delete needs it, and a read key would take it "
        + "from a person who holds the write key alone";

    /// <summary>The only GET routes that a write key may guard, each with the reason.</summary>
    private static readonly IReadOnlyDictionary<string, string> GetRoutesUnderAWriteKey =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["AssetsController.GetDeleteBlastRadius"] = DeletePreview,
            ["ChannelsController.PreviewDeleteChannel"] = DeletePreview,
            ["ChannelsController.PreviewResetChannel"] = DeletePreview,
            ["CommandsController.GetCommandDeleteBlastRadius"] = DeletePreview,
            ["CustomDataSourcesController.GetDeleteBlastRadius"] = DeletePreview,
            ["PipelinesController.GetPipelineBlastRadius"] = DeletePreview,
            ["SoundClipsController.GetDeleteBlastRadius"] = DeletePreview,
            ["WidgetsController.GetWidgetDeleteBlastRadius"] = DeletePreview,
            ["ObsController.GetBridgeSetup"] =
                "not a plain read: the first ask makes the bridge secret and shows it in full",
        };

    [Fact]
    public void A_read_never_needs_a_write_permission()
    {
        List<string> underAWriteKey = [];

        foreach (Type controller in ControllerTypes())
        {
            foreach (MethodInfo action in ActionMethods(controller))
            {
                bool isGet = action
                    .GetCustomAttributes<HttpMethodAttribute>()
                    .Any(route => route.HttpMethods.Contains("GET"));
                bool needsWrite = action
                    .GetCustomAttributes<RequireActionAttribute>()
                    .Concat(controller.GetCustomAttributes<RequireActionAttribute>())
                    .Any(gate => gate.ActionKey.EndsWith(":write", StringComparison.Ordinal));
                if (isGet && needsWrite)
                    underAWriteKey.Add($"{controller.Name}.{action.Name}");
            }
        }

        underAWriteKey
            .Should()
            .BeEquivalentTo(
                GetRoutesUnderAWriteKey.Keys,
                "a GET route needs a read key; a route that is listed here but no longer matches goes off the list"
            );
    }
}
