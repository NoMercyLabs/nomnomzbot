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

using System.Text.Json;
using FluentAssertions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Infrastructure.Obs;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// Proves the input-kinds read: every kind OBS offers comes back with its default settings, the defaults cost one
/// batch that does not halt, and a kind OBS refuses to describe keeps its place without settings.
/// </summary>
public sealed class ObsInputKindsTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f9a1");

    // GetInputKindList and GetInputDefaultSettings in the field names of the obs-websocket v5 protocol reference.
    private static ObsResponse Answer(ObsRequest request) =>
        request.RequestType switch
        {
            "GetInputKindList" => Ok("inputKinds", """["image_source","browser_source"]"""),
            "GetInputDefaultSettings" => request.RequestData?["inputKind"] switch
            {
                "image_source" => Ok("defaultInputSettings", """{"unload":false}"""),
                _ => Ok("defaultInputSettings", """{"width":800,"height":600}"""),
            },
            _ => new(false, null, "unexpected request " + request.RequestType),
        };

    private static ObsResponse Ok(string key, object? value) =>
        new(true, new Dictionary<string, object?> { [key] = value }, null);

    [Fact]
    public async Task Answers_every_kind_with_its_defaults_from_one_batch()
    {
        List<ObsRequest> requests = [];
        IObsTransport transport = ObsSceneLayoutFixtures.Transport(requests, Answer);

        Result<IReadOnlyList<ObsInputKindDto>> result = await new ObsControlService(
            transport
        ).GetInputKindsAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Select(k => k.Kind).Should().Equal("image_source", "browser_source");
        result
            .Value[0]
            .DefaultSettings!.Value.GetProperty("unload")
            .GetBoolean()
            .Should()
            .BeFalse();
        JsonElement browser = result.Value[1].DefaultSettings!.Value;
        browser.GetProperty("width").GetInt32().Should().Be(800);
        browser.GetProperty("height").GetInt32().Should().Be(600);
        requests
            .Select(r => r.RequestType)
            .Should()
            .Equal("GetInputKindList", "GetInputDefaultSettings", "GetInputDefaultSettings");
        requests[0].RequestData!["unversioned"].Should().Be(false);
        await transport
            .Received(1)
            .SendAsync(
                Channel,
                Arg.Any<Guid>(),
                Arg.Any<ObsRequest>(),
                Arg.Any<CancellationToken>()
            );
        await transport
            .Received(1)
            .SendBatchAsync(
                Channel,
                Arg.Any<Guid>(),
                Arg.Is<ObsRequestBatch>(b => !b.HaltOnFailure),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_refused_default_read_leaves_only_that_kind_without_settings()
    {
        IObsTransport transport = ObsSceneLayoutFixtures.Transport(
            [],
            request =>
                request.RequestData?.GetValueOrDefault("inputKind") switch
                {
                    "image_source" => new(false, null, "refused"),
                    _ => Answer(request),
                }
        );

        Result<IReadOnlyList<ObsInputKindDto>> result = await new ObsControlService(
            transport
        ).GetInputKindsAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Select(k => k.Kind).Should().Equal("image_source", "browser_source");
        result.Value[0].DefaultSettings.Should().BeNull();
        result.Value[1].DefaultSettings!.Value.GetProperty("width").GetInt32().Should().Be(800);
    }

    [Fact]
    public async Task A_kind_list_that_is_not_an_array_reads_as_no_kinds()
    {
        List<ObsRequest> requests = [];
        IObsTransport transport = ObsSceneLayoutFixtures.Transport(
            requests,
            _ => Ok("inputKinds", """{"oops":true}""")
        );

        Result<IReadOnlyList<ObsInputKindDto>> result = await new ObsControlService(
            transport
        ).GetInputKindsAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Should().BeEmpty();
        requests.Select(r => r.RequestType).Should().Equal("GetInputKindList");
    }
}
