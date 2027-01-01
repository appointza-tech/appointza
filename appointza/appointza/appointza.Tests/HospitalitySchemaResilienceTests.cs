using System.Data;
using System.Data.Common;
using System.Reflection;
using appointza.Controllers;
using appointza.Models;
using appointza.Models.Hospitality;
using appointza.Services;
using appointza.Utils;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;

namespace appointza.Tests;

[CollectionDefinition("Hospitality bootstrap", DisableParallelization = true)]
public class HospitalityBootstrapCollection { }

[Collection("Hospitality bootstrap")]
public class HospitalitySchemaResilienceTests : IDisposable
{
    public HospitalitySchemaResilienceTests() => Reset();
    public void Dispose()
    {
        Reset();
        HospitalitySchemaBootstrap.UtcNow = () => DateTimeOffset.UtcNow;
        typeof(HospitalitySchemaBootstrap).GetField("_logger", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, null);
    }

    static void Reset()
    {
        foreach (var name in new[] { "_schemaEnsured", "_legacyEnsured", "NearbyUnavailable" })
            typeof(HospitalitySchemaBootstrap).GetField(name, BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, false);
        typeof(HospitalitySchemaBootstrap).GetField("_retryAt", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, null);
    }

    static PostgresException Pg(string state, string message) => new(message, "ERROR", "ERROR", state);

    const string Missing = "relation \"organisation_location_nearby_place\" does not exist";

    sealed class LogProvider : ILoggerFactory
    {
        public List<string> Messages { get; } = [];
        public ILogger CreateLogger(string categoryName)
        {
            var logger = new Mock<ILogger>();
            logger.Setup(l => l.Log(It.IsAny<LogLevel>(), It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
                    It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()))
                .Callback(new InvocationAction(i => Messages.Add(i.Arguments[2]?.ToString() ?? "")));
            return logger.Object;
        }
        public void AddProvider(ILoggerProvider provider) { }
        public void Dispose() { }
    }

    sealed class TestTransaction : DbTransaction
    {
        readonly DbConnection connection;
        public TestTransaction(DbConnection connection) => this.connection = connection;
        protected override DbConnection DbConnection => connection;
        public override IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;
        public override void Commit() { }
        public override void Rollback() { }
    }

    sealed class TestConnection : DbConnection
    {
        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string ConnectionString { get; set; } = "";
        public override string Database => "test";
        public override string DataSource => "test";
        public override string ServerVersion => "test";
        public override ConnectionState State => ConnectionState.Open;
        public override void ChangeDatabase(string databaseName) { }
        public override void Close() { }
        public override void Open() { }
        protected override DbCommand CreateDbCommand() => new TestCommand();
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => new TestTransaction(this);
    }

    sealed class TestCommand : DbCommand
    {
        readonly NpgsqlCommand inner = new();
        DbTransaction? transaction;
        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string CommandText { get; set; } = "";
        public override int CommandTimeout { get; set; }
        public override CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        protected override DbConnection? DbConnection { get; set; }
        protected override DbParameterCollection DbParameterCollection => inner.Parameters;
        protected override DbTransaction? DbTransaction { get => transaction; set => transaction = value; }
        public override void Cancel() { }
        public override int ExecuteNonQuery() => throw new NotSupportedException();
        public override object? ExecuteScalar() => throw new NotSupportedException();
        public override void Prepare() { }
        protected override DbParameter CreateDbParameter() => inner.CreateParameter();
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => throw new NotSupportedException();
    }

    sealed class Db : IDb
    {
        public bool Transactional { get; init; }
        public bool Aborted { get; private set; }
        public bool DenyNearbyCreate { get; set; }
        public bool DenyNearbyIndex { get; set; }
        public bool MissingTable { get; set; }
        public bool DenyNearbyRead { get; set; }
        public bool DenyLegacyOwnership { get; set; }
        public string? FailLegacy { get; set; }
        public PostgresException? OtherReadError { get; set; }
        public List<string> Sql { get; } = [];
        readonly TestConnection connection = new();
        readonly Stack<string> savepoints = new();

