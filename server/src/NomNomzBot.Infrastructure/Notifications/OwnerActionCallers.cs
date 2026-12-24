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

namespace NomNomzBot.Infrastructure.Notifications;

/// <summary>Who ran a failed action, as the notice says it, and the page where that is fixed.</summary>
public sealed record OwnerActionCaller(string Kind, string Name, string Route);

/// <summary>
/// Names the caller of an <see cref="OwnerActionFailure"/> from the channel's own widgets and scripts.
/// </summary>
public sealed class OwnerActionCallers(
    IReadOnlyDictionary<Guid, string> widgets,
    IReadOnlyDictionary<Guid, string> scripts
)
{
    private const string ObsActionPrefix = "obs_";

    // Older events say "widget" for every caller that is not a script; these caller names are not widgets.
    private static readonly string[] TriggerCallers =
    [
        "timer",
        "reward",
        "event",
        "shoutout",
        "chat_filter",
        "webhook",
    ];

    public OwnerActionCaller Describe(OwnerActionFailure failure) =>
        SourceOf(failure) switch
        {
            "script" => Script(failure),
            "pipeline" => new("raid", failure.Caller, WidgetRoute(failure.CallerId)),
            "widget" => Widget(failure),
            "automation" => Other("automation", failure, DeepLinkRoutes.ApiDevices),
            "dashboard" => Other("dashboard", failure, DeepLinkRoutes.Overlays),
            _ => Binding(failure),
        };

    private static string SourceOf(OwnerActionFailure failure)
    {
        if (failure.Source != "widget" || failure.CallerId is not null)
            return failure.Source;

        if (failure.Caller is "dashboard" or "widget preview")
            return "dashboard";

        if (failure.Caller == "automation")
            return "automation";

        return TriggerCallers.Contains(failure.Caller) ? "binding" : "widget";
    }

    private static OwnerActionCaller Binding(OwnerActionFailure failure) =>
        failure.Caller switch
        {
            "timer" => Other("timer", failure, DeepLinkRoutes.Timers),
            "reward" => Other("reward", failure, DeepLinkRoutes.ChannelPoints),
            "event" => Other("event", failure, DeepLinkRoutes.EventResponses),
            _ => Other("trigger", failure, DeepLinkRoutes.Pipelines),
        };

    private OwnerActionCaller Script(OwnerActionFailure failure)
    {
        if (failure.CallerId is Guid id && scripts.TryGetValue(id, out string? name))
            return new("script", name, DeepLinkRoutes.Script(id));

        return new("script_unnamed", failure.Caller, DeepLinkRoutes.Scripts);
    }

    private OwnerActionCaller Widget(OwnerActionFailure failure)
    {
        Guid? id = failure.CallerId ?? OnlyWidgetNamed(failure.Caller);
        return new("widget", failure.Caller, WidgetRoute(id));
    }

    private Guid? OnlyWidgetNamed(string name)
    {
        List<Guid> matches =
        [
            .. widgets.Where(widget => widget.Value == name).Select(widget => widget.Key),
        ];
        return matches.Count == 1 ? matches[0] : null;
    }

    private string WidgetRoute(Guid? widgetId)
    {
        if (widgetId is Guid id && widgets.ContainsKey(id))
            return DeepLinkRoutes.Widget(id);

        return DeepLinkRoutes.Overlays;
    }

    // No single widget or script to open, so the page of the thing that failed wins over the caller's page.
    private static OwnerActionCaller Other(
        string kind,
        OwnerActionFailure failure,
        string callerRoute
    ) => new(kind, failure.Caller, RouteOfAction(failure) ?? callerRoute);

    private static string? RouteOfAction(OwnerActionFailure failure)
    {
        if (failure.ActionType.StartsWith(ObsActionPrefix, StringComparison.Ordinal))
            return DeepLinkRoutes.Obs;

        string cause = ActionFailureCause.FromCode(failure.ErrorCode ?? failure.Error);
        if (cause is ActionFailureCause.NotConnected or ActionFailureCause.Permission)
            return DeepLinkRoutes.Integrations;

        bool isMusic =
            failure.ActionType.StartsWith("music_", StringComparison.Ordinal)
            || failure.ActionType.StartsWith("song_", StringComparison.Ordinal);
        return isMusic ? DeepLinkRoutes.Music : null;
    }
}
