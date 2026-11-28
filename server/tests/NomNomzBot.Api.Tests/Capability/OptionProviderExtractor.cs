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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Contracts.Pipeline;

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// Every <see cref="IPipelineOptionProvider"/> with the field kind it serves, and every
/// <see cref="PipelineActionFieldKind"/> that has no provider. The second method scans for implementers.
/// </summary>
public static class OptionProviderExtractor
{
    public static RawList Extract()
    {
        List<Type> registered = CapabilityContainer.RegisteredImplementationsOf(
            typeof(IPipelineOptionProvider)
        );
        List<(Type Type, PipelineActionFieldKind Kind)> providers =
        [
            .. registered.Select(t =>
                (t, CapabilityContainer.Create<IPipelineOptionProvider>(t).Kind)
            ),
        ];

        List<object> entries =
        [
            .. providers.Select<(Type Type, PipelineActionFieldKind Kind), object>(p => new
            {
                Name = p.Kind.ToString(),
                Kind = "provider",
                Source = p.Type.FullName,
            }),
        ];

        HashSet<PipelineActionFieldKind> served = [.. providers.Select(p => p.Kind)];
        List<PipelineActionFieldKind> missing =
        [
            .. Enum.GetValues<PipelineActionFieldKind>().Where(k => !served.Contains(k)),
        ];
        entries.AddRange(
            missing.Select<PipelineActionFieldKind, object>(k => new
            {
                Name = k.ToString(),
                Kind = "kind-without-provider",
                Source = (string?)null,
            })
        );

        int kinds = Enum.GetValues<PipelineActionFieldKind>().Length;
        int scanned = CapabilityContainer.ConcreteTypesOf(typeof(IPipelineOptionProvider)).Count;
        string explanation =
            $"{kinds} field kinds in the enum; {served.Count} have a provider ({registered.Count} provider types); "
            + $"{missing.Count} have none. The count compared below is providers + kinds-without-provider "
            + $"against scan ({scanned}) + enum size ({kinds}) minus served kinds.";
        return new(
            "option-providers.json",
            "option-providers",
            entries,
            "reflection: concrete IPipelineOptionProvider types + enum size - served kinds",
            scanned + kinds - served.Count,
            explanation
        );
    }
}
