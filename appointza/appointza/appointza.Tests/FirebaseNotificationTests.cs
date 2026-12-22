using System.Data;
using appointza.Authentication.Services;
using appointza.FirebaseNotification.Services;
using appointza.Models;
using appointza.Utils;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace appointza.Tests;

public class FirebaseNotificationTests
{
    private sealed class CapturingFirebaseAdminNotificationService : FirebaseAdminNotificationService
    {
        public List<(string Token, string Title, string Body, Dictionary<string, string>? Data)> Sent { get; } = new();
        public Func<string, (bool Success, string? ErrorMessage)>? OnSend { get; set; }

        public CapturingFirebaseAdminNotificationService(UsersService usersService, IConfiguration? config = null)
            : base(NullLogger<FirebaseAdminNotificationService>.Instance, usersService, config)
        {
        }

        public override Task<(bool Success, string? ErrorMessage)> SendNotificationAsync(
            string pushToken,
            string title,
            string body,
            Dictionary<string, string>? data = null)
        {
            Sent.Add((pushToken, title, body, data));
            if (OnSend != null)
            {
                return Task.FromResult(OnSend(pushToken));
            }
            return Task.FromResult<(bool, string?)>((true, null));
        }
    }

    private static UsersService CreateUsersService(FakeDb db)
    {
        var (state, _) = TestContextFactory.CreateRequestState(null);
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

    private static DataTable CreateUsersTable(params Users[] rows)
    {
        var table = new DataTable();
        table.Columns.Add("id", typeof(long));
        table.Columns.Add("name", typeof(string));
        table.Columns.Add("email", typeof(string));
        table.Columns.Add("mobile", typeof(string));
        table.Columns.Add("mobilecountrycode", typeof(string));
        table.Columns.Add("designation", typeof(string));
        table.Columns.Add("otp", typeof(string));
        table.Columns.Add("otpexpirationtime", typeof(DateTime));
        table.Columns.Add("organisationid", typeof(long));
        table.Columns.Add("locationid", typeof(long));
        table.Columns.Add("profileimage", typeof(long));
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
        table.Columns.Add("isverified", typeof(bool));
        table.Columns.Add("accountactive", typeof(bool));
        table.Columns.Add("push_token", typeof(string));
        table.Columns.Add("webpushnotification", typeof(string));
        table.Columns.Add("iospushnotification", typeof(string));
        table.Columns.Add("androidpushnotification", typeof(string));

        foreach (var u in rows)
        {
            table.Rows.Add(
                u.id,
                u.name ?? "",
                u.email ?? "",
                u.mobile ?? "",
                u.mobilecountrycode ?? "+91",
                u.designation ?? "",
                u.otp ?? "",
                u.otpexpirationtime == default ? DateTime.UtcNow : u.otpexpirationtime,
                u.organisationid,
                u.locationid,
                u.profileimage,
                u.version,
                u.createdby,
                u.createdon == default ? DateTime.UtcNow : u.createdon,
                u.modifiedby,
                u.modifiedon == default ? DateTime.UtcNow : u.modifiedon,
                u.attributes_json ?? "null",
                u.isactive,
                u.issuspended,
                u.parentid,
                u.isfactory,
                u.notes ?? "",
                u.isverified,
                u.accountactive,
                u.push_token ?? "",
                (object?)u.webpushnotification ?? DBNull.Value,
                (object?)u.iospushnotification ?? DBNull.Value,
                (object?)u.androidpushnotification ?? DBNull.Value);
        }

        return table;
    }

    [Fact]
    public void GetDistinctPushTokens_SkipsEmptyStrings_AndDeduplicates()
    {
        var user = new Users
        {
            androidpushnotification = "   ",
            iospushnotification = "ios-tok-1",
            webpushnotification = "web-tok-1",
            push_token = "web-tok-1"
        };

        var tokens = FirebaseAdminNotificationService.GetDistinctPushTokens(user);
        Assert.Equal(new[] { "ios-tok-1", "web-tok-1" }, tokens);
    }

    [Fact]
    public async Task SendAppointmentSuccessNotificationAsync_SendsToAllAvailablePlatforms_EvenWhenOneFails()
    {
        var db = new FakeDb();
        db.EnqueueQueryResult(CreateUsersTable(new Users
        {
            id = 42,
            isactive = true,
            androidpushnotification = "stale-android-token",
            webpushnotification = "active-web-token",
            push_token = "legacy-token"
        }));

        var usersService = CreateUsersService(db);
        var adminService = new CapturingFirebaseAdminNotificationService(usersService)
        {
            OnSend = token => token == "stale-android-token"
                ? (false, "Requested entity was not found.")
                : (true, null)
        };

        var facade = new FirebaseNotificationService(adminService, NullLogger<FirebaseNotificationService>.Instance);
        var ok = await facade.SendAppointmentSuccessNotificationAsync(42, "Tomorrow at 10:00");

        Assert.True(ok);
        Assert.Equal(3, adminService.Sent.Count);
        Assert.Equal(
            new[] { "stale-android-token", "active-web-token", "legacy-token" },
            adminService.Sent.Select(s => s.Token).ToArray());
    }

    [Fact]
    public async Task SendNotificationAsync_ReturnsClearError_WhenEmptyToken()
    {
        var db = new FakeDb();
        var usersService = CreateUsersService(db);
        var service = new FirebaseAdminNotificationService(
            NullLogger<FirebaseAdminNotificationService>.Instance,
            usersService,
            new ConfigurationBuilder().Build());

        var (success, error) = await service.SendNotificationAsync("   ", "Hi", "Body");
        Assert.False(success);
        Assert.Equal("Push token is empty", error);
    }
}
