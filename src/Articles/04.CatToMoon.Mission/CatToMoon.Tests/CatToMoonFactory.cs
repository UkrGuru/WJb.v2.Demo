using CatToMoon.Server.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace CatToMoon.Tests;

public sealed class CatToMoonFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestConnString =
        "Server=(localdb)\\mssqllocaldb2025;Database=CatToMoonTestDb;Trusted_Connection=True;TrustServerCertificate=True;";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:SqlServer", TestConnString);
        builder.UseSetting("Mission:TimeScale", "0.01");
    }

    public async ValueTask InitializeAsync()
    {
        // Ensure clean database before test suite starts
        const string masterConn = "Server=(localdb)\\mssqllocaldb2025;Database=master;Trusted_Connection=True;TrustServerCertificate=True;";
        await using var conn = new SqlConnection(masterConn);
        await conn.OpenAsync();

        const string recreateSql = """
            IF DB_ID(N'CatToMoonTestDb') IS NOT NULL
            BEGIN
                ALTER DATABASE [CatToMoonTestDb] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [CatToMoonTestDb];
            END;
            CREATE DATABASE [CatToMoonTestDb];
            """;

        await using var cmd = new SqlCommand(recreateSql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        try
        {
            await base.DisposeAsync();
        }
        catch (NullReferenceException)
        {
            // Ignore WJbHostImpl shutdown race condition in test host teardown
        }
    }

}
