using System.Data;
using System.Text.Json;
using appointza.Controllers;
using appointza.Models;
using appointza.Services;
using appointza.Utils;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace appointza.Tests;

public class OrganisationTests
{
    [Fact]
    public void Organisation_AttributesJson_RoundTripsTypedAndExtensionFields()
    {
        var org = new Organisation
        {
            attributes_json = """
            {
              "catalog_offerings": ["services", "rooms"],
              "appointment_counter": 3,
              "appointment_openbefore": 14,
              "custom_flag": "vip"
            }
            """
        };

        Assert.NotNull(org.attributes);
        Assert.Equal(new[] { "services", "rooms" }, org.attributes.catalog_offerings);
        Assert.Equal(3, org.attributes.appointment_counter);
        Assert.Equal(14, org.attributes.appointment_openbefore);
        Assert.True(org.attributes.ExtensionData.ContainsKey("custom_flag"));
        Assert.Equal("vip", org.attributes.ExtensionData["custom_flag"].GetString());

        var serialized = org.attributes_json;
        Assert.Contains("custom_flag", serialized);
        Assert.Contains("catalog_offerings", serialized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("null")]
    public void Organisation_AttributesJson_IgnoresNullOrEmpty(string? raw)
    {
        var org = new Organisation { attributes = null! };
        org.attributes_json = raw!;
        Assert.Null(org.attributes);
    }

    [Fact]
    public void OrganisationAppointmentSettings_ApplyFromAttributes_HandlesNumericStringAndInvalidInputs()
    {
        long counter = 1;
        long openBefore = 7;

        OrganisationAppointmentSettings.ApplyFromAttributes(
            """{"appointment_counter": 4, "appointment_openbefore": "30"}""",
            ref counter,
            ref openBefore);

        Assert.Equal(4, counter);
        Assert.Equal(30, openBefore);

        // Non-positive counter does not overwrite; negative openBefore clamps to 0.
        OrganisationAppointmentSettings.ApplyFromAttributes(
            """{"appointment_counter": 0, "appointment_openbefore": -5}""",
            ref counter,
            ref openBefore);

        Assert.Equal(4, counter);
        Assert.Equal(0, openBefore);

        // Malformed JSON preserves existing values.
        counter = 2;
        openBefore = 10;
        OrganisationAppointmentSettings.ApplyFromAttributes("{bad json", ref counter, ref openBefore);
        Assert.Equal(2, counter);
        Assert.Equal(10, openBefore);
    }

    [Theory]
    [InlineData("salon.appointza.com", "salon")]
    [InlineData("https://spa-hub.appointza.com:8443", "spa-hub")]
    [InlineData("clinic.localhost:5000", "clinic")]
    [InlineData("appointza.com", null)]
    [InlineData("www.appointza.com", null)]
    [InlineData("a.b.appointza.com", null)]
    [InlineData("", null)]
    public void SubdomainHelper_ExtractCustomUrlSlug_ParsesExpectedHosts(string host, string? expected)
    {
        Assert.Equal(expected, SubdomainHelper.ExtractCustomUrlSlug(host));
    }

    [Fact]
    public void SlugHelper_NormalizesAndComparesOrganisationNames()
    {
        Assert.Equal("sao-paulo-clinic", SlugHelper.ToSlug("São Paulo_Clinic!!"));
        Assert.Equal("saopauloclinic", SlugHelper.Normalize("São Paulo - Clinic"));
        Assert.True(SlugHelper.NormalizedEquals("Glow & Shine", "glowshine"));
        Assert.False(SlugHelper.NormalizedEquals("Glow", ""));
    }

    [Fact]
    public void OrganizationContextHelper_ReadsHttpContextItemsAndConfiguredBaseUrl()
    {
        var detail = new OrganisationDetail
        {
            organisationid = 42,
            organisationname = "Lotus Wellness",
            organisationlocationid = 9,
        };
        var context = new DefaultHttpContext();
        context.Items["OrganizationId"] = 42L;
        context.Items["OrganizationName"] = "Lotus Wellness";
        context.Items["CurrentOrganization"] = detail;
        context.Items["CustomUrlSlug"] = "lotus";
        context.RequestServices = new ServiceCollection()
            .AddSingleton(Options.Create(new ApplicationEnvironment { baseUrl = "https://api.appointza.com" }))
            .BuildServiceProvider();

        Assert.True(OrganizationContextHelper.HasOrganizationContext(context));
        Assert.Equal(42L, OrganizationContextHelper.GetCurrentOrganizationId(context));
        Assert.Equal("Lotus Wellness", OrganizationContextHelper.GetCurrentOrganizationName(context));
        Assert.Same(detail, OrganizationContextHelper.GetCurrentOrganization(context));
        Assert.Equal("lotus", OrganizationContextHelper.GetCustomUrlSlug(context));
        Assert.Equal("https://api.appointza.com", OrganizationContextHelper.GetOrganizationBaseUrl(context));
    }

    [Fact]
    public void OrganizationContextHelper_FallsBackToRequestOriginWhenBaseUrlEmpty()
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("localhost", 5000);
        context.RequestServices = new ServiceCollection()
            .AddSingleton(Options.Create(new ApplicationEnvironment { baseUrl = "" }))
            .BuildServiceProvider();

        Assert.False(OrganizationContextHelper.HasOrganizationContext(context));
        Assert.Equal("http://localhost:5000", OrganizationContextHelper.GetOrganizationBaseUrl(context));
    }

