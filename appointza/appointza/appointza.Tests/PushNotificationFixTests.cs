using System.Data;
using appointza.Authentication.Services;
using appointza.FirebaseNotification.Services;
using appointza.Models;
using appointza.Utils;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace appointza.Tests;

public class PushNotificationFixTests
{
    private static UsersService CreateUsersService(FakeDb db)
    {
        var (state, _) = TestContextFactory.CreateRequestState(new UsersContext { id = 1, userid = 1 });
        return new UsersService(
            TestContextFactory.CreateDbProvider(db).Object,
            new QueryBuilderProvider(),
            state,
            null!,
            Options.Create(new ApplicationEnvironment()),
            null!,
            null!,
            NullLogger<UsersService>.Instance,
            null!,
            new appointza.Services.StaffService(
                TestContextFactory.CreateDbProvider(db).Object,
                new QueryBuilderProvider(),
                state));
    }

    private static DataTable UsersTable(params Users[] rows)
    {
        var table = new DataTable();
        foreach (var c in new[] { "id", "organisationid", "locationid", "profileimage", "createdby", "modifiedby", "parentid" })
            table.Columns.Add(c, typeof(long));
        foreach (var c in new[] { "name", "email", "mobile", "mobilecountrycode", "designation", "otp", "attributes", "notes", "push_token" })
            table.Columns.Add(c, typeof(string));
        foreach (var c in new[] { "webpushnotification", "iospushnotification", "androidpushnotification" })
            table.Columns.Add(c, typeof(string));
        table.Columns.Add("version", typeof(int));
        foreach (var c in new[] { "otpexpirationtime", "createdon", "modifiedon" })
            table.Columns.Add(c, typeof(DateTime));
        foreach (var c in new[] { "isactive", "issuspended", "isfactory", "isverified", "accountactive" })
            table.Columns.Add(c, typeof(bool));

        foreach (var u in rows)
        {
            var row = table.NewRow();
            row["id"] = u.id;
            row["organisationid"] = u.organisationid;
            row["name"] = u.name ?? "";
            row["email"] = "";
            row["mobile"] = "";
            row["mobilecountrycode"] = "+91";
            row["designation"] = "";
            row["otp"] = "";
            row["attributes"] = "null";
            row["notes"] = "";
            row["push_token"] = u.push_token ?? "";
            row["webpushnotification"] = (object?)u.webpushnotification ?? DBNull.Value;
            row["iospushnotification"] = (object?)u.iospushnotification ?? DBNull.Value;
            row["androidpushnotification"] = (object?)u.androidpushnotification ?? DBNull.Value;
            row["version"] = 1;
            row["otpexpirationtime"] = DateTime.UtcNow;
            row["createdon"] = DateTime.UtcNow;
            row["modifiedon"] = DateTime.UtcNow;
            row["isactive"] = true;
            row["issuspended"] = u.issuspended;
            row["isfactory"] = false;
            row["isverified"] = true;
            row["accountactive"] = true;
            table.Rows.Add(row);
        }
        return table;
    }

    private static DataTable StaffTable(params (long id, long userid, bool suspended)[] rows)
    {
        var table = new DataTable();
        foreach (var c in new[] { "id", "userid", "organisationid", "image", "createdby", "modifiedby", "organisationlocationid" })
            table.Columns.Add(c, typeof(long));
        table.Columns.Add("roles", typeof(string));
        table.Columns.Add("attributes", typeof(string));
        table.Columns.Add("notes", typeof(string));
        table.Columns.Add("version", typeof(int));
        table.Columns.Add("createdon", typeof(DateTime));
        table.Columns.Add("modifiedon", typeof(DateTime));
        table.Columns.Add("isactive", typeof(bool));
        table.Columns.Add("issuspended", typeof(bool));
        table.Columns.Add("isfactory", typeof(bool));
        foreach (var s in rows)
        {
            var row = table.NewRow();
            row["id"] = s.id;
            row["userid"] = s.userid;
            row["organisationid"] = 16;
            row["roles"] = "null";
            row["attributes"] = "null";
            row["notes"] = "";
            row["version"] = 1;
            row["createdon"] = DateTime.UtcNow;
            row["modifiedon"] = DateTime.UtcNow;
            row["isactive"] = true;
            row["issuspended"] = s.suspended;
            row["isfactory"] = false;
            table.Rows.Add(row);
        }
        return table;
    }

