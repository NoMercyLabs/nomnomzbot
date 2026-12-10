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
using System.Text.RegularExpressions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Platform.Services;
using NomNomzBot.Infrastructure.CustomCode;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// Every script capability key: the fixed catalog of <see cref="ScriptCapabilityBroker"/> plus one
/// <c>actions.invoke:&lt;type&gt;</c> per registered action. A key is "handled" when the bridge's own
/// <c>DispatchFixed</c> returns a delegate bound to the bridge; a no-op fallback is reported as not handled.
/// The second method reads the source of that switch and the broker accepting every key in one real grant.
/// </summary>
public static partial class ScriptGrantExtractor
{
    public static async Task<RawList> ExtractAsync()
    {
        ScriptCapabilityBroker catalogBroker = new(Substitute.For<IFeatureService>());
        IReadOnlyList<ScriptCapabilityDescriptor> fixedKeys = catalogBroker.Catalog;

        ScriptHostBridge bridge = CapabilityContainer.Bare<ScriptHostBridge>(
            typeof(ScriptHostBridge)
        );
        MethodInfo dispatch =
            typeof(ScriptHostBridge).GetMethod(
                "DispatchFixed",
                BindingFlags.NonPublic | BindingFlags.Instance
            )
            ?? throw new InvalidOperationException("ScriptHostBridge.DispatchFixed was not found.");

        List<object> entries = [];
        List<string> unhandled = [];
        foreach (ScriptCapabilityDescriptor key in fixedKeys)
        {
            Delegate? handler = dispatch.Invoke(bridge, [key.Key]) as Delegate;
            bool handled = ReferenceEquals(handler?.Target, bridge);
            if (!handled)
                unhandled.Add(key.Key);
            entries.Add(
                new
                {
                    Name = key.Key,
                    Kind = key.SideEffecting ? "do" : "get",
                    Source = "ScriptCapabilityBroker.CatalogEntries",
                    key.FloorTier,
                    key.FeatureFlagKey,
                    key.SideEffecting,
                    BridgeHandler = handled switch
                    {
                        true => handler!.Method.Name,
                        false => "none (no-op fallback in DispatchFixed)",
                    },
                    Handled = handled,
                }
            );
        }

        List<string> actionTypes =
        [
            .. CapabilityContainer
                .RegisteredImplementationsOf(typeof(ICommandAction))
                .Select(t => CapabilityContainer.Create<ICommandAction>(t).ActionType)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
        List<string> dynamicKeys = [.. actionTypes.Select(a => ScriptActionInvoker.KeyPrefix + a)];
        entries.AddRange(
            dynamicKeys.Select<string, object>(k => new
            {
                Name = k,
                Kind = "do",
                Source = "ScriptActionInvoker.KeyPrefix + ICommandAction.ActionType",
                FloorTier = "tos",
                FeatureFlagKey = "custom_code",
                SideEffecting = true,
                BridgeHandler = "InvokeAction (every actions.invoke key)",
                Handled = true,
            })
        );

        IFeatureService features = Substitute.For<IFeatureService>();
        features
            .IsFeatureEnabledAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(true);
        ScriptCapabilityBroker broker = new(features, CapabilityContainer.Provider);
        List<string> every = [.. fixedKeys.Select(k => k.Key), .. dynamicKeys];
        Result<ScriptCapabilityGrant> grant = await broker.BuildGrantAsync(Guid.NewGuid(), every);
        int accepted = grant.IsSuccess ? grant.Value.Granted.Count : 0;

        List<string> switchKeys = ReadSwitchKeys();
        List<string> notInCatalog = [.. switchKeys.Except(fixedKeys.Select(k => k.Key))];
        string explanation =
            $"fixed keys {fixedKeys.Count}, dynamic action keys {dynamicKeys.Count}. "
            + $"Keys without a bridge handler: {(unhandled.Count == 0 ? "none" : string.Join(", ", unhandled))}. "
            + $"Switch keys in DispatchFixed source: {switchKeys.Count}; not in the catalog: {(notInCatalog.Count == 0 ? "none" : string.Join(", ", notInCatalog))}. "
            + (grant.IsSuccess ? string.Empty : $"Grant refused: {grant.ErrorMessage}.");
        return new(
            "script-grants.json",
            "script-grants",
            entries,
            "one real BuildGrantAsync over every key (accepted count)",
            accepted,
            explanation
        );
    }

    private static List<string> ReadSwitchKeys()
    {
        string file = Path.Combine(
            CapabilityDump.ServerRoot(),
            "src",
            "NomNomzBot.Infrastructure",
            "CustomCode",
            "ScriptHostBridge.cs"
        );
        string source = File.ReadAllText(file);
        int start = source.IndexOf("DispatchFixed(string", StringComparison.Ordinal);
        int end = source.IndexOf("_ =>", start, StringComparison.Ordinal);
        if (start < 0 || end < 0)
            return [];
        return [.. SwitchArm().Matches(source[start..end]).Select(m => m.Groups[1].Value)];
    }

    [GeneratedRegex("\"([A-Za-z.]+)\"\\s*=>", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SwitchArm();
}
