using System.Data;
using appointza.Controllers;
using appointza.Models;
using appointza.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace appointza.Tests;

public class SupportTicketTests
{
    private static DataTable CreateTicketTable(bool includeJoins = false, params SupportTicket[] rows)
    {
        var table = new DataTable();
        table.Columns.Add("id", typeof(long));
        table.Columns.Add("organisation_id", typeof(long));
        table.Columns.Add("user_id", typeof(long));
        table.Columns.Add("conversation_id", typeof(object));
        table.Columns.Add("module", typeof(string));
        table.Columns.Add("what_tried", typeof(string));
        table.Columns.Add("details", typeof(string));
        table.Columns.Add("screen_id", typeof(string));
        table.Columns.Add("current_url", typeof(string));
        table.Columns.Add("status", typeof(string));
        table.Columns.Add("resolved_at", typeof(object));
        table.Columns.Add("resolved_by", typeof(object));
        table.Columns.Add("resolver_notes", typeof(string));
        table.Columns.Add("created_at", typeof(DateTime));
        table.Columns.Add("updated_at", typeof(DateTime));

        if (includeJoins)
        {
            table.Columns.Add("organisation_name", typeof(string));
            table.Columns.Add("user_name", typeof(string));
            table.Columns.Add("user_email", typeof(string));
            table.Columns.Add("user_mobile", typeof(string));
        }

        foreach (var t in rows)
        {
            var values = new List<object>
            {
                t.id,
                t.organisation_id,
                t.user_id,
                t.conversation_id.HasValue ? t.conversation_id.Value : DBNull.Value,
                t.module ?? "",
                t.what_tried ?? "",
                t.details ?? "",
                t.screen_id ?? "",
                t.current_url ?? "",
                t.status ?? "open",
                t.resolved_at.HasValue ? t.resolved_at.Value : DBNull.Value,
                t.resolved_by.HasValue ? t.resolved_by.Value : DBNull.Value,
                t.resolver_notes ?? "",
                t.created_at == default ? DateTime.UtcNow : t.created_at,
                t.updated_at == default ? DateTime.UtcNow : t.updated_at,
            };
            if (includeJoins)
            {
                values.Add(t.organisation_name ?? "");
                values.Add(t.user_name ?? "");
                values.Add(t.user_email ?? "");
                values.Add(t.user_mobile ?? "");
            }
            table.Rows.Add(values.ToArray());
        }

        return table;
    }

