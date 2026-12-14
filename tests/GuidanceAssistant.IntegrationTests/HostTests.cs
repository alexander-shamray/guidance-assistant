using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace GuidanceAssistant.IntegrationTests;

/// <summary>What the host answers before any endpoint of its own is reached.</summary>
public sealed class HostTests : IDisposable
{
    private const string Key = "a-key-for-tests";

    private readonly WebApplicationFactory<Program> _host = new WebApplicationFactory<Program>()
        .WithWebHostBuilder(web => web
            .UseSetting("Auth:ApiKeys:0:Name", "tests")
            .UseSetting("Auth:ApiKeys:0:Key", Key));

    public void Dispose() => _host.Dispose();

    private async Task<HttpResponseMessage> GetAsync(string path, string? key = null)
    {
        HttpClient client = _host.CreateClient();
        if (key is not null)
            client.DefaultRequestHeaders.Add("X-Api-Key", key);

        return await client.GetAsync(path, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Live_probe_answers_without_a_key() =>
        (await GetAsync("/health/live")).StatusCode.ShouldBe(HttpStatusCode.OK);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a-key-for-test")]
    [InlineData("a-key-for-testS")]
    public async Task An_unknown_route_without_a_known_key_is_unauthorised(string? key)
    {
        HttpResponseMessage response = await GetAsync("/nothing", key);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    [Fact]
    public async Task An_unknown_route_with_a_known_key_is_not_found() =>
        (await GetAsync("/nothing", Key)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

    [Fact]
    public async Task Every_answer_carries_the_security_header()
    {
        HttpResponseMessage response = await GetAsync("/nothing");

        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
    }

    [Theory]
    [InlineData("", "a-key")]
    [InlineData("caller", "")]
    public void A_host_with_an_incomplete_key_does_not_start(string name, string key)
    {
        using WebApplicationFactory<Program> host = _host.WithWebHostBuilder(web => web
            .UseSetting("Auth:ApiKeys:0:Name", name)
            .UseSetting("Auth:ApiKeys:0:Key", key));

        Should.Throw<Exception>(() => host.CreateClient()).ToString().ShouldContain("Auth:ApiKeys");
    }

    [Fact]
    public void A_host_with_no_key_does_not_start()
    {
        using WebApplicationFactory<Program> host = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(web => web.UseEnvironment("Production"));

        Should.Throw<Exception>(() => host.CreateClient()).ToString().ShouldContain("Auth:ApiKeys");
    }
}
