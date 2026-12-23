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

using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Common.Models.Crypto;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Services;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Tts.Interfaces;
using NomNomzBot.Infrastructure.Tts;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// The Azure voice region becomes part of the speech address, so a channel's key may only ever go to a
/// Microsoft speech host. Saves go through the real controller and <see cref="TtsConfigService"/>; the dialed
/// address is read from the provider the real <see cref="ByokTtsProviderFactory"/> builds from the stored row.
/// </summary>
public sealed class TtsConfigControllerAzureRegionTests
{
    private static readonly Guid Broadcaster = Guid.CreateVersion7();
    private static readonly Guid DekId = Guid.CreateVersion7();
    private const string FakeKey = "made-up-azure-key";

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<string> Dialed { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Dialed.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") }
            );
        }
    }

    private static ISubjectKeyService SubjectKeys()
    {
        ISubjectKeyService keys = Substitute.For<ISubjectKeyService>();
        keys.GetOrCreateSubjectKeyAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(DekId));
        keys.ProtectAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CipherAad>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new CipherPayload("sealed", "nonce")));
        keys.UnprotectAsync(
                Arg.Any<Guid>(),
                Arg.Any<CipherPayload>(),
                Arg.Any<CipherAad>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(FakeKey));
        return keys;
    }

    private static TtsConfigController Controller(TtsConfigControllerOwnVoiceTestDbContext db)
    {
        TtsConfigService service = new(
            db,
            Substitute.For<ITtsService>(),
            Substitute.For<IEventBus>(),
            SubjectKeys(),
            Substitute.For<Application.Identity.Services.IUserService>(),
            new PlatformTtsVoiceDefault(db),
            Substitute.For<ITtsLexiconService>(),
            new SpokenNameFormatter()
        );

        return new(
            service,
            Substitute.For<ITtsLexiconService>(),
            db,
            Substitute.For<ICurrentUserService>(),
            Substitute.For<IWidgetService>(),
            Substitute.For<ITtsDispatchService>(),
            Substitute.For<NomNomzBot.Api.Hubs.IWidgetNotifier>(),
            Substitute.For<ITtsClearedQueueRefund>()
        );
    }

    private static ByokTtsProviderFactory Factory(
        TtsConfigControllerOwnVoiceTestDbContext db,
        RecordingHandler handler
    )
    {
        IHttpClientFactory http = Substitute.For<IHttpClientFactory>();
        http.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(handler, false));
        return new(db, SubjectKeys(), http, NullLoggerFactory.Instance, []);
    }

    private static async Task SeedConfigAsync(
        TtsConfigControllerOwnVoiceTestDbContext db,
        string? region
    )
    {
        db.TtsConfigs.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                SubjectKeyId = DekId,
                AzureApiKeyCipher = "sealed",
                AzureApiKeyNonce = "nonce",
                AzureKeyVersion = 1,
                AzureRegion = region,
            }
        );
        await db.SaveChangesAsync();
    }

    private static async Task AssertDialsAsync(
        TtsConfigControllerOwnVoiceTestDbContext db,
        string region
    )
    {
        RecordingHandler handler = new();
        Result<ITtsProvider> provider = await Factory(db, handler)
            .CreateForChannelAsync(Broadcaster, "azure");

        provider.IsSuccess.Should().BeTrue(provider.ErrorMessage);
        await provider.Value.GetVoicesAsync();
        await provider.Value.SynthesizeAsync("hello", "en-US-JennyNeural");

        handler
            .Dialed.Should()
            .Equal(
                $"https://{region}.tts.speech.microsoft.com/cognitiveservices/voices/list",
                $"https://{region}.tts.speech.microsoft.com/cognitiveservices/v1"
            );
    }

    private static void AssertRefused(IActionResult result, string field)
    {
        BadRequestObjectResult refused = result.Should().BeOfType<BadRequestObjectResult>().Subject;
        StatusResponseDto<object> body = (StatusResponseDto<object>)refused.Value!;
        body.Message.Should().Contain("letters and digits").And.Contain("westeurope");
        body.Data.Should()
            .BeEquivalentTo(new { Key = "tts.config.error.azureRegionInvalid", Field = field });
    }

    public static TheoryData<string> NotARegion =>
        [
            "evil.example/x",
            "evil.example#",
            "user@evil.example",
            "west europe",
            "west-europe",
            "westeurope:8080",
            "westeurope\n.evil",
            "wéstéurope",
            new string('a', 51),
        ];

    [Theory]
    [MemberData(nameof(NotARegion))]
    public async Task The_config_save_refuses_it_and_keeps_the_stored_region(string region)
    {
        TtsConfigControllerOwnVoiceTestDbContext db =
            TtsConfigControllerOwnVoiceTestDbContext.New();
        await SeedConfigAsync(db, "westus2");

        IActionResult result = await Controller(db)
            .UpdateConfig(
                Broadcaster.ToString(),
                new() { AzureRegion = region },
                CancellationToken.None
            );

        AssertRefused(result, "azureRegion");
        (await db.TtsConfigs.AsNoTracking().SingleAsync()).AzureRegion.Should().Be("westus2");
        await AssertDialsAsync(db, "westus2");
    }

    [Theory]
    [MemberData(nameof(NotARegion))]
    public async Task The_key_save_refuses_it_and_stores_neither_key_nor_region(string region)
    {
        TtsConfigControllerOwnVoiceTestDbContext db =
            TtsConfigControllerOwnVoiceTestDbContext.New();

        IActionResult result = await Controller(db)
            .SetByokKey(
                Broadcaster.ToString(),
                "azure",
                new() { ApiKey = FakeKey, Region = region },
                CancellationToken.None
            );

        AssertRefused(result, "region");
        (await db.TtsConfigs.AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task A_key_saved_with_a_region_stores_it_trimmed_and_dials_it()
    {
        TtsConfigControllerOwnVoiceTestDbContext db =
            TtsConfigControllerOwnVoiceTestDbContext.New();

        IActionResult result = await Controller(db)
            .SetByokKey(
                Broadcaster.ToString(),
                "azure",
                new() { ApiKey = FakeKey, Region = "  northeurope " },
                CancellationToken.None
            );

        result.Should().BeOfType<OkObjectResult>();
        (await db.TtsConfigs.SingleAsync()).AzureRegion.Should().Be("northeurope");
        await AssertDialsAsync(db, "northeurope");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_first_key_saved_with_an_empty_region_dials_the_default(string region)
    {
        TtsConfigControllerOwnVoiceTestDbContext db =
            TtsConfigControllerOwnVoiceTestDbContext.New();

        IActionResult result = await Controller(db)
            .SetByokKey(
                Broadcaster.ToString(),
                "azure",
                new() { ApiKey = FakeKey, Region = region },
                CancellationToken.None
            );

        result.Should().BeOfType<OkObjectResult>();
        TtsConfig stored = await db.TtsConfigs.SingleAsync();
        stored.AzureApiKeyCipher.Should().Be("sealed");
        stored.AzureRegion.Should().BeNull();
        await AssertDialsAsync(db, "westeurope");
    }

    [Fact]
    public async Task A_blank_stored_region_dials_the_default()
    {
        TtsConfigControllerOwnVoiceTestDbContext db =
            TtsConfigControllerOwnVoiceTestDbContext.New();
        await SeedConfigAsync(db, "");

        await AssertDialsAsync(db, "westeurope");
    }

    [Fact]
    public async Task The_config_save_stores_the_region_trimmed_and_dials_it()
    {
        TtsConfigControllerOwnVoiceTestDbContext db =
            TtsConfigControllerOwnVoiceTestDbContext.New();
        await SeedConfigAsync(db, "westus2");

        IActionResult result = await Controller(db)
            .UpdateConfig(
                Broadcaster.ToString(),
                new() { AzureRegion = " eastus2 " },
                CancellationToken.None
            );

        result.Should().BeOfType<OkObjectResult>();
        (await db.TtsConfigs.SingleAsync()).AzureRegion.Should().Be("eastus2");
        await AssertDialsAsync(db, "eastus2");
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task An_empty_config_save_clears_the_region_and_the_default_is_dialed(
        string region
    )
    {
        TtsConfigControllerOwnVoiceTestDbContext db =
            TtsConfigControllerOwnVoiceTestDbContext.New();
        await SeedConfigAsync(db, "westus2");

        IActionResult result = await Controller(db)
            .UpdateConfig(
                Broadcaster.ToString(),
                new() { AzureRegion = region },
                CancellationToken.None
            );

        result.Should().BeOfType<OkObjectResult>();
        (await db.TtsConfigs.SingleAsync()).AzureRegion.Should().BeNull();
        await AssertDialsAsync(db, "westeurope");
    }

    [Fact]
    public async Task A_bad_stored_region_is_a_voice_that_is_not_set_up()
    {
        TtsConfigControllerOwnVoiceTestDbContext db =
            TtsConfigControllerOwnVoiceTestDbContext.New();
        await SeedConfigAsync(db, "evil.example/x");
        RecordingHandler handler = new();

        Result<ITtsProvider> provider = await Factory(db, handler)
            .CreateForChannelAsync(Broadcaster, "azure");

        provider.IsFailure.Should().BeTrue();
        provider.ErrorCode.Should().Be("NOT_FOUND");
        handler.Dialed.Should().BeEmpty();
    }

    [Fact]
    public async Task A_bad_configured_region_leaves_the_bot_voice_unconfigured_and_silent()
    {
        RecordingHandler handler = new();
        IHttpClientFactory http = Substitute.For<IHttpClientFactory>();
        http.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(handler, false));
        AzureTtsProvider provider = new(
            http,
            NullLogger<AzureTtsProvider>.Instance,
            FakeKey,
            "evil.example/x"
        );

        (await provider.GetVoicesAsync()).Should().BeEmpty();
        (await provider.SynthesizeAsync("hello", "en-US-JennyNeural")).AudioData.Should().BeEmpty();

        provider.IsConfigured.Should().BeFalse();
        handler.Dialed.Should().BeEmpty();
    }
}
