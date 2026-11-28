using System.Data;
using System.Net;
using appointza.Authentication.Controllers;
using appointza.Authentication.Services;
using appointza.Models;
using appointza.Utils;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace appointza.Tests;

public class UsersTests
{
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

    private static DataTable CreateStaffTable(params Staff[] rows)
    {
        var table = new DataTable();
        table.Columns.Add("id", typeof(long));
        table.Columns.Add("userid", typeof(long));
        table.Columns.Add("organisationid", typeof(long));
        table.Columns.Add("roles", typeof(string));
        table.Columns.Add("image", typeof(long));
        table.Columns.Add("version", typeof(int));
        table.Columns.Add("createdby", typeof(long));
        table.Columns.Add("createdon", typeof(DateTime));
        table.Columns.Add("modifiedby", typeof(long));
        table.Columns.Add("modifiedon", typeof(DateTime));
        table.Columns.Add("attributes", typeof(string));
        table.Columns.Add("isactive", typeof(bool));
        table.Columns.Add("issuspended", typeof(bool));
        table.Columns.Add("organisationlocationid", typeof(long));
        table.Columns.Add("isfactory", typeof(bool));
        table.Columns.Add("notes", typeof(string));

        foreach (var s in rows)
        {
            table.Rows.Add(
                s.id,
                s.userid,
                s.organisationid,
                s.roles_json ?? "null",
                s.image,
                s.version,
                s.createdby,
                s.createdon == default ? DateTime.UtcNow : s.createdon,
                s.modifiedby,
                s.modifiedon == default ? DateTime.UtcNow : s.modifiedon,
                s.attributes_json ?? "null",
                s.isactive,
                s.issuspended,
                s.organisationlocationid,
                s.isfactory,
                s.notes ?? "");
        }

        return table;
    }

    private static (UsersController Controller, UsersService Service, FakeDb Db) CreateUsersController(
        UsersContext? userContext)
    {
        var db = new FakeDb();
        var (state, httpContext) = TestContextFactory.CreateRequestState(userContext);
        httpContext.Connection.RemoteIpAddress = IPAddress.Loopback;

        var service = new UsersService(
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

        var controller = new UsersController(
            NullLogger<UsersController>.Instance,
            service,
            null!,
            state,
            new MemoryCache(new MemoryCacheOptions()))
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };

        return (controller, service, db);
    }

    [Fact]
    public void Users_AttributesJson_RoundTripsPermissions()
    {
        var user = new Users
        {
            attributes_json = """
            {
              "permission": {
                "editandviewDashboard": true,
                "editandviewAppointments": true,
                "editandviewStaffManagement": false
              }
            }
            """
        };

        Assert.NotNull(user.attributes?.permission);
        Assert.True(user.attributes.permission.editandviewDashboard);
        Assert.True(user.attributes.permission.editandviewAppointments);
        Assert.False(user.attributes.permission.editandviewStaffManagement);
    }

