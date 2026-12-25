using appointza.Models;
using appointza.Utils;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;

namespace appointza.Tests;

public class SecurityHardeningTests
{
    [Fact]
    public void Base_schema_indexes_appoinment_by_organisationid()
    {
        var path = FindRepoFile("Database/create_all_tables.sql");
        var sql = File.ReadAllText(path);
        Assert.Contains("idx_appoinment_organisationid ON appoinment(organisationid)", sql);
        Assert.DoesNotContain("appoinment(organizationid)", sql);
    }

    [Fact]
    public void Customer_cannot_operate_an_organisation_whatsapp_setup()
    {
        var customer = new CallerScope(userId: 9, organisationId: 0);
        Assert.False(customer.IsOrgOperator);
        Assert.Throws<UnauthorizedAccessException>(() => customer.RequireOrgOperator());
    }

    [Fact]
    public void Customer_appointment_read_is_forced_to_self()
    {
        var scope = new CallerScope(userId: 9, organisationId: 0);
        var req = new AppoinmentSelectReq { userid = 44, organisationid = 3 };

        scope.ApplyAppointmentRead(req);

        Assert.Equal(9, req.userid);
    }

    [Fact]
    public void Operator_appointment_read_stays_inside_their_organisation()
    {
        var scope = new CallerScope(userId: 2, organisationId: 35);
        var req = new AppoinmentSelectReq { organisationid = 99, userid = 7 };

        scope.ApplyAppointmentRead(req);

        Assert.Equal(35, req.organisationid);
    }

    [Fact]
    public void Operator_cannot_read_another_organisations_rows()
    {
        var scope = new CallerScope(userId: 2, organisationId: 35);
        Assert.Throws<UnauthorizedAccessException>(() => scope.RequireAppointmentAccess(8, 99));
    }

    [Fact]
    public void Customer_can_read_only_their_booking()
    {
        var scope = new CallerScope(userId: 9, organisationId: 0);
        scope.RequireAppointmentAccess(9, 35);
        Assert.Throws<UnauthorizedAccessException>(() => scope.RequireAppointmentAccess(10, 35));
    }

    [Fact]
    public void Customer_booking_user_is_forced_to_self()
    {
        var scope = new CallerScope(userId: 9, organisationId: 0);
        Assert.Equal(9, scope.BookingUserId(requestedUserId: 44, organisationId: 35));
    }

    [Fact]
    public void Capacity_blocks_when_overlapping_bookings_fill_the_counter()
    {
        var existing = new[]
        {
            (From: TimeSpan.FromHours(10), To: TimeSpan.FromHours(11), Occupies: true),
            (From: TimeSpan.FromHours(10), To: TimeSpan.FromHours(11), Occupies: true),
        };

        var overlaps = BookingCapacity.CountOverlaps(existing, TimeSpan.FromHours(10), TimeSpan.FromHours(11));
        Assert.Equal(2, overlaps);
        Assert.True(BookingCapacity.Exceeds(overlaps, counter: 2));
        Assert.False(BookingCapacity.Exceeds(1, counter: 2));
    }

    [Fact]
    public void Cancelled_rows_do_not_consume_capacity()
    {
        var existing = new[]
        {
            (From: TimeSpan.FromHours(10), To: TimeSpan.FromHours(11), Occupies: false),
        };
        Assert.Equal(0, BookingCapacity.CountOverlaps(existing, TimeSpan.FromHours(10), TimeSpan.FromHours(11)));
    }

    [Fact]
    public void Past_slot_uses_india_time_not_utc_date()
    {
        var utcNow = new DateTime(2026, 12, 12, 18, 45, 0, DateTimeKind.Utc);
        Assert.Equal(new DateTime(2026, 12, 13), IndiaClock.Today(utcNow));
        Assert.True(IndiaClock.IsPastSlot(new DateTime(2026, 12, 12), TimeSpan.FromHours(9), utcNow));
        Assert.False(IndiaClock.IsPastSlot(new DateTime(2026, 12, 13), TimeSpan.FromHours(9), utcNow));
    }

