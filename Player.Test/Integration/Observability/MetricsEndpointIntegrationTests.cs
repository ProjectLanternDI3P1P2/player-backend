using System.Net;
using FluentAssertions;
using Player.Presentation.Extensions;
using Player.Test.Integration.Players;

namespace Player.Test.Integration.Observability;

[Collection(PlayerEndpointCollection.Name)]
public sealed class MetricsEndpointIntegrationTests(PlayerEndpointFixture fixture)
{
    [Fact]
    public async Task Metrics_OnTheManagementPort_IsServed()
    {
        HttpClient client = fixture.HttpClient;
        client.BaseAddress = new Uri($"http://localhost:{ApplicationExtension.ManagementPort}/");

        HttpResponseMessage response = await client.GetAsync(
            "metrics",
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Metrics_OnThePublicPort_IsNotServed()
    {
        HttpClient client = fixture.HttpClient;
        client.BaseAddress = new Uri("http://localhost:8080/");

        HttpResponseMessage response = await client.GetAsync(
            "metrics",
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Metrics_WithoutPort_IsNotServed()
    {
        HttpClient client = fixture.HttpClient;

        HttpResponseMessage response = await client.GetAsync(
            "metrics",
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
