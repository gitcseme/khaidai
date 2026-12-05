using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Khaidai.Core.Data;

/// <summary>Lets `dotnet ef` build the model for migrations without a running database.</summary>
public sealed class DesignTimeDbFactory : IDesignTimeDbContextFactory<KhaidaiDb>
{
    public KhaidaiDb CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<KhaidaiDb>()
            .UseNpgsql("Host=localhost;Database=khaidai_design")
            .Options;

        return new KhaidaiDb(options);
    }
}
