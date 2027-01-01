using appointza.Models;
using appointza.Services;
using appointza.Utils;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace appointza.Tests;

public class SalespilotSocialTests
{
    [Fact]
    public void TokenVault_RoundTripsAccessAndRefreshTokens()
    {
        var vault = CreateVault();
        var encrypted = vault.Encrypt("access-secret-token", "refresh-secret-token");

        Assert.NotEmpty(encrypted.AccessTokenEnc);
        Assert.NotNull(encrypted.RefreshTokenEnc);
        Assert.NotEmpty(encrypted.DekWrapped);
        Assert.DoesNotContain("access-secret-token", Convert.ToBase64String(encrypted.AccessTokenEnc));

        var decrypted = vault.Decrypt(encrypted.AccessTokenEnc, encrypted.RefreshTokenEnc, encrypted.DekWrapped);
        Assert.Equal("access-secret-token", decrypted.AccessToken);
        Assert.Equal("refresh-secret-token", decrypted.RefreshToken);
    }

    [Fact]
    public void TokenVault_ProductionRequiresMasterKey()
    {
        var settings = Options.Create(new ApplicationEnvironment { salespilot = new ApplicationEnvironmentSalespilot() });
        var env = new FakeHostEnvironment { EnvironmentName = Environments.Production };
        var vault = new SocialTokenVault(settings, env);
        Assert.False(vault.IsConfigured);
        var ex = Assert.Throws<InvalidOperationException>(() => vault.Encrypt("access-secret-token", null));
        Assert.Contains("SALESPILOT_TOKEN_MASTER_KEY", ex.Message);
        var decryptEx = Assert.Throws<InvalidOperationException>(() =>
            vault.Decrypt(Array.Empty<byte>(), null, Array.Empty<byte>()));
        Assert.Contains("SALESPILOT_TOKEN_MASTER_KEY", decryptEx.Message);
    }

    [Fact]
    public void TokenVault_DerivesKeyFromServerSecret_AndSupportsLaterDedicatedKey()
    {
        var env = new FakeHostEnvironment { EnvironmentName = Environments.Production };
        var settings = new ApplicationEnvironment
        {
            jwtsecret = "test-server-secret-with-sufficient-length-123456",
            salespilot = new ApplicationEnvironmentSalespilot()
        };
        var derived = new SocialTokenVault(Options.Create(settings), env);
        Assert.True(derived.IsConfigured);
        var encrypted = derived.Encrypt("access-secret-token", "refresh-secret-token");
        Assert.Equal("access-secret-token",
            derived.Decrypt(encrypted.AccessTokenEnc, encrypted.RefreshTokenEnc, encrypted.DekWrapped).AccessToken);

        settings.salespilot.token_master_key = "another-dedicated-test-secret-with-sufficient-length";
        var dedicated = new SocialTokenVault(Options.Create(settings), env);
        var decrypted = dedicated.Decrypt(encrypted.AccessTokenEnc, encrypted.RefreshTokenEnc, encrypted.DekWrapped);
        Assert.Equal("access-secret-token", decrypted.AccessToken);
        Assert.Equal("refresh-secret-token", decrypted.RefreshToken);

        settings.salespilot.token_master_key = SocialTokenVault.DevFallbackMasterKey;
        var insecure = new SocialTokenVault(Options.Create(settings), env);
        Assert.False(insecure.IsConfigured);
    }

    [Theory]
    [InlineData("bluesky", 300, true)]
    [InlineData("threads", 500, true)]
    [InlineData("instagram", 2200, true)]
    [InlineData("linkedin", 3000, true)]
    public void CaptionRules_EnforceNetworkLimits(string network, int max, bool overLimitFails)
    {
        var ok = SocialCaptionRules.Validate(network, new string('a', Math.Min(10, max)), network == "instagram"
            ? new[] { new SocialMediaAssetDto { kind = SocialMediaKinds.Image } }
            : Array.Empty<SocialMediaAssetDto>());
        Assert.Empty(ok);

        if (!overLimitFails) return;
        var tooLong = SocialCaptionRules.Validate(network, new string('a', max + 1), network == "instagram"
            ? new[] { new SocialMediaAssetDto { kind = SocialMediaKinds.Image } }
            : Array.Empty<SocialMediaAssetDto>());
        Assert.Contains(tooLong, i => i.code == "caption_too_long");
    }

    [Fact]
    public void Instagram_RequiresMedia()
    {
        var issues = SocialCaptionRules.Validate(SocialNetworks.Instagram, "Hello from the salon", Array.Empty<SocialMediaAssetDto>());
        Assert.Contains(issues, i => i.code == "media_required");
    }

    [Fact]
    public void Bluesky_CountsGraphemes_NotUtf16Length()
    {
        var family = "👨‍👩‍👧‍👦";
        Assert.True(family.Length > 1);
        Assert.Equal(1, SocialCaptionRules.CountGraphemes(family));
    }

