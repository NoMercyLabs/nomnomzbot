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

using NomNomzBot.Application.CustomEvents.Services;

namespace NomNomzBot.Infrastructure.CustomEvents.Presets;

/// <summary>
/// HypeRate heart-rate socket preset (custom-events.md D6), as HypeRate's own SDKs speak it
/// (github.com/HypeRate/HypeRate-Unity-SDK). The streamer types the device code after <c>device=</c>; the secret
/// is a HypeRate API key.
/// </summary>
internal sealed class HypeRatePreset : ICustomDataSourcePreset
{
    private const string HeartRatePath = "$.payload.hr";

    public string Key => "hyperate";
    public string DisplayName => "HypeRate (Heart Rate)";

    public CustomDataSourceTemplate Template { get; } =
        new(
            SourceKind: "socket",
            DefaultEndpointUrl: "wss://app.hyperate.io/socket/websocket?device=&token=",
            AuthKindHint: "token_query_param",
            DefaultFieldMap: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["bpm"] = HeartRatePath,
            },
            Socket: new(
                OpeningMessage: """{"topic":"hr:{value}","event":"phx_join","payload":{},"ref":1}""",
                Heartbeat: new(
                    """{"topic":"phoenix","event":"heartbeat","payload":{},"ref":0}""",
                    TimeSpan.FromSeconds(10)
                ),
                AddressParameter: "device",
                DataPath: HeartRatePath
            )
        );
}
