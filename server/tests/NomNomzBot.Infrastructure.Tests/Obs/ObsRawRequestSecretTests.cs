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

using System.Text.Json.Nodes;
using FluentAssertions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Infrastructure.Obs;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// The raw OBS pass-through never hands out the stream key: a <c>GetStreamServiceSettings</c> answer keeps the
/// server and the service, and its key, password and bearer token come back hidden.
/// </summary>
public sealed class ObsRawRequestSecretTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f912");

    private const string SettingsJson =
        """{"server":"rtmp://live.twitch.tv/app","key":"live_123_secret","password":"pw","bearer_token":"bt","service":"Twitch"}""";

    private static ObsResponse StreamSettingsAnswer() =>
        new(
            true,
            new Dictionary<string, object?>
            {
                ["streamServiceType"] = "rtmp_common",
                ["streamServiceSettings"] = SettingsJson,
            },
            null
        );

    private static JsonObject SettingsOf(ObsResponse response) =>
        JsonNode.Parse((string)response.ResponseData!["streamServiceSettings"]!)!.AsObject();

    private static void ShouldBeHidden(ObsResponse response)
    {
        JsonObject settings = SettingsOf(response);
        settings["key"]!.GetValue<string>().Should().Be("[hidden]");
        settings["password"]!.GetValue<string>().Should().Be("[hidden]");
        settings["bearer_token"]!.GetValue<string>().Should().Be("[hidden]");
        settings["server"]!.GetValue<string>().Should().Be("rtmp://live.twitch.tv/app");
        settings["service"]!.GetValue<string>().Should().Be("Twitch");
        response.ResponseData!["streamServiceType"].Should().Be("rtmp_common");
        response
            .ResponseData!["streamServiceSettings"]
            .As<string>()
            .Should()
            .NotContain("live_123_secret");
    }

    [Fact]
    public async Task A_raw_stream_settings_read_hides_the_stream_key()
    {
        IObsTransport transport = Substitute.For<IObsTransport>();
        transport
            .SendAsync(
                Channel,
                Arg.Any<Guid>(),
                Arg.Any<ObsRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(StreamSettingsAnswer()));

        Result<ObsResponse> result = await new ObsControlService(transport).RequestAsync(
            Channel,
            new("GetStreamServiceSettings", null)
        );

        result.IsSuccess.Should().BeTrue();
        ShouldBeHidden(result.Value);
    }

    [Fact]
    public async Task A_raw_batch_hides_the_stream_key_and_leaves_other_answers_alone()
    {
        ObsResponse other = new(
            true,
            new Dictionary<string, object?> { ["currentProgramSceneName"] = "Stream" },
            null
        );
        IObsTransport transport = Substitute.For<IObsTransport>();
        transport
            .SendBatchAsync(
                Channel,
                Arg.Any<Guid>(),
                Arg.Any<ObsRequestBatch>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success<IReadOnlyList<ObsResponse>>([other, StreamSettingsAnswer()]));

        Result<IReadOnlyList<ObsResponse>> result = await new ObsControlService(
            transport
        ).RequestBatchAsync(
            Channel,
            new([new("GetCurrentProgramScene", null), new("GetStreamServiceSettings", null)])
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(2);
        result.Value[0].Should().BeSameAs(other);
        ShouldBeHidden(result.Value[1]);
    }
}