        public DbCommand GetCommand(string query)
        {
            var cmd = new TestCommand { CommandText = query };
            if (Transactional) cmd.Transaction = new TestTransaction(connection);
            return cmd;
        }
        public DbCommand GetCommand() => GetCommand("");
        public DbParameter AddParameter(DbCommand command, string parameterName, DbTypes.Types type)
        {
            var p = command.CreateParameter();
            p.ParameterName = parameterName;
            command.Parameters.Add(p);
            return p;
        }

        void Check(string sql)
        {
            Sql.Add(sql);
            if (sql.StartsWith("ROLLBACK TO SAVEPOINT "))
            {
                var name = sql["ROLLBACK TO SAVEPOINT ".Length..];
                Assert.Contains(name, savepoints);
                Aborted = false;
                return;
            }
            if (Aborted)
                throw Pg("25P02", "current transaction is aborted, commands ignored until end of transaction block");
            if (sql.StartsWith("SAVEPOINT "))
            {
                savepoints.Push(sql["SAVEPOINT ".Length..]);
                return;
            }
            if (sql.StartsWith("RELEASE SAVEPOINT "))
            {
                Assert.Equal(sql["RELEASE SAVEPOINT ".Length..], savepoints.Pop());
                return;
            }
        }

        Exception Fail(PostgresException ex)
        {
            if (Transactional) Aborted = true;
            return ex;
        }

        public Task<int> ExecuteNonQuery(DbCommand command)
        {
            var sql = command.CommandText.Trim();
            Check(sql);
            if (sql.StartsWith("CREATE TABLE IF NOT EXISTS organisation_location_nearby_place") && DenyNearbyCreate)
                throw Fail(Pg("42501", "permission denied for schema public"));
            if (sql.StartsWith("CREATE INDEX IF NOT EXISTS idx_org_loc_nearby_place_location") && DenyNearbyIndex)
                throw Fail(Pg("42501", "must be owner of table organisation_location_nearby_place"));
            if (FailLegacy != null && sql.Contains(FailLegacy))
                throw Fail(Pg("XX000", "legacy failure"));
            if (DenyLegacyOwnership && (sql.StartsWith("ALTER TABLE ", StringComparison.OrdinalIgnoreCase)
                || sql.StartsWith("CREATE INDEX ", StringComparison.OrdinalIgnoreCase)
                || sql.StartsWith("CREATE UNIQUE INDEX ", StringComparison.OrdinalIgnoreCase)
                || sql.StartsWith("DROP INDEX ", StringComparison.OrdinalIgnoreCase)))
                throw Fail(Pg("42501", "must be owner of table"));
            if (MissingTable && (sql.StartsWith("INSERT INTO organisation_location_nearby_place")
                || sql.StartsWith("UPDATE organisation_location_nearby_place")))
                throw Fail(Pg("42P01", Missing));
            return Task.FromResult(1);
        }

        public Task<DbDataReader> Execute(DbCommand command)
        {
            var sql = command.CommandText.Trim();
            Check(sql);
            var table = new DataTable();
            if (sql.Contains("FROM organisation_location_nearby_place"))
            {
                if (OtherReadError != null) throw Fail(OtherReadError);
                if (MissingTable) throw Fail(Pg("42P01", Missing));
                if (DenyNearbyRead) throw Fail(Pg("42501", "permission denied for table organisation_location_nearby_place"));
                table.Columns.Add("id", typeof(long));
            }
            else if (sql.Contains("SELECT 1 FROM organisationlocation"))
            {
                table.Columns.Add("exists", typeof(int));
                table.Rows.Add(1);
            }
            else if (sql.Contains("FROM organisation_hospitality_profile"))
            {
                foreach (var name in new[] {
                    "organisation_id", "organisation_type", "property_type", "booking_type", "minimum_hours",
                    "checkin_time", "checkout_time", "overnight_time_mode", "cancellation_policy", "payment_policy",
                    "packages", "food_menu", "nearby_places", "guest_services", "created_at", "updated_at" })
                    table.Columns.Add(name, typeof(object));
                table.Rows.Add(35L, "hospitality", "hotel", "overnight", 2, "14:00", "11:00", "fixed", "", "",
                    "[]", "[]",
                    "[null,{\"name\":\"Panruti Bus Stand\",\"distance\":2},{\"name\":\"Panruti Railway Station\",\"distance\":\"1 km\"}]",
                    "[]", DateTime.UtcNow, DateTime.UtcNow);
            }
            return Task.FromResult<DbDataReader>(table.CreateDataReader());
        }