    [Fact]
    public void PublishStateMachine_PartialFailureRollsUpAndRetryOnlyFailed()
    {
        Assert.Equal(
            SocialPostStatuses.PartiallyPublished,
            SocialPublishStateMachine.RollupPostStatus(new[] { SocialTargetStatuses.Published, SocialTargetStatuses.Failed }));
        Assert.Equal(
            SocialPostStatuses.Published,
            SocialPublishStateMachine.RollupPostStatus(new[] { SocialTargetStatuses.Published, SocialTargetStatuses.Published }));
        Assert.Equal(
            SocialPostStatuses.Failed,
            SocialPublishStateMachine.RollupPostStatus(new[] { SocialTargetStatuses.Failed, SocialTargetStatuses.Failed }));

        Assert.True(SocialPublishStateMachine.CanRetryTarget(SocialTargetStatuses.Failed));
        Assert.False(SocialPublishStateMachine.CanRetryTarget(SocialTargetStatuses.Published));
        Assert.True(SocialPublishStateMachine.ShouldSkipNetworkCall("fb_123", SocialTargetStatuses.Published));
        Assert.False(SocialPublishStateMachine.ShouldSkipNetworkCall(null, SocialTargetStatuses.Failed));
        Assert.True(SocialPublishStateMachine.IsRetryable(SocialErrorClasses.RateLimit));
        Assert.False(SocialPublishStateMachine.IsRetryable(SocialErrorClasses.Validation));
    }

    [Fact]
    public void Access_OwnerHasFullSocialControl()
    {
        var owner = Owner();
        Assert.Equal(SocialActorKind.Owner, SocialAccess.Classify(owner));
        Assert.True(SocialAccess.Can(owner, SocialAction.ManageAccounts));
        Assert.True(SocialAccess.Can(owner, SocialAction.Publish));
        SocialAccess.Require(owner, SocialAction.ManageAccounts);
    }

    [Fact]
    public void Access_StaffNeedsSocialPermission_AndCannotManageOauth()
    {
        var staff = Staff(social: false);
        Assert.Equal(SocialActorKind.Staff, SocialAccess.Classify(staff));
        Assert.False(SocialAccess.Can(staff, SocialAction.View));
        Assert.Throws<UnauthorizedAccessException>(() => SocialAccess.Require(staff, SocialAction.Compose));

        var permitted = Staff(social: true);
        Assert.True(SocialAccess.Can(permitted, SocialAction.View));
        Assert.True(SocialAccess.Can(permitted, SocialAction.Compose));
        Assert.True(SocialAccess.Can(permitted, SocialAction.Publish));
        Assert.False(SocialAccess.Can(permitted, SocialAction.ManageAccounts));
        var ex = Assert.Throws<UnauthorizedAccessException>(() => SocialAccess.Require(permitted, SocialAction.ManageAccounts));
        Assert.Contains("owner", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Access_CustomerIsBlockedFromSocial()
    {
        var customer = new UsersContext { userid = 9, organisationid = 0, organisationlocationid = 0 };
        Assert.Equal(SocialActorKind.Customer, SocialAccess.Classify(customer));
        Assert.False(SocialAccess.Can(customer, SocialAction.View));
        var ex = Assert.Throws<UnauthorizedAccessException>(() => SocialAccess.Require(customer, SocialAction.View));
        Assert.Contains("organisation owners", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Access_AnonymousIsUnauthorized()
    {
        Assert.Equal(SocialActorKind.Anonymous, SocialAccess.Classify(new UsersContext { userid = -1 }));
        Assert.Throws<UnauthorizedAccessException>(() => SocialAccess.Require(null, SocialAction.View));
    }

    [Fact]
    public void OAuthState_RoundTripAndRejectsTampering()
    {
        var state = new SocialOAuthState(Options.Create(new ApplicationEnvironment { jwtsecret = "unit-test-jwt-secret-value-32chars" }));
        var signed = state.Sign(new SocialOAuthStatePayload
        {
            organisation_id = 26,
            user_id = 4,
            network = "linkedin",
            nonce = "abc",
            exp = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds(),
            redirect_uri = "https://appointza.com/api/social/oauth/callback",
        });
        var payload = state.Verify(signed);
        Assert.Equal(26, payload.organisation_id);
        Assert.Equal("linkedin", payload.network);
        Assert.Throws<UnauthorizedAccessException>(() => state.Verify(signed + "x"));
    }

    private static SocialTokenVault CreateVault()
    {
        var settings = Options.Create(new ApplicationEnvironment
        {
            salespilot = new ApplicationEnvironmentSalespilot { token_master_key = "unit-test-salespilot-master-key" }
        });
        return new SocialTokenVault(settings, new FakeHostEnvironment { EnvironmentName = "Testing" });
    }

    private static UsersContext Owner() => new()
    {
        userid = 1,
        organisationid = 26,
        organisationlocationid = 29,
        userpermission = new UsersPermissionData { editandviewSocial = true },
    };

    private static UsersContext Staff(bool social) => new()
    {
        userid = 2,
        organisationid = 0,
        organisationlocationid = 29,
        isStaff = true,
        userpermission = new UsersPermissionData { editandviewSocial = social },
    };

    private sealed class FakeHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "appointza.Tests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
