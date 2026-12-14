using Common.Web;
using GuidanceAssistant.Api;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// A missing dependency or a captured scoped service stops the start rather than a first request.
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateOnBuild = true;
    options.ValidateScopes = true;
});

builder.AddObservability();
builder.Services.AddCommonProblemDetails();
builder.Services.AddCommonRequestTimeouts(TimeSpan.FromSeconds(60));
builder.Services.AddHealthChecks();
builder.Services.AddApiKeys();

WebApplication app = builder.Build();

// The order is behaviour: what stands above catches, or writes on, the answer of what stands below.
app.UseSecurityHeaders();
app.UseExceptionHandler();
app.UseCorrelationId();
app.UseRequestTimeouts();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

app.MapCommonHealthEndpoints(ownsNoReadinessDependencies: true);

app.Run();

// Top-level statements compile to an internal Program, which WebApplicationFactory<Program> cannot see.
public partial class Program;