        public Task Connect() => Task.CompletedTask;
        public Task Close() => Task.CompletedTask;
        public Task BeginTransaction() => Task.CompletedTask;
        public Task CommitTransaction() => Task.CompletedTask;
        public Task RollbackTransaction() => Task.CompletedTask;
        public void Dispose() { }
    }

    static IDbProvider Provider(Db db)
    {
        var p = new Mock<IDbProvider>();
        p.Setup(x => x.GetDb(It.IsAny<string?>())).ReturnsAsync(db);
        return p.Object;
    }

    static OrganisationNearbyPlaceService Service(Db db)
    {
        var (state, _) = TestContextFactory.CreateRequestState(new UsersContext { id = 1, userid = 1, organisationid = 35 });
        var provider = Provider(db);
        return new OrganisationNearbyPlaceService(provider, new TenantAccessService(provider, state), state);
    }

    [Fact]
    public async Task Failing_new_table_rolls_back_to_savepoint_logs_and_retries_only_after_delay()
    {
        var logs = new LogProvider();
        HospitalitySchemaBootstrap.ConfigureLogging(logs);
        var now = DateTimeOffset.UtcNow;
        HospitalitySchemaBootstrap.UtcNow = () => now;
        var db = new Db { Transactional = true, DenyNearbyCreate = true, MissingTable = true };

        await HospitalitySchemaBootstrap.EnsureSchemaTransaction(db);

        Assert.False(db.Aborted);
        Assert.Contains(db.Sql, s => s.StartsWith("ROLLBACK TO SAVEPOINT "));
        Assert.Contains(logs.Messages, m =>
            m.Contains("CREATE TABLE IF NOT EXISTS organisation_location_nearby_place")
            && m.Contains("42501") && m.Contains("permission denied for schema public"));

        var profile = await new OrganisationHospitalityContentService(Provider(db)).GetProfileTransaction(db, 35);
        Assert.Equal(new[] { "Panruti Bus Stand", "Panruti Railway Station" }, profile.nearby_places.Select(p => p.name));
        Assert.Equal("2", profile.nearby_places[0].distance);

        var count = db.Sql.Count;
        await HospitalitySchemaBootstrap.EnsureSchemaTransaction(db);
        Assert.Equal(count, db.Sql.Count);

        now += TimeSpan.FromMinutes(4);
        db.DenyNearbyCreate = false;
        db.MissingTable = false;
        await HospitalitySchemaBootstrap.EnsureSchemaTransaction(db);
        var retried = db.Sql.Skip(count).ToList();
        Assert.Contains(retried, s => s.StartsWith("CREATE TABLE IF NOT EXISTS organisation_location_nearby_place"));
        Assert.Contains(retried, s => s.StartsWith("CREATE INDEX IF NOT EXISTS idx_org_loc_nearby_place_location"));
        Assert.DoesNotContain(retried, s => s.Contains("organisation_hospitality_profile"));

        count = db.Sql.Count;
        await HospitalitySchemaBootstrap.EnsureSchemaTransaction(db);
        Assert.Equal(count, db.Sql.Count);
        Assert.False(HospitalitySchemaBootstrap.NearbyUnavailable);
    }

