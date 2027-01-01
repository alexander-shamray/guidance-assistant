using System.Net;
using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Prompting;
using GuidanceAssistant.Core.Retrieval;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GuidanceAssistant.IntegrationTests;

/// <summary>What the host answers before any endpoint of its own is reached.</summary>
public sealed class HostTests : IDisposable
{
    private const string Key = "a-key-for-tests";

    private const string OtherKey = "another-key-for-tests";

    private const string NoDatabase = "Server=127.0.0.1,1;Connect Timeout=1;ConnectRetryCount=0";

    private readonly WebApplicationFactory<Program> _host = new WebApplicationFactory<Program>()
        .WithWebHostBuilder(web => web
            .UseSetting("ConnectionStrings:Guidance", NoDatabase)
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
    [InlineData(null, 60)]
    [InlineData("180", 180)]
    public void A_request_has_a_minute_unless_the_settings_say_otherwise(string? setting, int seconds)
    {
        using WebApplicationFactory<Program> host =
            _host.WithWebHostBuilder(web =>
            {
                if (setting is not null)
                    web.UseSetting("RequestTimeoutSeconds", setting);
            });

        host.Services.GetRequiredService<IOptions<RequestTimeoutOptions>>().Value
            .DefaultPolicy.ShouldNotBeNull().Timeout.ShouldBe(TimeSpan.FromSeconds(seconds));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("a minute")]
    public void A_request_timeout_that_is_none_stops_the_start(string setting)
    {
        using WebApplicationFactory<Program> host =
            _host.WithWebHostBuilder(web => web.UseSetting("RequestTimeoutSeconds", setting));

        Should.Throw<Exception>(() => host.Services).ToString().ShouldContain("RequestTimeoutSeconds");
    }

    [Theory]
    [InlineData("/health/live", HttpStatusCode.OK)]
    [InlineData("/health/ready", HttpStatusCode.ServiceUnavailable)]
    [InlineData("/health/startup", HttpStatusCode.ServiceUnavailable)]
    public async Task A_probe_answers_without_a_key_and_only_liveness_without_a_database(
        string path,
        HttpStatusCode status) =>
        (await GetAsync(path)).StatusCode.ShouldBe(status);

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

    [Theory]
    [InlineData("Production", 15, false)]
    [InlineData("Production", 16, true)]
    [InlineData("Staging", 15, false)]
    [InlineData("Development", 1, true)]
    public void A_key_has_sixteen_characters_at_least_outside_development(string environment, int length, bool starts)
    {
        using WebApplicationFactory<Program> host = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(web => web
                .UseEnvironment(environment)
                .UseSetting("ConnectionStrings:Guidance", NoDatabase)
                .UseSetting("Models:Chat:Endpoint", "http://127.0.0.1:1/v1")
                .UseSetting("Models:Chat:ApiKey", "none")
                .UseSetting("Models:Chat:Model", "none")
                .UseSetting("Models:Chat:ContextTokens", "16384")
                .UseSetting("Models:Embedding:Endpoint", "http://127.0.0.1:1/v1")
                .UseSetting("Models:Embedding:ApiKey", "none")
                .UseSetting("Models:Embedding:Model", "none")
                .UseSetting("Models:Embedding:Dimensions", "1024")
                .UseSetting("Auth:ApiKeys:0:Name", "tests")
                .UseSetting("Auth:ApiKeys:0:Key", new string('k', length)));

        if (starts)
            Should.NotThrow(() => host.CreateClient());
        else
            Should.Throw<Exception>(() => host.CreateClient()).ToString().ShouldContain("at least 16 characters");
    }

    [Theory]
    [InlineData("Models:Chat:Model", "")]
    [InlineData("Models:Chat:ContextTokens", "0")]
    [InlineData("Models:Chat:ContextTokens", "8192")]
    [InlineData("Models:Embedding:Dimensions", "0")]
    [InlineData("Retrieval:MaxDistance", "3")]
    [InlineData("Answer:MaxOutputTokens", "0")]
    [InlineData("Answer:PromptVersion", "answer.v0")]
    public void A_host_with_a_setting_out_of_range_does_not_start(string setting, string value)
    {
        using WebApplicationFactory<Program> host =
            _host.WithWebHostBuilder(web => web.UseSetting(setting, value));

        Should
            .Throw<Exception>(() => host.CreateClient())
            .ToString().ShouldContain(value.Length > 1 ? value : setting.Split(':')[^1]);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    public void The_context_has_to_hold_the_longest_prompt_and_its_replies(int beyond, bool starts)
    {
        int needed = ContextEstimate.Tokens(
            _host.Services.GetRequiredService<CorpusChunks>(),
            _host.Services.GetRequiredService<PromptTemplate>(),
            new RetrievalOptions(),
            new AnswerOptions());
        using WebApplicationFactory<Program> host =
            _host.WithWebHostBuilder(web => web.UseSetting("Models:Chat:ContextTokens", $"{needed + beyond}"));

        if (starts)
            Should.NotThrow(() => host.CreateClient());
        else
            Should.Throw<Exception>(() => host.CreateClient()).ToString().ShouldContain($"can take {needed} tokens");
    }

    [Theory]
    [InlineData("Retrieval:TopK", "50")]
    [InlineData("Answer:MaxOutputTokens", "5000")]
    public void A_setting_that_makes_the_prompt_too_long_stops_the_start(string setting, string value)
    {
        using WebApplicationFactory<Program> host =
            _host.WithWebHostBuilder(web => web.UseSetting(setting, value));

        Should.Throw<Exception>(() => host.CreateClient()).ToString().ShouldContain("Models:Chat:ContextTokens");
    }

    [Fact]
    public void A_host_whose_settings_file_holds_a_null_key_does_not_start()
    {
        using MemoryStream settings = new("""{"Auth":{"ApiKeys":[{"Name":"caller","Key":null}]}}"""u8.ToArray());
        using WebApplicationFactory<Program> host = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(web => web
                .UseEnvironment("Production")
                .UseSetting("ConnectionStrings:Guidance", NoDatabase)
                .ConfigureAppConfiguration(configuration => configuration.AddJsonStream(settings)));

        Should.Throw<Exception>(() => host.CreateClient()).ToString().ShouldContain("Auth:ApiKeys");
    }

    [Fact]
    public void A_host_with_no_key_does_not_start()
    {
        using WebApplicationFactory<Program> host = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(web => web
                .UseEnvironment("Production")
                .UseSetting("ConnectionStrings:Guidance", NoDatabase));

        Should.Throw<Exception>(() => host.CreateClient()).ToString().ShouldContain("Auth:ApiKeys");
    }
}