    [Fact]
    public async Task OrganisationService_Select_MapsOrganisationRows()
    {
        var db = new FakeDb();
        var table = new DataTable();
        table.Columns.Add("id", typeof(long));
        table.Columns.Add("name", typeof(string));
        table.Columns.Add("gstnumber", typeof(string));
        table.Columns.Add("secondarytypecode", typeof(string));
        table.Columns.Add("secondarytype", typeof(long));
        table.Columns.Add("primarytype", typeof(long));
        table.Columns.Add("imageid", typeof(long));
        table.Columns.Add("organisationlogo", typeof(long));
        table.Columns.Add("tagline", typeof(string));
        table.Columns.Add("primarytypecode", typeof(string));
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
        table.Columns.Add("booking_amount", typeof(decimal));
        table.Columns.Add("isserviceamount", typeof(bool));
        table.Columns.Add("organisation_type", typeof(string));

        table.Rows.Add(
            26L, "Aura Salon", "29ABCDE1234F1Z5", "SALON", 2L, 1L, 10L, 11L,
            "Look sharp", "BEAUTY", 3, 5L, DateTime.UtcNow, 5L, DateTime.UtcNow,
            """{"catalog_offerings":["services"]}""",
            true, false, 0L, false, "Top branch", 10.50m, true, "both");
        db.EnqueueQueryResult(table);

        var (state, _) = TestContextFactory.CreateRequestState(new UsersContext { id = 5, userid = 5 });
        var service = new OrganisationService(
            TestContextFactory.CreateDbProvider(db).Object,
            new QueryBuilderProvider(),
            state,
            null!,
            null!,
            null!);

        var rows = await service.Select(new OrganisationSelectReq { id = 26 });

        var org = Assert.Single(rows);
        Assert.Equal(26L, org.id);
        Assert.Equal("Aura Salon", org.name);
        Assert.Equal("both", org.organisation_type);
        Assert.Equal(new[] { "services" }, org.attributes.catalog_offerings);
        Assert.Equal(10.50m, org.booking_amount);
    }

    [Fact]
    public async Task OrganisationService_Insert_AssignsIdAuditFieldsAndNormalizedType()
    {
        var db = new FakeDb();
        var insertResult = new DataTable();
        insertResult.Columns.Add("id", typeof(long));
        insertResult.Rows.Add(101L);
        db.EnqueueQueryResult(insertResult);

        var (state, _) = TestContextFactory.CreateRequestState(new UsersContext { id = 88, userid = 88 });
        var service = new OrganisationService(
            TestContextFactory.CreateDbProvider(db).Object,
            new QueryBuilderProvider(),
            state,
            null!,
            null!,
            null!);

        var org = new Organisation
        {
            name = "Apex Stay",
            organisation_type = "HOSPITALITY",
            attributes = new Organisation.AttributesData { catalog_offerings = new List<string> { "rooms" } },
        };

        var created = await service.Insert(org);

        Assert.Equal(101L, created.id);
        Assert.True(created.isactive);
        Assert.Equal(1, created.version);
        Assert.Equal(88L, created.createdby);
        Assert.Equal("hospitality", created.attributes_json.Contains("rooms") ? "hospitality" : "");

        var cmd = db.ExecutedCommands.First();
        Assert.Equal("hospitality", cmd.Parameters["organisation_type"].Value);
    }

