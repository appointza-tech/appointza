using System.Data;
using appointza.Models;
using appointza.Services;
using appointza.Utils;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace appointza.Tests;

/// <summary>
/// Documents BUG-07: LoadCredentials must dispose the first reader before LoadSmtpPassword
/// runs a second query on the same connection (Npgsql "command already in progress").
/// </summary>
public class OrganisationEmailMailCredentialsTests
{
    [Fact]
    public async Task ResolveCredentials_DisposesReader_BeforeLoadingSmtpPassword()
    {
        var db = new FakeDb();

        // First query: email connection row (LoadCredentials)
        var credsTable = new DataTable();
        credsTable.Columns.Add("integration_id", typeof(long));
        credsTable.Columns.Add("connection_name", typeof(string));
        credsTable.Columns.Add("email_provider", typeof(string));
        credsTable.Columns.Add("email_address", typeof(string));
        credsTable.Columns.Add("sender_name", typeof(string));
        credsTable.Columns.Add("reply_to", typeof(string));
        credsTable.Columns.Add("smtp_host", typeof(string));
        credsTable.Columns.Add("smtp_port", typeof(int));
        credsTable.Columns.Add("smtp_tls_mode", typeof(string));
        credsTable.Columns.Add("smtp_username", typeof(string));
        credsTable.Rows.Add(42L, "Gmail", "gmail", "ops@example.com", "Ops", "", "smtp.gmail.com", 587, "starttls", "ops@example.com");
        db.EnqueueQueryResult(credsTable);

        // Second query: smtp password secret (LoadSmtpPassword) — must run after reader dispose
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Development");
        var protector = new SecretProtector(Options.Create(new ApplicationEnvironment
        {
            jwtsecret = "unit-test-jwt-secret-material-32b",
        }));
        var encrypted = protector.Encrypt("app-password-value");
        var secretTable = new DataTable();
        secretTable.Columns.Add("encrypted_value", typeof(string));
        secretTable.Rows.Add(encrypted);
        db.EnqueueQueryResult(secretTable);

        // EnsureSchema uses ExecuteNonQuery
        for (var i = 0; i < 4; i++)
            db.EnqueueNonQueryResult(0);

        var dbProvider = TestContextFactory.CreateDbProvider(db);
        var (state, _) = TestContextFactory.CreateRequestState(new UsersContext
        {
            userid = 1,
            organisationid = 7,
        });

        var sut = new OrganisationEmailMailService(
            dbProvider.Object,
            state,
            protector,
            NullLogger<OrganisationEmailMailService>.Instance);

        var creds = await sut.ResolveCredentials(7);

        Assert.Equal(42L, creds.integration_id);
        Assert.Equal("ops@example.com", creds.email_address);
        Assert.Equal("smtp.gmail.com", creds.smtp_host);
        Assert.Equal("app-password-value", creds.smtp_password);

        var selects = db.ExecutedCommands
            .Select(c => c.CommandText ?? "")
            .Where(sql => sql.Contains("SELECT", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.True(selects.Count >= 2, "Expected credentials SELECT then secrets SELECT after reader dispose.");
        Assert.Contains(selects, sql => sql.Contains("email_connections", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(selects, sql => sql.Contains("integration_secrets", StringComparison.OrdinalIgnoreCase));
    }
}
