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

namespace NomNomzBot.Api.Models;

/// <summary>
/// The self-describing first-time-setup contract a dashboard renders the onboarding flow from: an ordered list of
/// steps plus an overall <see cref="Complete"/> flag. Each step carries everything the UI needs — copy, the exact
/// redirect URI to register, the API call that satisfies it, the input fields, and its live completion state — so
/// the onboarding pages need no hardcoded knowledge of the steps.
/// </summary>
public sealed record SetupWizardDto(bool Complete, IReadOnlyList<SetupStepDto> Steps);

/// <summary>One onboarding step: presentation + live state + the action and fields that complete it.</summary>
public sealed record SetupStepDto(
    string Key,
    string Title,
    string Description,
    bool Required,
    bool Complete,
    string Status,
    IReadOnlyList<string> Instructions,
    SetupActionDto Action,
    IReadOnlyList<SetupFieldDto> Fields,
    // The one-click "use the shared app" affordance — present only on a login-platform step that ships a
    // public default client id (today just twitch_app). Null on every step with no shared-app alternative
    // (the bot step, and the confidential-client optional integrations). Choosing this records the SAME kind
    // of deliberate decision as saving BYOC credentials via <see cref="Action"/> — either one completes the
    // step; this is never a fallback the step completes on its own.
    SetupActionDto? UseSharedAction = null
);

/// <summary>
/// How a UI completes a step. <c>Type</c> is <c>save_credentials</c> (POST/PUT the <see cref="SetupStepDto.Fields"/>
/// to <c>Endpoint</c>) or <c>oauth_redirect</c> (GET <c>Endpoint</c> for a URL to send the browser to, then poll
/// <c>PollEndpoint</c> for completion).
/// </summary>
public sealed record SetupActionDto(
    string Type,
    string Method,
    string Endpoint,
    string? PollEndpoint
);

/// <summary>One input the user fills in for a step (key, label, control type, required flag, help text).</summary>
public sealed record SetupFieldDto(
    string Key,
    string Label,
    string Type,
    bool Required,
    string? Help
);