    [Fact]
    public async Task OrganisationService_Update_ThrowsOnDuplicateOrganisationName()
    {
        var db = new FakeDb();
        var duplicateTable = new DataTable();
        duplicateTable.Columns.Add("id", typeof(long));
        duplicateTable.Columns.Add("name", typeof(string));
        duplicateTable.Columns.Add("isactive", typeof(bool));
        duplicateTable.Rows.Add(77L, "Aura Salon", true);
        db.EnqueueQueryResult(duplicateTable);

        var (state, _) = TestContextFactory.CreateRequestState(new UsersContext { id = 5, userid = 5 });
        var service = new OrganisationService(
            TestContextFactory.CreateDbProvider(db).Object,
            new QueryBuilderProvider(),
            state,
            null!,
            null!,
            null!);

        var ex = await Assert.ThrowsAsync<AppException>(() => service.Update(new Organisation
        {
            id = 26,
            name = "Aura Salon",
            version = 1,
        }));

        Assert.Equal(AppException.ErrorCodes.OrganisationDuplicate, ex.code);
    }

    [Fact]
    public async Task OrganisationService_Update_IncrementsVersionWhenSuccessful()
    {
        var db = new FakeDb();
        var noDuplicate = new DataTable();
        noDuplicate.Columns.Add("id", typeof(long));
        noDuplicate.Columns.Add("name", typeof(string));
        noDuplicate.Columns.Add("isactive", typeof(bool));
        db.EnqueueQueryResult(noDuplicate);
        db.EnqueueNonQueryResult(1);

        var (state, _) = TestContextFactory.CreateRequestState(new UsersContext { id = 5, userid = 5 });
        var service = new OrganisationService(
            TestContextFactory.CreateDbProvider(db).Object,
            new QueryBuilderProvider(),
            state,
            null!,
            null!,
            null!);

        var org = new Organisation
        {
            id = 26,
            name = "Aura Salon Updated",
            version = 2,
            organisation_type = "unknown_type",
        };

        var updated = await service.Update(org);

        Assert.Equal(3, updated.version);
        Assert.Equal("service", db.ExecutedCommands[1].Parameters["organisation_type"].Value);
    }

    [Fact]
    public async Task OrganisationService_Delete_ReturnsBooleanFromAffectedRows()
    {
        var db = new FakeDb();
        db.EnqueueNonQueryResult(1);
        db.EnqueueNonQueryResult(0);

        var (state, _) = TestContextFactory.CreateRequestState(new UsersContext { id = 5, userid = 5 });
        var service = new OrganisationService(
            TestContextFactory.CreateDbProvider(db).Object,
            new QueryBuilderProvider(),
            state,
            null!,
            null!,
            null!);

        Assert.True(await service.Delete(new OrganisationDeleteReq { id = 26, version = 1 }));
        Assert.False(await service.Delete(new OrganisationDeleteReq { id = 26, version = 99 }));
    }

    [Fact]
    public async Task OrganisationOnboardingController_RequiresOrganisationContextAndValidMarkRequest()
    {
        var db = new FakeDb();
        var (state, _) = TestContextFactory.CreateRequestState(new UsersContext { userid = 10, organisationid = 0 });
        var onboardingService = new OrganisationOnboardingService(TestContextFactory.CreateDbProvider(db).Object, null!, null!);
        var controller = new OrganisationOnboardingController(
            NullLogger<OrganisationOnboardingController>.Instance,
            onboardingService,
            state);

        Assert.IsType<UnauthorizedObjectResult>((await controller.GetStatus()).Result);
        Assert.IsType<UnauthorizedObjectResult>((await controller.Save(new ActionReq<OrganisationOnboardingSaveReq>())).Result);
        Assert.IsType<UnauthorizedObjectResult>((await controller.Complete()).Result);

        var (orgState, _) = TestContextFactory.CreateRequestState(new UsersContext { userid = 10, organisationid = 26 });
        var orgController = new OrganisationOnboardingController(
            NullLogger<OrganisationOnboardingController>.Instance,
            onboardingService,
            orgState);

        var badMark = await orgController.MarkOffering(new ActionReq<OrganisationOnboardingMarkOfferingReq>
        {
            item = new OrganisationOnboardingMarkOfferingReq { offering = "   ", action = "configured" }
        });
        Assert.IsType<BadRequestObjectResult>(badMark.Result);
    }