    [Fact]
    public async Task UpdateTransaction_KeepsStoredPushTokens_WhenIncomingValuesAreEmpty()
    {
        var db = new FakeDb();
        var users = CreateUsersService(db);

        await users.UpdateTransaction(db, new Users { id = 42, name = "Owner", version = 1 });

        var cmd = Assert.Single(db.ExecutedCommands);
        var sql = cmd.CommandText;
        Assert.Contains("push_token = CASE WHEN COALESCE(@push_token, '') = '' THEN push_token ELSE @push_token END", sql);
        Assert.Contains("webpushnotification = COALESCE(NULLIF(@webpushnotification, ''), webpushnotification)", sql);
        Assert.Contains("iospushnotification = COALESCE(NULLIF(@iospushnotification, ''), iospushnotification)", sql);
        Assert.Contains("androidpushnotification = COALESCE(NULLIF(@androidpushnotification, ''), androidpushnotification)", sql);
        // Empty incoming values are sent as empty/NULL, which the SQL above turns into "keep existing".
        Assert.Equal("", cmd.Parameters["@push_token"].Value);
        Assert.Equal(DBNull.Value, cmd.Parameters["@webpushnotification"].Value);
    }

    [Fact]
    public async Task UpdateTransaction_StillWritesPushTokens_WhenIncomingValuesAreSet()
    {
        var db = new FakeDb();
        var users = CreateUsersService(db);

        await users.UpdateTransaction(db, new Users
        {
            id = 42,
            version = 1,
            push_token = "new-legacy",
            webpushnotification = "new-web",
        });

        var cmd = Assert.Single(db.ExecutedCommands);
        Assert.Equal("new-legacy", cmd.Parameters["@push_token"].Value);
        Assert.Equal("new-web", cmd.Parameters["@webpushnotification"].Value);
    }

    [Fact]
    public async Task SelectOrganisationPushRecipients_ReturnsOwnersAndActiveStaff_WithoutDuplicates()
    {
        var db = new FakeDb();
        // 1) owners with users.organisationid = 16
        db.EnqueueQueryResult(UsersTable(new Users { id = 5, organisationid = 16, name = "Owner" }));
        // 2) staff rows: active staff 7, suspended staff 8, and the owner linked again as staff 5
        db.EnqueueQueryResult(StaffTable((1, 7, false), (2, 8, true), (3, 5, false)));
        // 3) lookup of staff user 7
        db.EnqueueQueryResult(UsersTable(new Users { id = 7, name = "Staff" }));

        var users = CreateUsersService(db);
        var recipients = await users.SelectOrganisationPushRecipients(16);

        Assert.Equal(new long[] { 5, 7 }, recipients.Select(r => r.id).ToArray());
    }

    [Fact]
    public async Task SelectOrganisationPushRecipients_ReturnsEmpty_ForInvalidOrganisation()
    {
        var db = new FakeDb();
        var users = CreateUsersService(db);

        var recipients = await users.SelectOrganisationPushRecipients(0);

        Assert.Empty(recipients);
        Assert.Empty(db.ExecutedCommands);
    }

    private sealed class CapturingService : FirebaseAdminNotificationService
    {
        public List<string> Sent { get; } = new();
        public CapturingService(UsersService usersService)
            : base(NullLogger<FirebaseAdminNotificationService>.Instance, usersService)
        {
        }

        public override Task<(bool Success, string? ErrorMessage)> SendNotificationAsync(
            string pushToken, string title, string body, Dictionary<string, string>? data = null)
        {
            Sent.Add(pushToken);
            return Task.FromResult<(bool, string?)>((true, null));
        }
    }

    [Fact]
    public async Task SendToOrganisationAsync_SendsToOwnerAndStaffTokens_ButNotTheCustomer()
    {
        var db = new FakeDb();
        db.EnqueueQueryResult(UsersTable(new Users { id = 5, organisationid = 16, webpushnotification = "owner-web" }));
        db.EnqueueQueryResult(StaffTable((1, 7, false), (2, 9, false)));
        db.EnqueueQueryResult(UsersTable(new Users { id = 7, androidpushnotification = "staff-android" }));
        db.EnqueueQueryResult(UsersTable(new Users { id = 9, webpushnotification = "customer-who-is-staff" }));

        var service = new CapturingService(CreateUsersService(db));
        var (ok, _) = await service.SendToOrganisationAsync(16, "New booking", "Body", "new_booking_admin", null, excludeUserId: 9);

        Assert.True(ok);
        Assert.Equal(new[] { "owner-web", "staff-android" }, service.Sent.ToArray());
    }
}
