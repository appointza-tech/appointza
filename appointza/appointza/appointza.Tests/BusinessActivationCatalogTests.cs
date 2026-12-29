using System.Data;
using appointza.Services;
using Xunit;

namespace appointza.Tests;

public class BusinessActivationCatalogTests
{
    private static DataTable CountTable(long total)
    {
        var table = new DataTable();
        table.Columns.Add("total", typeof(long));
        table.Rows.Add(total);
        return table;
    }

    [Fact]
    public async Task EmptyCatalog_IsFirstItem()
    {
        var db = new FakeDb();
        db.EnqueueQueryResult(CountTable(0));
        Assert.True(await BusinessActivationCatalog.IsCatalogEmptyTransaction(db, 12));
    }

    [Fact]
    public async Task ExistingItems_AreNotFirst()
    {
        var db = new FakeDb();
        db.EnqueueQueryResult(CountTable(3));
        Assert.False(await BusinessActivationCatalog.IsCatalogEmptyTransaction(db, 12));
    }

    [Fact]
    public async Task CountsServicesEventsAndRooms_IncludingSoftDeleted()
    {
        var db = new FakeDb();
        db.EnqueueQueryResult(CountTable(0));
        await BusinessActivationCatalog.IsCatalogEmptyTransaction(db, 77);

        var count = Assert.Single(db.ExecutedCommands, c => c.CommandText.Contains("organisationservices WHERE"));
        Assert.Contains("FROM events WHERE organisation_id", count.CommandText);
        Assert.Contains("FROM organisation_rooms WHERE organisation_id", count.CommandText);
        Assert.DoesNotContain("isactive", count.CommandText);
        Assert.Equal(77L, Convert.ToInt64(count.Parameters["organisationid"].Value));
    }

    [Fact]
    public async Task InvalidOrganisation_IsNotFirst()
    {
        var db = new FakeDb();
        Assert.False(await BusinessActivationCatalog.IsCatalogEmptyTransaction(db, 0));
        Assert.Empty(db.ExecutedCommands);
    }

    [Fact]
    public async Task QueryFailure_NeverThrows_AndIsNotFirst()
    {
        var db = new FakeDb();
        var bad = new DataTable();
        bad.Columns.Add("other", typeof(long));
        bad.Rows.Add(0L);
        db.EnqueueQueryResult(bad);
        Assert.False(await BusinessActivationCatalog.IsCatalogEmptyTransaction(db, 5));
    }

    [Fact]
    public void CreateResponses_ExposeFirstCatalogItemFlag()
    {
        Assert.NotNull(typeof(appointza.Models.OrganisationServices).GetProperty("is_first_catalog_item"));
        Assert.NotNull(typeof(appointza.Models.Event).GetProperty("is_first_catalog_item"));
        Assert.NotNull(typeof(appointza.Models.Hospitality.OrganisationRoom).GetProperty("is_first_catalog_item"));
    }
}
