using GuidanceAssistant.Core.Ingestion;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GuidanceAssistant.Api;

public sealed class CorpusReadinessCheck(CorpusReadiness readiness) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default) =>
        await readiness.FindProblemAsync(cancellationToken) is { } problem
            ? HealthCheckResult.Unhealthy(problem)
            : HealthCheckResult.Healthy();
}