    [Fact]
    public async Task UsersService_Insert_PreventsSuperAdminEscalationAndSetsInitialState()
    {
        var db = new FakeDb();
        var idResult = new DataTable();
        idResult.Columns.Add("id", typeof(long));
        idResult.Rows.Add(501L);
        db.EnqueueQueryResult(idResult);

        var (state, _) = TestContextFactory.CreateRequestState(new UsersContext { userid = 12, id = 12 });
        var service = new UsersService(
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

        var inserted = await service.Insert(new Users
        {
            name = "Priya",
            mobile = "9876543210",
            isfactory = true,
            isverified = true,
            accountactive = true,
            organisationid = 26,
        });

        Assert.Equal(501L, inserted.id);
        Assert.True(inserted.isactive);
        Assert.False(inserted.isfactory);
        Assert.False(inserted.isverified);
        Assert.False(inserted.accountactive);
        Assert.Equal(1, inserted.version);
        Assert.Equal(12L, inserted.createdby);
    }

    [Fact]
    public async Task UsersService_LookupForStaffInvite_RespectsPrivacyAcrossOrgBoundaries()
    {
        var (_, service, db) = CreateUsersController(new UsersContext { userid = 1, organisationid = 16 });

        // 1. Validation: short or blank phone
        var shortRes = await service.LookupForStaffInvite("12345", 16);
        Assert.False(shortRes.exists);
        Assert.False(shortRes.can_invite);

        // 2. Not found (exact + tail fallback both return empty)
        db.EnqueueQueryResult(CreateUsersTable());
        db.EnqueueQueryResult(CreateUsersTable());
        var missingRes = await service.LookupForStaffInvite("+91 90000 00001", 16);
        Assert.False(missingRes.exists);
        Assert.False(missingRes.can_invite);

        // 3. Belongs to another organisation -> blocked, masked name, no email
        db.EnqueueQueryResult(CreateUsersTable(new Users
        {
            id = 88,
            name = "Arun Kumar",
            email = "arun@otherorg.com",
            mobile = "9000000002",
            organisationid = 99,
            isactive = true,
        }));
        var otherOrgRes = await service.LookupForStaffInvite("9000000002", 16);
        Assert.True(otherOrgRes.exists);
        Assert.True(otherOrgRes.belongs_to_other_organisation);
        Assert.False(otherOrgRes.can_invite);
        Assert.Equal(0, otherOrgRes.userid);
        Assert.Equal("A*** K***", otherOrgRes.display_name);
        Assert.Equal("a***@otherorg.com", otherOrgRes.email);

        // 4. Customer with no org (organisationid = 0) -> inviteable, masked name & email
        db.EnqueueQueryResult(CreateUsersTable(new Users
        {
            id = 44,
            name = "Maya Nair",
            email = "maya@personal.com",
            mobile = "9000000003",
            organisationid = 0,
            isactive = true,
        }));
        var customerRes = await service.LookupForStaffInvite("9000000003", 16);
        Assert.True(customerRes.exists);
        Assert.False(customerRes.belongs_to_other_organisation);
        Assert.True(customerRes.can_invite);
        Assert.Equal(44L, customerRes.userid);
        Assert.Equal("M*** N***", customerRes.display_name);
        Assert.Equal("m***@personal.com", customerRes.email);

        // 5a. Same organisationid (e.g. owner/customer) but NOT an active staff member -> masked
        db.EnqueueQueryResult(CreateUsersTable(new Users
        {
            id = 54,
            name = "Aravindan K",
            email = "owner@ourorg.com",
            mobile = "8270612215",
            organisationid = 16,
            isactive = true,
        }));
        db.EnqueueQueryResult(CreateStaffTable());
        var nonStaffSameOrgRes = await service.LookupForStaffInvite("8270612215", 16);
        Assert.True(nonStaffSameOrgRes.exists);
        Assert.True(nonStaffSameOrgRes.can_invite);
        Assert.Equal(54L, nonStaffSameOrgRes.userid);
        Assert.Equal("A*** K***", nonStaffSameOrgRes.display_name);
        Assert.Equal("o***@ourorg.com", nonStaffSameOrgRes.email);

        // 5b. Active staff member of the same organisation -> full identity revealed
        db.EnqueueQueryResult(CreateUsersTable(new Users
        {
            id = 55,
            name = "Ravi Verma",
            email = "ravi@ourorg.com",
            mobile = "9000000004",
            organisationid = 16,
            isactive = true,
        }));
        db.EnqueueQueryResult(CreateStaffTable(new Staff
        {
            id = 12,
            userid = 55,
            organisationid = 16,
            isactive = true,
            issuspended = false,
        }));
        var sameOrgRes = await service.LookupForStaffInvite("9000000004", 16);
        Assert.True(sameOrgRes.exists);
        Assert.True(sameOrgRes.can_invite);
        Assert.Equal(55L, sameOrgRes.userid);
        Assert.Equal("Ravi Verma", sameOrgRes.display_name);
        Assert.Equal("ravi@ourorg.com", sameOrgRes.email);
    }

    [Fact]
    public async Task UsersController_Select_RejectsUnauthenticatedAndCrossOrgQueries()
    {
        var (unauthCtrl, _, _) = CreateUsersController(null);
        var unauthResult = await unauthCtrl.Select(new ActionReq<UsersSelectReq> { item = new UsersSelectReq() });
        Assert.IsType<UnauthorizedObjectResult>(unauthResult.Result);

        // Normal user (organisationid == 0) cannot search directory by mobile/email.
        var (userCtrl, _, _) = CreateUsersController(new UsersContext { userid = 10, organisationid = 0 });
        var mobileLookup = await userCtrl.Select(new ActionReq<UsersSelectReq>
        {
            item = new UsersSelectReq { mobile = "9876543210" }
        });
        Assert.IsType<BadRequestObjectResult>(mobileLookup.Result);

        // Org user cannot request another organisation's users.
        var (orgCtrl, _, _) = CreateUsersController(new UsersContext { userid = 10, organisationid = 16 });
        var crossOrg = await orgCtrl.Select(new ActionReq<UsersSelectReq>
        {
            item = new UsersSelectReq { organisationid = 99 }
        });
        var forbidden = Assert.IsType<ObjectResult>(crossOrg.Result);
        Assert.Equal(StatusCodes.Status403Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task UsersController_Select_ScopesMobileLookupAndEmptyQueriesToCaller()
    {
        var (orgCtrl, _, db) = CreateUsersController(new UsersContext { userid = 10, organisationid = 16 });

        // Spoofed organisationid on mobile lookup gets overwritten to caller's org (16).
        db.EnqueueQueryResult(CreateUsersTable(new Users { id = 11, name = "Staff", organisationid = 16, isactive = true }));
        var req = new ActionReq<UsersSelectReq>
        {
            item = new UsersSelectReq { mobile = "9999999999", organisationid = 99 }
        };
        var okMobile = await orgCtrl.Select(req);
        Assert.IsType<OkObjectResult>(okMobile.Result);
        Assert.Equal(16L, req.item.organisationid);

        // Empty select defaults to caller's own userid (prevents table dump).
        db.EnqueueQueryResult(CreateUsersTable(new Users { id = 10, name = "Self", organisationid = 16, isactive = true }));
        var emptyReq = new ActionReq<UsersSelectReq> { item = new UsersSelectReq() };
        var okSelf = await orgCtrl.Select(emptyReq);
        Assert.IsType<OkObjectResult>(okSelf.Result);
        Assert.Equal(10L, emptyReq.item.id);

        // Querying another user id filters out rows belonging to other orgs.
        db.EnqueueQueryResult(CreateUsersTable(new Users { id = 77, name = "Other", organisationid = 99, isactive = true }));
        var okCrossId = await orgCtrl.Select(new ActionReq<UsersSelectReq>
        {
            item = new UsersSelectReq { id = 77 }
        });
        var okRes = Assert.IsType<OkObjectResult>(okCrossId.Result);
        var payload = Assert.IsType<ActionRes<List<Users>>>(okRes.Value);
        Assert.Empty(payload.item);
    }

    [Fact]
    public async Task UsersController_LookupForStaffInvite_EnforcesAdminPermissionAndValidation()
    {
        // No org context -> 401
        var (customerCtrl, _, _) = CreateUsersController(new UsersContext { userid = 10, organisationid = 0 });
        var unauth = await customerCtrl.LookupForStaffInvite(new ActionReq<StaffInviteLookupReq>
        {
            item = new StaffInviteLookupReq { mobile = "9000000001" }
        });
        Assert.IsType<UnauthorizedObjectResult>(unauth.Result);

        // Unprivileged staff member -> 403
        var (staffCtrl, _, staffDb) = CreateUsersController(new UsersContext { userid = 6, organisationid = 16 });
        staffDb.EnqueueQueryResult(CreateUsersTable(new Users
        {
            id = 6,
            organisationid = 16,
            parentid = 5,
            isactive = true,
            issuspended = false,
            attributes = new Users.AttributesData
            {
                permission = new UsersPermissionData { editandviewStaffManagement = false }
            }
        }));
        var forbiddenRes = await staffCtrl.LookupForStaffInvite(new ActionReq<StaffInviteLookupReq>
        {
            item = new StaffInviteLookupReq { mobile = "9000000001" }
        });
        var obj = Assert.IsType<ObjectResult>(forbiddenRes.Result);
        Assert.Equal(StatusCodes.Status403Forbidden, obj.StatusCode);

        // Org owner with blank mobile -> 400
        var (ownerCtrl, _, ownerDb) = CreateUsersController(new UsersContext { userid = 5, organisationid = 16 });
        ownerDb.EnqueueQueryResult(CreateUsersTable(new Users
        {
            id = 5,
            organisationid = 16,
            parentid = 0,
            isactive = true,
            issuspended = false,
        }));
        var badReq = await ownerCtrl.LookupForStaffInvite(new ActionReq<StaffInviteLookupReq>
        {
            item = new StaffInviteLookupReq { mobile = "   " }
        });
        Assert.IsType<BadRequestObjectResult>(badReq.Result);
    }

    [Fact]
    public async Task UsersController_UpdatePushToken_AndUserEndpoints_ValidateRequests()
    {
        var (unauthCtrl, _, _) = CreateUsersController(null);

        var badUserId = await unauthCtrl.UpdatePushToken(new UpdatePushTokenRequest { UserId = 0, PushToken = "tok" });
        Assert.IsType<BadRequestObjectResult>(badUserId.Result);

        var badToken = await unauthCtrl.UpdatePushToken(new UpdatePushTokenRequest { UserId = 5, PushToken = "  " });
        Assert.IsType<BadRequestObjectResult>(badToken.Result);

        Assert.IsType<UnauthorizedObjectResult>((await unauthCtrl.MyEventBookings()).Result);
        Assert.IsType<UnauthorizedObjectResult>((await unauthCtrl.GetUserDetailsWithOrganisation()).Result);
    }
}