    [Fact]
    public async Task Failing_index_without_transaction_is_cached_and_does_not_throw()
    {
        var db = new Db { DenyNearbyIndex = true };
        await HospitalitySchemaBootstrap.EnsureSchemaTransaction(db);
        await HospitalitySchemaBootstrap.EnsureSchemaTransaction(db);

        Assert.Single(db.Sql, s => s.StartsWith("CREATE INDEX IF NOT EXISTS idx_org_loc_nearby_place_location"));
        Assert.DoesNotContain(db.Sql, s => s.StartsWith("SAVEPOINT "));
        Assert.Empty(await Service(db).SelectPublic(37, 35));
    }

    [Fact]
    public async Task Legacy_statement_failure_still_propagates_and_restores_transaction()
    {
        var db = new Db { Transactional = true, FailLegacy = "CREATE TABLE IF NOT EXISTS organisation_rooms" };
        var ex = await Assert.ThrowsAsync<PostgresException>(() => HospitalitySchemaBootstrap.EnsureSchemaTransaction(db));
        Assert.Equal("XX000", ex.SqlState);
        Assert.False(db.Aborted);
        Assert.DoesNotContain(db.Sql, s => s.StartsWith("CREATE TABLE IF NOT EXISTS organisation_location_nearby_place"));

        db.FailLegacy = null;
        await HospitalitySchemaBootstrap.EnsureSchemaTransaction(db);
        Assert.Contains(db.Sql, s => s.StartsWith("CREATE TABLE IF NOT EXISTS organisation_location_nearby_place"));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Missing_or_inaccessible_table_returns_empty_lists_and_legacy_fallbacks(bool transactional, bool denied)
    {
        var db = new Db { Transactional = transactional, MissingTable = !denied, DenyNearbyRead = denied };
        var service = Service(db);

        Assert.Empty(await service.SelectPublic(37, 35));
        Assert.Empty(await service.SelectForAdmin(new NearbyPlaceSelectReq { organisationlocationid = 37 }));
        Assert.False(db.Aborted);

        var profile = await new OrganisationHospitalityContentService(Provider(db)).GetProfileTransaction(db, 35);
        var fallback = await OrganisationNearbyPlaceService.GetBookingLegacyFallbackTransaction(db, profile, 35, 37);
        Assert.Equal(2, fallback.Count);

        var site = new Sitedetails { hospitality_profile = profile };
        var merge = typeof(OrganisationSiteService).GetMethod("MergeLocationNearbyPlacesTransaction",
            BindingFlags.NonPublic | BindingFlags.Static)!;
        await (Task)merge.Invoke(null, [db, site, 35L, 37L])!;
        Assert.Equal("Panruti Bus Stand", site.hospitality_profile!.nearby_places[0].name);
        Assert.False(db.Aborted);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public async Task Save_with_missing_table_returns_migration_instructions(long id)
    {
        var db = new Db { DenyNearbyCreate = true, MissingTable = true };
        var service = Service(db);
        var req = new NearbyPlaceSaveReq { id = id, organisationlocationid = 37, name = "Panruti Bus Stand" };

        var ex = await Assert.ThrowsAsync<NearbyPlacesUnavailableException>(() => service.Save(req));
        Assert.Contains("Database/migrations/create_organisation_location_nearby_place.sql", ex.Message);

        var controller = new OrganisationNearbyPlaceController(
            NullLogger<OrganisationNearbyPlaceController>.Instance, service);
        var result = await controller.Save(new ActionReq<NearbyPlaceSaveReq> { item = req });
        var response = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(503, response.StatusCode);
        var body = Assert.IsType<ActionRes<List<OrganisationLocationNearbyPlace>>>(response.Value);
        Assert.Contains("Database/migrations/create_organisation_location_nearby_place.sql", body.error);
    }

    [Fact]
    public async Task Unrelated_read_errors_are_not_hidden()
    {
        var db = new Db { Transactional = true, OtherReadError = Pg("42P01", "relation \"something_else\" does not exist") };
        await Assert.ThrowsAsync<PostgresException>(() =>
            OrganisationNearbyPlaceService.SelectTransaction(db, 35, 37, visibleOnly: true));
        Assert.False(db.Aborted);
    }

    [Fact]
    public void Odd_gallery_data_is_read_without_losing_valid_photos()
    {
        var room = new OrganisationRoom
        {
            gallery_photos_json = "[108,\"109\",null,true,[],{}, {\"url\":\"https://example.com/a.jpg\"}, {\"id\":110}, 0, \"\", \"109\"]",
            main_photo = "not-a-photo",
        };
        Assert.Equal(new[] { "108", "109", "https://example.com/a.jpg", "110", "109" }, room.gallery_photos);
        Assert.Equal("/api/Files/Get?id=108&w=400", RoomPhotoTemplate.FirstUrl(room, null));

        foreach (var json in new[] { "", "null", "{}", "true", "broken", "[]" })
        {
            room.gallery_photos_json = json;
            Assert.Empty(room.gallery_photos);
        }
        room.gallery_photos_json = "123";
        Assert.Equal(new[] { "123" }, room.gallery_photos);
    }

    [Fact]
    public void Photo_rendering_and_booking_mapping_handle_null_and_unusual_values()
    {
        Assert.Empty(RoomPhotoTemplate.Collect(null));
        Assert.Contains("No photo", RoomPhotoTemplate.Render(null, null));
        Assert.Contains("No photo", RoomPhotoTemplate.PrepareLoop(null, null, null, null));

        var room = new OrganisationRoom
        {
            room_number = "103",
            room_name = null!,
            main_photo = null!,
            gallery_photos = [null!, "", "0", "unknown.jpg", "javascript:alert(1)", "/uploads/room.jpg"],
        };
        var method = typeof(GuestHospitalityBookingService).GetMethod("ToPublicRoom", BindingFlags.NonPublic | BindingFlags.Static)!;
        var dto = Assert.IsType<PublicBookableRoom>(method.Invoke(null, [room]));
        Assert.Equal("unknown.jpg", room.gallery_photos[3]);
        Assert.Equal("/uploads/room.jpg", dto.main_photo);
        Assert.Equal("/uploads/room.jpg", dto.image_url);
        Assert.DoesNotContain(dto.gallery_photos, string.IsNullOrWhiteSpace);

        room.gallery_photos = null!;
        dto = Assert.IsType<PublicBookableRoom>(method.Invoke(null, [room]));
        Assert.Equal("", dto.main_photo);
        Assert.Equal("", dto.image_url);
        Assert.Empty(dto.gallery_photos);
        Assert.IsType<PublicBookableRoom>(method.Invoke(null, [null]));

        var site = new Sitedetails
        {
            organisationdetail = new Organisation { id = 35, name = "Napz" },
            locationdetail = new OrganisationLocation { id = 37, city = "Panruti", email = "", whatsapp_mobile = "" },
            hospitality_rooms = [room],
            hospitality_profile = new OrganisationHospitalityProfile
            {
                nearby_places = [null!, new HospitalityNearbyPlace { name = "Panruti Bus Stand" }],
            },
        };
        var org = new OrganisationDetail { organisationid = 35, organisationlocationid = 37, organisationname = "Napz" };
        var html = OrganisationSiteController.BindTemplate("<section>{{#rooms}}<article><h3>{{room.name}}</h3></article>{{/rooms}}</section>",
            site, org, "https://appointza.com", "https://appointza.com", [], []);
        Assert.Contains("No photo", html);
    }

    [Fact]
    public async Task Legacy_alter_and_index_ownership_errors_do_not_break_get_profile()
    {
        var db = new Db { Transactional = true, DenyLegacyOwnership = true };
        var profile = await new OrganisationHospitalityContentService(Provider(db)).GetProfileTransaction(db, 35);

        Assert.Equal(35, profile.organisation_id);
        Assert.False(db.Aborted);
    }
}
