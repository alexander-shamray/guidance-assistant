using System.Runtime.CompilerServices;

namespace GuidanceAssistant.IntegrationTests;

/// <summary>Keeps a host's disposal from waiting ten seconds for a collector no test runs.</summary>
internal static class ExporterTimeout
{
    private const string Variable = "OTEL_EXPORTER_OTLP_TIMEOUT";

    [ModuleInitializer]
    internal static void Shorten()
    {
        if (Environment.GetEnvironmentVariable(Variable) is null)
            Environment.SetEnvironmentVariable(Variable, "200");
    }
}
