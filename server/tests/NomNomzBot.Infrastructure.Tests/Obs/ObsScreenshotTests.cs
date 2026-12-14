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

using FluentAssertions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// Proves the screenshot request OBS receives: size and compression quality go only when the caller set them.
/// </summary>
public sealed class ObsScreenshotTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f9a1");

    private const string Image = "data:image/jpg;base64,AA==";

    private static ObsResponse Answer(ObsRequest request) =>
        new(true, new Dictionary<string, object?> { ["imageData"] = Image }, null);

    private static async Task<ObsRequest> SentAsync(ObsScreenshotRequest screenshot)
    {
        List<ObsRequest> requests = [];
        ObsControlService service = new(ObsSceneLayoutFixtures.Transport(requests, Answer));

        Result<string> shot = await service.ScreenshotAsync(Channel, screenshot);

        shot.Value.Should().Be(Image);
        return requests.Should().ContainSingle().Subject;
    }

    [Fact]
    public async Task A_screenshot_without_a_size_sends_no_size_or_quality_fields()
    {
        ObsRequest sent = await SentAsync(new("Webcam", "png"));

        sent.RequestType.Should().Be("GetSourceScreenshot");
        sent.RequestData.Should()
            .BeEquivalentTo(
                new Dictionary<string, object?>
                {
                    ["sourceName"] = "Webcam",
                    ["imageFormat"] = "png",
                }
            );
    }

    [Fact]
    public async Task A_screenshot_with_a_size_sends_exactly_the_given_values()
    {
        ObsRequest sent = await SentAsync(new("Webcam", "jpg", 320, 180, 60));

        sent.RequestData.Should()
            .BeEquivalentTo(
                new Dictionary<string, object?>
                {
                    ["sourceName"] = "Webcam",
                    ["imageFormat"] = "jpg",
                    ["imageWidth"] = 320,
                    ["imageHeight"] = 180,
                    ["imageCompressionQuality"] = 60,
                }
            );
    }
}
