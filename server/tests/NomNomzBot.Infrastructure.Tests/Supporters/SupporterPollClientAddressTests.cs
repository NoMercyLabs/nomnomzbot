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
using System.Net.Sockets;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application;
using NomNomzBot.Infrastructure.Supporters;

namespace NomNomzBot.Infrastructure.Tests.Supporters;

/// <summary>
/// Proves the registered donation feed client checks the address it dials: a feed address that lands on this
/// machine is refused, and the listener that waits there never sees a connection.
/// </summary>
public sealed class SupporterPollClientAddressTests
{
    [Theory]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    public async Task A_loopback_feed_address_is_refused_before_a_connection_is_made(string host)
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        await using ServiceProvider provider = BuildProvider();
        using HttpClient client = provider
            .GetRequiredService<IHttpClientFactory>()
            .CreateClient(SupporterPollHostedService.HttpClientName);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));

        Exception? refusal = await Record.ExceptionAsync(() =>
            client.GetAsync($"https://{host}:{port}/donations", timeout.Token)
        );

        listener.Pending().Should().BeFalse("no connection may reach a loopback address");
        refusal.Should().NotBeNull();
        refusal.ToString().Should().Contain("non-public address");
    }

    private static ServiceProvider BuildProvider()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Encryption:Key"] = Convert.ToBase64String(new byte[32]),
                    ["Jwt:Secret"] = "test-secret-key-at-least-32-characters-long!!",
                    ["ConnectionStrings:DefaultConnection"] =
                        "Host=localhost;Database=supporter_client_test;Username=test;Password=test",
                }
            )
            .Build();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton(configuration);
        services.AddApplication();
        services.AddInfrastructure(configuration);
        return services.BuildServiceProvider();
    }
}