    [Fact]
    public void Utc_midnight_keeps_the_calendar_day_the_ui_sent()
    {
        var sent = new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateTime(2026, 12, 12), IndiaClock.CalendarDate(sent));
    }

    [Fact]
    public void Payment_is_rejected_unless_captured_amount_and_order_match_the_appointment()
    {
        var ok = SampleFacts();
        Assert.Null(RazorpayCaptureRules.RejectReason(ok));

        var notCaptured = SampleFacts();
        notCaptured = With(notCaptured, status: "authorized");
        Assert.Contains("captured", RazorpayCaptureRules.RejectReason(notCaptured), StringComparison.OrdinalIgnoreCase);

        var wrongAmount = SampleFacts();
        wrongAmount = With(wrongAmount, paymentPaise: 100);
        Assert.Contains("amount", RazorpayCaptureRules.RejectReason(wrongAmount), StringComparison.OrdinalIgnoreCase);

        var otherCustomer = SampleFacts();
        otherCustomer = With(otherCustomer, checkoutUser: 99);
        Assert.Contains("appointment", RazorpayCaptureRules.RejectReason(otherCustomer), StringComparison.OrdinalIgnoreCase);

        var reused = SampleFacts();
        reused = With(reused, checkoutAppointment: 50);
        Assert.Contains("different appointment", RazorpayCaptureRules.RejectReason(reused), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Otp_is_six_digits_single_window_and_locks_after_five_failures()
    {
        var code = OtpGuard.CreateCode();
        Assert.Equal(6, code.Length);
        Assert.True(code.All(char.IsDigit));

        var cache = new MemoryCache(new MemoryCacheOptions());
        var now = DateTime.UtcNow;
        for (var i = 0; i < OtpGuard.MaxSendsPerWindow; i++)
        {
            Assert.True(OtpGuard.TryBeginSend(cache, "9000000001", "127.0.0.1", now));
        }
        Assert.False(OtpGuard.TryBeginSend(cache, "9000000001", "10.0.0.2", now));

        var verifyCache = new MemoryCache(new MemoryCacheOptions());
        for (var i = 0; i < OtpGuard.MaxFailedAttempts - 1; i++)
        {
            Assert.False(OtpGuard.RegisterFailure(verifyCache, "9000000002", now));
        }
        Assert.True(OtpGuard.RegisterFailure(verifyCache, "9000000002", now));
        Assert.True(OtpGuard.IsLocked(verifyCache, "9000000002"));
        OtpGuard.Clear(verifyCache, "9000000002");
        Assert.False(OtpGuard.IsLocked(verifyCache, "9000000002"));
    }

    [Fact]
    public void Demo_b2b_clients_are_rejected_and_configured_clients_are_accepted()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ApplicationSettings:B2BAuth:Clients:campusza:ClientId"] = "campusza-client",
            ["ApplicationSettings:B2BAuth:Clients:campusza:ClientSecret"] = "a-real-secret-value",
            ["ApplicationSettings:B2BAuth:Clients:legacy:ClientId"] = "appointza-client",
            ["ApplicationSettings:B2BAuth:Clients:legacy:ClientSecret"] = "appointza-secret",
        }).Build();

        Assert.False(B2BClientAuthenticator.Validate(config, "appointza-client", "appointza-secret"));
        Assert.True(B2BClientAuthenticator.Validate(config, "campusza-client", "a-real-secret-value"));
        Assert.False(B2BClientAuthenticator.Validate(config, "campusza-client", "wrong"));
    }

    [Fact]
    public void Spa_allows_turf_and_booking_and_rejects_unknown_paths()
    {
        Assert.True(PublicSpaPaths.IsAllowed("/turf"));
        Assert.True(PublicSpaPaths.IsAllowed("/book-appointment/35/37"));
        Assert.True(PublicSpaPaths.IsAllowed("/delete-account"));
        Assert.True(PublicSpaPaths.IsAllowed("/organization/dashboard"));
        Assert.False(PublicSpaPaths.IsAllowed("/this-is-not-real"));
        Assert.False(PublicSpaPaths.IsAllowed("/campusza/staff"));

        Assert.True(MarketingSpaRouting.IsKnownSpaPath("/turf"));
        Assert.True(MarketingSpaRouting.IsKnownSpaPath("/book-appointment/35/37"));
        Assert.True(MarketingSpaRouting.IsKnownSpaPath("/delete-account"));
        Assert.False(MarketingSpaRouting.IsKnownSpaPath("/this-is-not-real"));
        Assert.False(MarketingSpaRouting.IsKnownSpaPath("/campusza/staff"));
    }

    [Fact]
    public void Enquiry_reads_stay_inside_the_caller_organisation()
    {
        var scope = new CallerScope(userId: 2, organisationId: 35);
        var req = new EnquirySelectReq { organisation_id = 99, id = 7 };

        scope.ApplyEnquiryRead(req);

        Assert.Equal(35, req.organisation_id);
        Assert.Throws<UnauthorizedAccessException>(() => scope.RequireEnquiryAccess(99));
        scope.RequireEnquiryAccess(35);
    }

    [Fact]
    public void Customer_cannot_read_crm_leads()
    {
        var scope = new CallerScope(userId: 9, organisationId: 0);
        Assert.Throws<UnauthorizedAccessException>(() => scope.ApplyEnquiryRead(new EnquirySelectReq { organisation_id = 35 }));
    }

    [Fact]
    public void Enquiry_and_file_controllers_require_auth_except_public_entry_points()
    {
        Assert.NotNull(typeof(appointza.Controllers.EnquiryController).GetCustomAttributes(typeof(appointza.Authentication.Utils.AuthenticateAttribute), true).FirstOrDefault());
        Assert.NotNull(typeof(appointza.Controllers.FilesController).GetCustomAttributes(typeof(appointza.Authentication.Utils.AuthenticateAttribute), true).FirstOrDefault());

        Assert.NotNull(typeof(appointza.Controllers.EnquiryController).GetMethod("Select")!.GetCustomAttributes(typeof(appointza.Authentication.Utils.AuthenticateAttribute), true).FirstOrDefault()
            ?? typeof(appointza.Controllers.EnquiryController).GetCustomAttributes(typeof(appointza.Authentication.Utils.AuthenticateAttribute), true).FirstOrDefault());
        Assert.Empty(typeof(appointza.Controllers.EnquiryController).GetMethod("Select")!.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), true));
        Assert.Empty(typeof(appointza.Controllers.EnquiryController).GetMethod("Update")!.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), true));
        Assert.Empty(typeof(appointza.Controllers.EnquiryController).GetMethod("Delete")!.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), true));
        Assert.Empty(typeof(appointza.Controllers.EnquiryController).GetMethod("BulkImport")!.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), true));
        Assert.NotEmpty(typeof(appointza.Controllers.EnquiryController).GetMethod("Insert")!.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), true));

        Assert.Empty(typeof(appointza.Controllers.FilesController).GetMethod("Select")!.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), true));
        Assert.NotEmpty(typeof(appointza.Controllers.FilesController).GetMethod("Get")!.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), true));
    }

    [Fact]
    public void Public_appointza_links_use_https_behind_the_proxy()
    {
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        context.Request.Scheme = "http";
        context.Request.Host = new Microsoft.AspNetCore.Http.HostString("appointza.com");
        context.Request.Headers["X-Forwarded-Proto"] = "https";

        Assert.Equal("https://appointza.com", PublicRequestOrigin.From(context.Request));
    }

    [Fact]
    public void Request_logger_redacts_phone_email_and_customer_name()
    {
        var sanitized = RequestResponseFileLogger.SanitizeAndTruncateBody(
            "{\"mobile\":\"9999999999\",\"email\":\"guest@example.com\",\"name\":\"Appointza Guest\",\"otp\":\"123456\"}");

        Assert.DoesNotContain("9999999999", sanitized);
        Assert.DoesNotContain("guest@example.com", sanitized);
        Assert.DoesNotContain("Appointza Guest", sanitized);
        Assert.DoesNotContain("123456", sanitized);
        Assert.Contains("\"mobile\":\"***\"", sanitized);
        Assert.Contains("\"email\":\"***\"", sanitized);
        Assert.Contains("\"name\":\"***\"", sanitized);
    }

    static RazorpayCaptureFacts SampleFacts() => new()
    {
        PaymentStatus = "captured",
        PaymentAmountPaise = 510,
        OrderAmountPaise = 510,
        PaymentOrderId = "order_abc",
        RequestOrderId = "order_abc",
        NotesUserId = 9,
        NotesLocationId = 37,
        AppointmentUserId = 9,
        AppointmentOrganisationId = 35,
        AppointmentLocationId = 37,
        AppointmentId = 10,
        CheckoutFound = true,
        CheckoutUserId = 9,
        CheckoutOrganisationId = 35,
        CheckoutLocationId = 37,
        CheckoutAmountPaise = 510,
    };

    static RazorpayCaptureFacts With(
        RazorpayCaptureFacts facts,
        string? status = null,
        int? paymentPaise = null,
        long? checkoutUser = null,
        long? checkoutAppointment = null) => new()
    {
        PaymentStatus = status ?? facts.PaymentStatus,
        PaymentAmountPaise = paymentPaise ?? facts.PaymentAmountPaise,
        OrderAmountPaise = facts.OrderAmountPaise,
        PaymentOrderId = facts.PaymentOrderId,
        RequestOrderId = facts.RequestOrderId,
        NotesUserId = facts.NotesUserId,
        NotesLocationId = facts.NotesLocationId,
        NotesAppointmentId = facts.NotesAppointmentId,
        NotesEventId = facts.NotesEventId,
        AppointmentUserId = facts.AppointmentUserId,
        AppointmentOrganisationId = facts.AppointmentOrganisationId,
        AppointmentLocationId = facts.AppointmentLocationId,
        AppointmentId = facts.AppointmentId,
        CheckoutFound = facts.CheckoutFound,
        CheckoutUserId = checkoutUser ?? facts.CheckoutUserId,
        CheckoutOrganisationId = facts.CheckoutOrganisationId,
        CheckoutLocationId = facts.CheckoutLocationId,
        CheckoutAppointmentId = checkoutAppointment ?? facts.CheckoutAppointmentId,
        CheckoutEventId = facts.CheckoutEventId,
        CheckoutAmountPaise = facts.CheckoutAmountPaise,
        EventBookingUserId = facts.EventBookingUserId,
        EventBookingEventId = facts.EventBookingEventId,
        IsEventBooking = facts.IsEventBooking,
    };

    static string FindRepoFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate)) return candidate;
            var nested = Path.Combine(dir.FullName, "appointza", "appointza", relative);
            if (File.Exists(nested)) return nested;
            dir = dir.Parent;
        }
        throw new FileNotFoundException(relative);
    }
}
