using Common.Web;
using GuidanceAssistant.Api;
using GuidanceAssistant.Core.Prompting;
using GuidanceAssistant.Infrastructure;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// A missing dependency or a captured scoped service stops the start rather than a first request.
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateOnBuild = true;
    options.ValidateScopes = true;
});

builder.AddObservability();
builder.Services.AddCommonProblemDetails();
builder.Services.AddCommonRequestTimeouts(RequestTimeout(builder.Configuration));
builder.Services.AddApiKeys();
builder.Services.AddAskLimits();

// The corpus and the prompts are copied beside the program, so it finds them wherever it is started from.
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddGuidanceInfrastructure(builder.Configuration);
builder.Services.AddAnswering(builder.Configuration, AppContext.BaseDirectory);
builder.Services.AddAsking();

WebApplication app = builder.Build();

// The order is behaviour: what stands above catches, or writes on, the answer of what stands below.
app.UseSecurityHeaders();
app.UseExceptionHandler();
app.UseCorrelationId();
app.UseRequestTimeouts();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapCommonHealthEndpoints();
app.MapAsk();

// Reads the prompt now, so that a bad one stops the start rather than a first question.
app.Services.GetRequiredService<PromptTemplate>();

app.Run();

static TimeSpan RequestTimeout(IConfiguration configuration)
{
    const string Name = "RequestTimeoutSeconds";
    int seconds = configuration.GetValue(Name, 60);
    return seconds > 0
        ? TimeSpan.FromSeconds(seconds)
        : throw new InvalidOperationException($"{Name} is {seconds}, and has to be more than 0.");
}

// Top-level statements compile to an internal Program, which WebApplicationFactory<Program> cannot see.
public partial class Program;
