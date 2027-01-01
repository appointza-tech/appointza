using System.Data;
using appointza.AwsS3;
using appointza.Models;
using appointza.Services;
using appointza.Utils;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace appointza.Tests;

public class FilesServiceTests
{
    private static FilesService CreateService(FakeDb db, UsersContext? userContext = null)
    {
        var dbProvider = TestContextFactory.CreateDbProvider(db).Object;
        var (state, _) = TestContextFactory.CreateRequestState(userContext);
        var env = Options.Create(new ApplicationEnvironment
        {
            baseUrl = "https://appointza.com",
            awss3config = new ApplicationEnvironmentAwsS3ConfigData
            {
                iss3enabled = false,
            },
        });
        var s3 = new AwsS3Service(NullLogger<AwsS3Service>.Instance, env);
        var tenantAccess = new TenantAccessService(dbProvider, state);
        return new FilesService(
            dbProvider,
            new QueryBuilderProvider(),
            state,
            env,
            s3,
            tenantAccess);
    }

    private static DataTable MetadataTable(long id, string type, long createdBy)
    {
        var table = new DataTable();
        table.Columns.Add("id", typeof(long));
        table.Columns.Add("type", typeof(string));
        table.Columns.Add("version", typeof(int));
        table.Columns.Add("createdby", typeof(long));
        table.Columns.Add("createdon", typeof(DateTime));
        table.Columns.Add("modifiedby", typeof(long));
        table.Columns.Add("modifiedon", typeof(DateTime));
        table.Columns.Add("attributes", typeof(string));
        table.Columns.Add("isactive", typeof(bool));
        table.Columns.Add("issuspended", typeof(bool));
        table.Columns.Add("parentid", typeof(long));
        table.Columns.Add("isfactory", typeof(bool));
        table.Columns.Add("notes", typeof(string));
        table.Rows.Add(id, type, 1, createdBy, DateTime.UtcNow, createdBy, DateTime.UtcNow, "{}", true, false, 0L, false, "");
        return table;
    }

    [Fact]
    public async Task Get_loads_database_content_bytes_when_s3_is_disabled()
    {
        var db = new FakeDb();
        var pngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4 };

        // 1. SelectTransaction metadata row
        db.EnqueueQueryResult(MetadataTable(104, "png", createdBy: 94));
        // 2. IsReferencedAsync(db, 104, 0) -> referenced (e.g. organisation logo / template)
        var refTable = new DataTable();
        refTable.Columns.Add("?column?", typeof(int));
        refTable.Rows.Add(1);
        db.EnqueueQueryResult(refTable);
        // 3. SelectContentByIdTransaction
        var contentTable = new DataTable();
        contentTable.Columns.Add("content", typeof(byte[]));
        contentTable.Rows.Add(pngBytes);
        db.EnqueueQueryResult(contentTable);

        var service = CreateService(db, userContext: null);
        var result = await service.Get(104);

        Assert.Equal(104, result.id);
        Assert.Equal("png", result.type);
        Assert.Equal(pngBytes, result.content);
        Assert.Contains(db.ExecutedCommands, c => c.CommandText.Contains("referencevalue", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(db.ExecutedCommands, c => c.CommandText.Contains("organisation_rooms", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(db.ExecutedCommands, c => c.CommandText.Contains("SELECT content", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Get_rejects_unreferenced_file_for_anonymous_caller_without_loading_content()
    {
        var db = new FakeDb();

        // 1. SelectTransaction metadata row
        db.EnqueueQueryResult(MetadataTable(888, "png", createdBy: 94));
        // 2. IsReferencedAsync -> empty (not referenced anywhere)
        db.EnqueueQueryResult(new DataTable());

        var service = CreateService(db, userContext: null);

        var ex = await Assert.ThrowsAsync<AppException>(() => service.Get(888));
        Assert.Equal(AppException.ErrorCodes.FileNotFound, ex.code);
        Assert.DoesNotContain(db.ExecutedCommands, c => c.CommandText.Contains("SELECT content", StringComparison.OrdinalIgnoreCase));
    }
}