/// <summary>
/// Builds the onboarding wizard contract from the live setup state + the public base URL. Pure (no I/O) so the
/// step structure, the exact redirect URIs, and the completion mapping are unit-tested directly; the controller
/// just supplies the state.
/// </summary>
public static class SetupWizard
{
    public static SetupWizardDto Build(
        bool hasTwitchClientId,
        bool hasTwitchSecret,
        bool hasTwitchDecision,
        bool hasPlatformBot,
        bool hasDiscord,
        bool hasYouTube,
        string baseUrl
    )
    {
        string root = baseUrl.TrimEnd('/');
        Uri origin = new(root);
        // Twitch and Google send a person back only to https, or to this computer itself.
        bool secureAddress = origin.Scheme == Uri.UriSchemeHttps || origin.IsLoopback;
        string registerRoot = secureAddress switch
        {
            true => root,
            false => new UriBuilder(origin) { Host = "localhost" }.Uri.GetLeftPart(
                UriPartial.Authority
            ),
        };

        List<string> twitchInstructions =
        [
            "Bring your own app (encouraged): open the Twitch Developer Console at https://dev.twitch.tv/console/apps and register a new application.",
            $"Set the OAuth Redirect URL to exactly: {registerRoot}/api/v1/auth/twitch/callback",
            "Choose the \"Chat Bot\" category, create it, then copy the Client ID.",
            "A Client Secret is optional. The bot signs in with a code without one. Add it for one-tap sign-in and to add a bot account.",
        ];
        // The shared choice needs a shipped client id; without one it would finish a step nobody can sign in with.
        if (hasTwitchClientId)
            twitchInstructions.Add(
                "Prefer not to register your own app? Use the shared NomNomzBot app instead — one click, no fields."
            );

        List<SetupStepDto> steps =
        [
            new(
                "twitch_app",
                "Connect your Twitch application",
                "The bot talks to Twitch through a Twitch app. Register your own app and save its Client ID. The Client Secret is optional."
                    + Note(
                        secureAddress,
                        "You opened the bot on a plain http address. Twitch accepts only https or localhost, so register the localhost address shown here and sign in with a code."
                    ),
                Required: true,
                // Complete only once the operator made a DELIBERATE, RECORDED decision — BYOC saved, or the
                // shared app explicitly chosen via UseSharedAction below. A client id merely being READY
                // (Status below — the shipped config default resolving on its own) is NOT a decision and must
                // never complete this step on its own; that was the onboarding-skip bug.
                Complete: hasTwitchDecision,
                // Status still reports what's USABLE right now (any source, including the shipped default) —
                // this is what the "ready_device" copy and the shared-app affordance's availability key off.
                Status: !hasTwitchClientId ? "missing"
                    : hasTwitchSecret ? "ready_redirect"
                    : "ready_device",
                Instructions: twitchInstructions,
                Action: new(
                    "save_credentials",
                    "PUT",
                    "/api/v1/system/setup/credentials/twitch",
                    null
                ),
                Fields:
                [
                    new(
                        "clientId",
                        "Client ID",
                        "text",
                        true,
                        "From your Twitch app's settings page."
                    ),
                    new(
                        "clientSecret",
                        "Client Secret (optional)",
                        "password",
                        false,
                        "Optional. Needed for one-tap sign-in and for a bot account. Twitch shows it only once."
                    ),
                ],
                // The one-click alternative to BYOC: records the operator's choice to run on the shared public
                // client id (already usable via device-code — Status above) without registering their own app.
                UseSharedAction: hasTwitchClientId switch
                {
                    true => new(
                        "use_shared",
                        "POST",
                        "/api/v1/system/setup/credentials/twitch/use-shared",
                        null
                    ),
                    false => null,
                }
            ),
            new(
                "platform_bot",
                "Authorize the bot account (optional)",
                "Add a separate Twitch account for the bot to post chat from. Skip it and the broadcaster account acts as the bot."
                    + Note(
                        secureAddress,
                        "Adding it here needs an https or localhost address. After you sign in, you can add it with a code."
                    ),
                Required: false,
                Complete: hasPlatformBot,
                Status: (secureAddress, hasPlatformBot) switch
                {
                    (false, _) => "needs_secure_address",
                    (true, true) => "connected",
                    (true, false) => "disconnected",
                },
                Instructions:
                [
                    "Only needed if you want a separate account replying as the bot. Without it, the broadcaster account speaks.",
                    "This needs the Client Secret of your Twitch app.",
                    "Log into Twitch as the bot's own account in this browser first.",
                    "Start the authorization, then approve the requested chat scopes.",
                ],
                Action: new(
                    "oauth_redirect",
                    "GET",
                    "/api/v1/system/setup/bot/oauth-url",
                    "/api/v1/system/setup/bot/status"
                ),
                Fields: []
            ),
            new(
                "discord",
                "Discord (optional)",
                "Connect a Discord app for notifications and guild sync.",
                Required: false,
                Complete: hasDiscord,
                Status: hasDiscord ? "configured" : "not_configured",
                Instructions:
                [
                    "Create an application at https://discord.com/developers/applications.",
                    $"Add the OAuth2 Redirect: {root}/api/v1/integrations/discord/callback",
                    "Copy the Client ID and Client Secret from the OAuth2 page.",
                    "On the Bot page, reset the token and copy it. The bot cannot post in Discord without it.",
                ],
                Action: new(
                    "save_credentials",
                    "PUT",
                    "/api/v1/system/setup/credentials/discord",
                    null
                ),
                Fields:
                [
                    new("clientId", "Client ID", "text", true, null),
                    new("clientSecret", "Client Secret", "password", true, null),
                    new("botToken", "Bot Token", "password", true, "Developer Portal, Bot page."),
                ]
            ),
            new(
                "youtube",
                "YouTube (optional)",
                "Add a Google app so channels can connect their YouTube account."
                    + Note(
                        secureAddress,
                        "Google accepts only https or localhost, so connecting a channel does not work at a plain http address."
                    ),
                Required: false,
                Complete: hasYouTube,
                Status: hasYouTube ? "configured" : "not_configured",
                Instructions:
                [
                    "Create OAuth credentials at https://console.cloud.google.com/apis/credentials.",
                    $"Add the Authorized redirect URI for signing in: {registerRoot}/api/v1/auth/youtube/callback",
                    $"Add the Authorized redirect URI for connecting: {registerRoot}/api/v1/integrations/youtube/callback",
                    "Copy the Client ID and Client Secret.",
                ],
                Action: new(
                    "save_credentials",
                    "PUT",
                    "/api/v1/system/setup/credentials/youtube",
                    null
                ),
                Fields:
                [
                    new("clientId", "Client ID", "text", true, null),
                    new("clientSecret", "Client Secret", "password", true, null),
                ]
            ),
        ];

        // Complete = onboarding done = at least one platform's app has a RECORDED DECISION (today just
        // Twitch's — BYOC or explicit shared-app choice). Mirrors SystemController.GetStatus's
        // OnboardingComplete exactly; the platform bot is NOT part of this — it's per-channel work the
        // wizard's own "platform_bot" step still tracks (see its own Complete/Status above), never a reason
        // to keep onboarding "not done".
        return new(hasTwitchDecision, steps);
    }

    private static string Note(bool secureAddress, string warning) =>
        secureAddress switch
        {
            true => string.Empty,
            false => $" {warning}",
        };
}