    [Fact]
    public async Task OrganisationOnboardingService_ValidatesInputsBeforeDbAccess()
    {
        var db = new FakeDb();
        var service = new OrganisationOnboardingService(TestContextFactory.CreateDbProvider(db).Object, null!, null!);

        var emptyState = await service.GetStatus(0);
        Assert.Equal(0, emptyState.organisation_id);
        Assert.Empty(db.ExecutedCommands);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.MarkOffering(26, new OrganisationOnboardingMarkOfferingReq { offering = "invalid_key", action = "configured" }));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.MarkOffering(26, new OrganisationOnboardingMarkOfferingReq { offering = OnboardingOfferingKeys.Services, action = "delete" }));
    }

    [Fact]
    public async Task OrganisationController_ReferralEndpoints_ValidateOrganisationId()
    {
        var db = new FakeDb();
        var (state, _) = TestContextFactory.CreateRequestState(new UsersContext { userid = 10, organisationid = 0 });
        var orgService = new OrganisationService(
            TestContextFactory.CreateDbProvider(db).Object,
            new QueryBuilderProvider(),
            state,
            null!,
            null!,
            null!);
        var referralService = new OrganisationReferralService(TestContextFactory.CreateDbProvider(db).Object, null!);
        var controller = new OrganisationController(
            NullLogger<OrganisationController>.Instance,
            orgService,
            referralService,
            state);

        var getReferralRes = await controller.GetReferral(new ActionReq<OrganisationReferralSelectReq>
        {
            item = new OrganisationReferralSelectReq { organisation_id = 0 }
        });
        Assert.IsType<BadRequestObjectResult>(getReferralRes.Result);

        var applyReferralRes = await controller.ApplyReferral(new ActionReq<OrganisationReferralApplyReq>
        {
            item = new OrganisationReferralApplyReq { organisation_id = 0, referral_code = "APZ-1234" }
        });
        Assert.IsType<BadRequestObjectResult>(applyReferralRes.Result);

        var verifyBlank = await referralService.VerifyReferralCode("   ");
        Assert.False(verifyBlank.valid);
    }

    [Fact]
    public void OrganisationSalesProfileBuilder_BuildsClinicProfileAndDetectsCatalogueDiffs()
    {
        var overview = new OrganisationCrmCatalogueOverview
        {
            organisation = new OrganisationCrmOrgSummary
            {
                id = 12,
                name = "City Dental Clinic",
                tagline = "Gentle dental care",
                organisation_type = "service",
                isactive = true,
            },
            locations =
            {
                new OrganisationCrmLocationItem { id = 1, name = "Main", city = "Chennai", mobile = "9876543210", isactive = true }
            },
            services =
            {
                new OrganisationCrmServiceItem { id = 5, name = "Root Canal", price = 3500, duration_minutes = 45, show_price = true, isactive = true }
            }
        };

        var profile = OrganisationSalesProfileBuilder.Build(overview);
        Assert.Contains("Root Canal", profile.knowledge.approved_claims);
        Assert.Contains("practitioner", profile.strategy.escalation);

        var before = OrganisationSalesProfileBuilder.Fingerprint(overview);
        Assert.Empty(OrganisationSalesProfileBuilder.SectionsForCatalogueChange(before, before));

        overview.services[0].price = 4000;
        var after = OrganisationSalesProfileBuilder.Fingerprint(overview);
        var changedSections = OrganisationSalesProfileBuilder.SectionsForCatalogueChange(before, after);
        Assert.Contains(OrganisationSalesProfileSection.SalesKnowledge, changedSections);
        Assert.Contains(OrganisationSalesProfileSection.AiSalesStrategy, changedSections);
    }
}
