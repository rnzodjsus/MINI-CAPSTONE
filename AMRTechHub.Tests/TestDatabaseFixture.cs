using AMRTechHub.Data;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace AMRTechHub.Tests;

// Shared fixture: points DatabaseHelper at an isolated test database so
// integration tests never touch the deployed data. Override the target with
// AMRTECHHUB_TEST_DB; a "Search Path=<schema>" entry keeps tests in their own
// schema when the database is shared.
public sealed class TestDatabaseFixture
{
    public static readonly string ConnectionString =
        Environment.GetEnvironmentVariable("AMRTECHHUB_TEST_DB")
        ?? "Host=localhost;Port=5432;Database=amrtechhub_tests;Username=postgres;Password=postgres";

    public DatabaseHelper Db { get; }

    public TestDatabaseFixture()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = ConnectionString
            })
            .Build();

        Db = new DatabaseHelper(config);
        Db.EnsureDatabaseInitialized();
    }

    public static string? ReadStoredHash(string email)
    {
        using NpgsqlConnection conn = new(ConnectionString);
        conn.Open();
        using NpgsqlCommand cmd = new("SELECT PasswordHash FROM Users WHERE LOWER(Email) = LOWER(@Email)", conn);
        cmd.Parameters.AddWithValue("@Email", email);
        return cmd.ExecuteScalar()?.ToString();
    }

    public static void WriteStoredHash(string email, string hash)
    {
        using NpgsqlConnection conn = new(ConnectionString);
        conn.Open();
        using NpgsqlCommand cmd = new("UPDATE Users SET PasswordHash = @Hash WHERE LOWER(Email) = LOWER(@Email)", conn);
        cmd.Parameters.AddWithValue("@Hash", hash);
        cmd.Parameters.AddWithValue("@Email", email);
        if (cmd.ExecuteNonQuery() != 1)
            throw new InvalidOperationException($"Expected exactly one user row for {email}.");
    }
}
