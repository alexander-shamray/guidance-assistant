using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace GuidanceAssistant.Infrastructure.Persistence;

/// <summary>For <c>dotnet ef migrations add</c>, which reads the model and connects to nothing.</summary>
public sealed class GuidanceDbContextFactory : IDesignTimeDbContextFactory<GuidanceDbContext>
{
    public GuidanceDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<GuidanceDbContext>().UseSqlServer().Options);
}
