using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GuidanceAssistant.IntegrationTests;

/// <summary>What the host answers before any endpoint of its own is reached.</summary>
public sealed class HostTests : IDisposable
{
    private const string Key = "a-key-for-tests";

    private const string OtherKey = "another-key-for-tests";

    private readonly WebApplicationFactory<Program> _host = new WebApplicationFactory<Program>()
        .WithWebHostBuilder(web => web
            .UseSetting("Auth:ApiKeys:0:Name", "tests")
            .UseSetting("Auth:ApiKeys:0:Key", Key)
            .UseSetting("Auth:ApiKeys:1:Name", "others")
            .UseSetting("Auth:ApiKeys:1:Key", OtherKey));

    public void Dispose() => _host.Dispose();

    private async Task<HttpResponseMessage> GetAsync(string path, string? key = null)
    {
        HttpClient client = _host.CreateClient();
        if (key is not null)
            client.DefaultRequestHeaders.Add("X-Api-Key", key);

        return await client.GetAsync(path, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    [InlineData("/health/startup")]
    public async Task A_probe_answers_without_a_key(string path) =>
        (await GetAsync(path)).StatusCode.ShouldBe(HttpStatusCode.OK);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a-key-for-test")]
    [InlineData("a-key-for-testS")]
    public async Task An_unknown_route_without_a_known_key_is_unauthorised(string? key)
    {
        HttpResponseMessage response = await GetAsync("/nothing", key);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().ShouldBe("ApiKey");
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/problem+json");
    }

    [Fact]
    public async Task A_header_sent_twice_is_unauthorised()
    {
        HttpClient client = _host.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", [Key, OtherKey]);

        HttpResponseMessage response = await client.GetAsync("/nothing", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(Key, "tests")]
    [InlineData(OtherKey, "others")]
    public async Task A_caller_has_the_name_of_their_key(string key, string name)
    {
        await using AsyncServiceScope scope = _host.Services.CreateAsyncScope();
        DefaultHttpContext request = new() { RequestServices = scope.ServiceProvider };
        request.Request.Headers["X-Api-Key"] = key;

        AuthenticateResult result = await request.AuthenticateAsync();

        result.Principal.ShouldNotBeNull().Identity.ShouldNotBeNull().Name.ShouldBe(name);
    }

    [Fact]
    public async Task An_unknown_route_with_a_known_key_is_not_found() =>
        (await GetAsync("/nothing", Key)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

    [Theory]
    [InlineData("/health/live", null)]
    [InlineData("/nothing", null)]
    [InlineData("/nothing", Key)]
    public async Task An_answer_carries_the_security_header_whatever_its_status(string path, string? key)
    {
        HttpResponseMessage response = await GetAsync(path, key);

        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
    }

    [Theory]
    [InlineData("", "a-key")]
    [InlineData("caller", "")]
    [InlineData("caller", "a-key\n")]
    [InlineData("caller", "a key")]
    [InlineData("caller", "clé")]
    [InlineData("caller", OtherKey)]
    public void A_host_with_an_unusable_key_does_not_start(string name, string key)
    {
        using WebApplicationFactory<Program> host = _host.WithWebHostBuilder(web => web
            .UseSetting("Auth:ApiKeys:0:Name", name)
            .UseSetting("Auth:ApiKeys:0:Key", key));

        Should.Throw<Exception>(() => host.CreateClient()).ToString().ShouldContain("Auth:ApiKeys");
    }

    [Fact]
    public void A_host_whose_settings_file_holds_a_null_key_does_not_start()
    {
        using MemoryStream settings = new("""{"Auth":{"ApiKeys":[{"Name":"caller","Key":null}]}}"""u8.ToArray());
        using WebApplicationFactory<Program> host = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(web => web
                .UseEnvironment("Production")
                .ConfigureAppConfiguration(configuration => configuration.AddJsonStream(settings)));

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