    [Fact]
    public async Task SupportTicketService_Create_ValidatesInputsAndStoresTicket()
    {
        var db = new FakeDb();
        var service = new SupportTicketService(TestContextFactory.CreateDbProvider(db).Object);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.Create(new SupportTicketCreateReq { module = "", what_tried = "Book room" }, 26, 5));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.Create(new SupportTicketCreateReq { module = "Rooms", what_tried = "   " }, 26, 5));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.Create(new SupportTicketCreateReq { module = "Rooms", what_tried = "Book room" }, 0, 5));

        var idTable = new DataTable();
        idTable.Columns.Add("id", typeof(long));
        idTable.Rows.Add(42L);
        db.EnqueueQueryResult(idTable);

        var convId = Guid.NewGuid();
        var created = await service.Create(
            new SupportTicketCreateReq
            {
                module = " Bookings / Appointments ",
                what_tried = " Reschedule visit ",
                details = " Save button failed ",
                screen_id = "appointments",
                current_url = "/organization/appointments",
                conversation_id = convId.ToString(),
            },
            organisationId: 26,
            userId: 5);

        Assert.Equal(42L, created.id);
        Assert.Equal(26L, created.organisation_id);
        Assert.Equal(5L, created.user_id);
        Assert.Equal(convId, created.conversation_id);
        Assert.Equal("Bookings / Appointments", created.module);
        Assert.Equal("Reschedule visit", created.what_tried);
        Assert.Equal("Save button failed", created.details);
        Assert.Equal("open", created.status);
        Assert.Contains(db.ExecutedCommands, c => c.CommandText.Contains("CREATE TABLE IF NOT EXISTS support_tickets"));
    }

    [Fact]
    public async Task SupportTicketService_ListForSuperAdmin_AppliesPagingAndJoins()
    {
        var db = new FakeDb();
        var countTable = new DataTable();
        countTable.Columns.Add("total", typeof(long));
        countTable.Rows.Add(1L);
        db.EnqueueQueryResult(countTable);

        db.EnqueueQueryResult(CreateTicketTable(
            includeJoins: true,
            new SupportTicket
            {
                id = 7,
                organisation_id = 26,
                user_id = 5,
                module = "CRM / WhatsApp",
                what_tried = "Connect WhatsApp inbox",
                details = "Webhook failed",
                status = "open",
                organisation_name = "Aura Salon",
                user_name = "Priya",
                user_email = "priya@aura.com",
            }));

        var service = new SupportTicketService(TestContextFactory.CreateDbProvider(db).Object);
        var res = await service.ListForSuperAdmin(new SupportTicketSelectReq
        {
            status = "open",
            search = "aura",
            page = 0,
            page_size = 500,
        });

        Assert.Equal(1, res.page);
        Assert.Equal(100, res.page_size);
        Assert.Equal(1L, res.total);
        var ticket = Assert.Single(res.items);
        Assert.Equal("Aura Salon", ticket.organisation_name);
        Assert.Equal("Priya", ticket.user_name);
        Assert.Equal("CRM / WhatsApp", ticket.module);
    }

    [Fact]
    public async Task SupportTicketService_Resolve_MarksResolvedAndHandlesNotFound()
    {
        var db = new FakeDb();
        var service = new SupportTicketService(TestContextFactory.CreateDbProvider(db).Object);

        await Assert.ThrowsAsync<ArgumentException>(() => service.Resolve(0, 1, "fixed"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.Resolve(7, 0, "fixed"));

        db.EnqueueQueryResult(CreateTicketTable(
            includeJoins: false,
            new SupportTicket
            {
                id = 7,
                organisation_id = 26,
                user_id = 5,
                module = "Staff",
                what_tried = "Invite staff",
                status = "resolved",
                resolved_by = 1,
                resolved_at = DateTime.UtcNow,
                resolver_notes = "Verified permissions",
            }));

        var resolved = await service.Resolve(7, 1, " Verified permissions ");
        Assert.NotNull(resolved);
        Assert.Equal("resolved", resolved!.status);
        Assert.Equal(1L, resolved.resolved_by);
        Assert.Equal("Verified permissions", resolved.resolver_notes);

        // Missing ticket returns null
        db.EnqueueQueryResult(CreateTicketTable());
        var missing = await service.Resolve(999, 1, "none");
        Assert.Null(missing);
    }

    [Fact]
    public async Task SupportTicketController_Create_EnforcesAuthAndReturnsCreatedTicket()
    {
        var db = new FakeDb();
        var service = new SupportTicketService(TestContextFactory.CreateDbProvider(db).Object);

        var (unauthState, _) = TestContextFactory.CreateRequestState(null);
        var unauthCtrl = new SupportTicketController(service, unauthState, NullLogger<SupportTicketController>.Instance);
        Assert.IsType<UnauthorizedObjectResult>((await unauthCtrl.Create(new ActionReq<SupportTicketCreateReq>())).Result);

        var (noOrgState, _) = TestContextFactory.CreateRequestState(new UsersContext { userid = 5, organisationid = 0 });
        var noOrgCtrl = new SupportTicketController(service, noOrgState, NullLogger<SupportTicketController>.Instance);
        var forbidden = Assert.IsType<ObjectResult>((await noOrgCtrl.Create(new ActionReq<SupportTicketCreateReq>
        {
            item = new SupportTicketCreateReq { module = "Staff", what_tried = "Add user" }
        })).Result);
        Assert.Equal(StatusCodes.Status403Forbidden, forbidden.StatusCode);

        var (orgState, _) = TestContextFactory.CreateRequestState(new UsersContext { userid = 5, organisationid = 26 });
        var orgCtrl = new SupportTicketController(service, orgState, NullLogger<SupportTicketController>.Instance);

        Assert.IsType<BadRequestObjectResult>((await orgCtrl.Create(new ActionReq<SupportTicketCreateReq>
        {
            item = new SupportTicketCreateReq { module = "", what_tried = "" }
        })).Result);

        var idTable = new DataTable();
        idTable.Columns.Add("id", typeof(long));
        idTable.Rows.Add(15L);
        db.EnqueueQueryResult(idTable);

        var ok = Assert.IsType<OkObjectResult>((await orgCtrl.Create(new ActionReq<SupportTicketCreateReq>
        {
            item = new SupportTicketCreateReq { module = "Reports", what_tried = "Export CSV" }
        })).Result);
        var payload = Assert.IsType<ActionRes<SupportTicket>>(ok.Value);
        Assert.Equal(15L, payload.item.id);
        Assert.Equal("open", payload.item.status);
    }

    [Fact]
    public async Task SuperAdminController_SupportTicketEndpoints_ListAndResolve()
    {
        var db = new FakeDb();
        var service = new SupportTicketService(TestContextFactory.CreateDbProvider(db).Object);
        var controller = new SuperAdminController(
            NullLogger<SuperAdminController>.Instance,
            null!,
            null!,
            null!,
            null!,
            service)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        // Resolve without superadmin user context -> 401
        Assert.IsType<UnauthorizedObjectResult>((await controller.ResolveSupportTicket(new ActionReq<SupportTicketResolveReq>
        {
            item = new SupportTicketResolveReq { id = 7 }
        })).Result);

        controller.HttpContext.Items["usercontext"] = new UsersContext { userid = 1, issuperadmin = true };

        // Resolve with invalid id -> 400
        Assert.IsType<BadRequestObjectResult>((await controller.ResolveSupportTicket(new ActionReq<SupportTicketResolveReq>
        {
            item = new SupportTicketResolveReq { id = 0 }
        })).Result);

        // Resolve missing ticket -> 404
        db.EnqueueQueryResult(CreateTicketTable());
        Assert.IsType<NotFoundObjectResult>((await controller.ResolveSupportTicket(new ActionReq<SupportTicketResolveReq>
        {
            item = new SupportTicketResolveReq { id = 999 }
        })).Result);

        // Resolve existing ticket -> 200
        db.EnqueueQueryResult(CreateTicketTable(
            includeJoins: false,
            new SupportTicket { id = 7, organisation_id = 26, user_id = 5, status = "resolved", resolved_by = 1 }));
        var okResolve = Assert.IsType<OkObjectResult>((await controller.ResolveSupportTicket(new ActionReq<SupportTicketResolveReq>
        {
            item = new SupportTicketResolveReq { id = 7, resolver_notes = "Fixed" }
        })).Result);
        var resolvedRes = Assert.IsType<ActionRes<SupportTicket>>(okResolve.Value);
        Assert.Equal("resolved", resolvedRes.item.status);
    }
}
