using appointza.Middlewares;
using appointza.Models;
using appointza.Services;
using appointza.Utils;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace appointza.Tests;

public class ProdScaleArchitectureTests
{
    [Fact]
    public void ListPaging_DefaultsAndCapsAreApplied()
    {
        var defaults = ListPaging.Normalize(null, null);
        Assert.Equal(1, defaults.page);
        Assert.Equal(ListPaging.DefaultPageSize, defaults.pageSize);
        Assert.Equal(0, defaults.offset);

        var capped = ListPaging.Normalize(3, 5000);
        Assert.Equal(3, capped.page);
        Assert.Equal(ListPaging.MaxPageSize, capped.pageSize);
        Assert.Equal(1000, capped.offset);

        var files = ListPaging.Normalize(2, null, ListPaging.FilesDefaultPageSize, ListPaging.FilesMaxPageSize);
        Assert.Equal(ListPaging.FilesDefaultPageSize, files.pageSize);
        Assert.Equal(50, files.offset);
    }

    [Fact]
    public async Task StaffOrgResolution_UsesLocationWhenJwtOrgIsZero()
    {
        var db = new FakeDb();
        var staffOrg = new System.Data.DataTable();
        staffOrg.Columns.Add("organisationid", typeof(long));
        staffOrg.Rows.Add(26L);
        db.EnqueueQueryResult(staffOrg);

        var staff = new UsersContext
        {
            userid = 9,
            organisationid = 0,
            organisationlocationid = 29,
            isStaff = true,
            userpermission = new UsersPermissionData { editandviewClients = true },
        };
        var (state, _) = TestContextFactory.CreateRequestState(staff);
        var tenant = new TenantAccessService(TestContextFactory.CreateDbProvider(db).Object, state);
        var resolver = new OrganisationScopeResolver(tenant, state);

        var orgId = await resolver.ResolveAsync(0, requireClientsPermission: true);
        Assert.Equal(26, orgId);
    }

    [Fact]
    public async Task StaffOrgResolution_RejectsMissingClientsPermission()
    {
        var db = new FakeDb();
        var staff = new UsersContext
        {
            userid = 9,
            organisationid = 0,
            organisationlocationid = 29,
            isStaff = true,
            userpermission = new UsersPermissionData { editandviewClients = false },
        };
        var (state, _) = TestContextFactory.CreateRequestState(staff);
        var resolver = new OrganisationScopeResolver(
            new TenantAccessService(TestContextFactory.CreateDbProvider(db).Object, state),
            state);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => resolver.ResolveAsync(0, requireClientsPermission: true));
    }

    [Fact]
    public void RateLimiting_RunsAfterJwtSoDashboardLimitsArePerUser()
    {
        var program = File.ReadAllText(FindRepoFile("Program.cs"));
        var jwt = program.IndexOf("UseMiddleware<JwtMiddleware>()", StringComparison.Ordinal);
        var limiter = program.IndexOf("UseRateLimiter()", StringComparison.Ordinal);
        Assert.True(jwt >= 0 && limiter > jwt, "Dashboard rate limits must see the authenticated user id.");
    }

    [Fact]
    public void RateLimiting_ClassifiesAuthAndPublicWrites()
    {
        Assert.True(AppointzaRateLimiting.IsAuthPath("/api/Otp/Send"));
        Assert.True(AppointzaRateLimiting.IsAuthPath("/api/Auth/Login"));
        Assert.False(AppointzaRateLimiting.IsAuthPath("/api/Organisation/Select"));

        var ctx = new DefaultHttpContext();
        ctx.Request.Method = HttpMethods.Post;
        Assert.True(AppointzaRateLimiting.IsPublicWrite(ctx, "/api/Appoinment/Insert"));
        Assert.False(AppointzaRateLimiting.IsPublicWrite(ctx, "/api/Appoinment/Select"));
    }

    [Fact]
    public async Task PublicOrgCache_MemoryFallbackRoundTripAndInvalidate()
    {
        var cache = new PublicOrgCache(new MemoryCache(new MemoryCacheOptions()), NullLogger<PublicOrgCache>.Instance);
        var detail = new OrganisationDetail { organisationid = 26, organisationname = "Aura" };
        await cache.SetAsync(PublicOrgCache.SlugKey("aura"), detail);
        var hit = await cache.GetAsync<OrganisationDetail>(PublicOrgCache.SlugKey("aura"));
        Assert.NotNull(hit);
        Assert.Equal("Aura", hit!.organisationname);

        await cache.InvalidateSlugAsync("aura");
        Assert.Null(await cache.GetAsync<OrganisationDetail>(PublicOrgCache.SlugKey("aura")));
    }

    [Fact]
    public void MediaStorage_FallsBackToLocalWhenKeysAreMissing()
    {
        var local = MediaStorageFactory.Create(new ApplicationEnvironment(), NullLoggerFactory.Instance);
        Assert.False(local.IsObjectStorageEnabled);
        Assert.IsType<LocalMediaStorageProvider>(local);

        var configured = MediaStorageFactory.Create(new ApplicationEnvironment
        {
            media_storage = new ApplicationEnvironmentMediaStorage
            {
                bucket = "appointza-media",
                access_key = "key",
                secret_key = "secret",
                endpoint = "https://example.r2.cloudflarestorage.com",
                public_base_url = "https://media.appointza.com",
            }
        }, NullLoggerFactory.Instance);
        Assert.True(configured.IsObjectStorageEnabled);
        Assert.Equal("https://media.appointza.com/appointza/social/1/a", configured.TryGetPublicUrl("social/1/a"));
    }

    [Fact]
    public void SocialAccess_StaffRemainsStaffAfterOrgEnrichment()
    {
        var staff = new UsersContext
        {
            userid = 2,
            organisationid = 26,
            organisationlocationid = 29,
            isStaff = true,
            userpermission = new UsersPermissionData { editandviewSocial = true },
        };
        Assert.Equal(SocialActorKind.Staff, SocialAccess.Classify(staff));
        Assert.False(SocialAccess.Can(staff, SocialAction.ManageAccounts));
    }

    static string FindRepoFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException(relative);
    }
}
