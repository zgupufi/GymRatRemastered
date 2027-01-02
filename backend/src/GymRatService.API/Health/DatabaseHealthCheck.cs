using GymRatService.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GymRatService.API.Health;

public sealed class DatabaseHealthCheck(GymRatDbContext database, SchemaReadiness schema) : IHealthCheck
{
    private const string NpgsqlProvider = "Npgsql.EntityFrameworkCore.PostgreSQL";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        if (!await database.Database.CanConnectAsync(cancellationToken))
        {
            return HealthCheckResult.Unhealthy();
        }

        if (schema.Confirmed || database.Database.ProviderName != NpgsqlProvider)
        {
            return HealthCheckResult.Healthy();
        }

        var required = schema.RequiredChangesets.ToArray();
        var applied = await database.Database
            .SqlQuery<int>($"SELECT count(DISTINCT id)::int AS \"Value\" FROM databasechangelog WHERE id = ANY({required})")
            .SingleAsync(cancellationToken);
        if (applied < required.Length)
        {
            return HealthCheckResult.Unhealthy();
        }

        schema.Confirm();

        return HealthCheckResult.Healthy();
    }
}
