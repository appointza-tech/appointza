using appointza.Models;

namespace appointza.Services
{
    /// <summary>
    /// Owner / Staff / Customer rules for Salespilot. Mirrors Appointza JWT identity:
    /// owner has organisationid &gt; 0; staff has locationid and organisationid 0;
    /// customers have neither. Staff Social access uses editandviewSocial.
    /// OAuth connect/disconnect stays owner-only.
    /// </summary>
    public static class SocialAccess
    {
        public static SocialActorKind Classify(UsersContext? ctx)
        {
            if (ctx == null || ctx.userid <= 0)
                return SocialActorKind.Anonymous;
            if (ctx.isStaff || (ctx.organisationid <= 0 && ctx.organisationlocationid > 0))
                return SocialActorKind.Staff;
            if (ctx.organisationid > 0)
                return SocialActorKind.Owner;
            if (ctx.organisationlocationid > 0)
                return SocialActorKind.Staff;
            return SocialActorKind.Customer;
        }

        public static bool Can(UsersContext? ctx, SocialAction action)
        {
            var kind = Classify(ctx);
            if (kind == SocialActorKind.Owner)
                return true;
            if (kind != SocialActorKind.Staff)
                return false;
            if (ctx?.userpermission?.editandviewSocial != true)
                return false;
            return action != SocialAction.ManageAccounts;
        }

        public static void Require(UsersContext? ctx, SocialAction action)
        {
            var kind = Classify(ctx);
            if (kind == SocialActorKind.Anonymous)
                throw new UnauthorizedAccessException("Unauthorized");
            if (kind == SocialActorKind.Customer)
                throw new UnauthorizedAccessException("Social media tools are only available to organisation owners and permitted staff.");
            if (kind == SocialActorKind.Staff && ctx?.userpermission?.editandviewSocial != true)
                throw new UnauthorizedAccessException("Staff permission editandviewSocial is required.");
            if (kind == SocialActorKind.Staff && action == SocialAction.ManageAccounts)
                throw new UnauthorizedAccessException("Only the organisation owner can connect or disconnect social accounts.");
            if (!Can(ctx, action))
                throw new UnauthorizedAccessException("You do not have access to this social action.");
        }
    }

    public static class SocialPublishStateMachine
    {
        public static bool CanRetryTarget(string? status) =>
            string.Equals(status, SocialTargetStatuses.Failed, StringComparison.OrdinalIgnoreCase);

        public static bool IsTerminalTarget(string? status) =>
            status is SocialTargetStatuses.Published or SocialTargetStatuses.Skipped;

        public static bool ShouldSkipNetworkCall(string? externalPostId, string? status) =>
            !string.IsNullOrWhiteSpace(externalPostId)
            || string.Equals(status, SocialTargetStatuses.Published, StringComparison.OrdinalIgnoreCase);

        public static string RollupPostStatus(IEnumerable<string> targetStatuses)
        {
            var list = targetStatuses.Select(s => (s ?? "").Trim().ToLowerInvariant()).ToList();
            if (list.Count == 0)
                return SocialPostStatuses.Draft;

            var published = list.Count(s => s == SocialTargetStatuses.Published);
            var failed = list.Count(s => s == SocialTargetStatuses.Failed);
            var skipped = list.Count(s => s == SocialTargetStatuses.Skipped);
            var inFlight = list.Count(s =>
                s is SocialTargetStatuses.Scheduled
                    or SocialTargetStatuses.Queued
                    or SocialTargetStatuses.Publishing
                    or SocialTargetStatuses.Retrying);

            if (inFlight > 0)
                return SocialPostStatuses.Publishing;
            if (published == list.Count)
                return SocialPostStatuses.Published;
            if (published > 0 && (failed > 0 || skipped > 0))
                return SocialPostStatuses.PartiallyPublished;
            if (failed > 0 && published == 0)
                return SocialPostStatuses.Failed;
            if (skipped == list.Count)
                return SocialPostStatuses.Cancelled;
            return SocialPostStatuses.Failed;
        }

        public static bool IsRetryable(string errorClass) =>
            errorClass is SocialErrorClasses.RateLimit or SocialErrorClasses.Transient;

        public static TimeSpan BackoffWithJitter(int attemptCount, Random? random = null)
        {
            var rng = random ?? Random.Shared;
            var exp = Math.Min(8, Math.Max(0, attemptCount));
            var baseSeconds = Math.Pow(2, exp) * 15; // 15s, 30s, 60s, ...
            var jitter = rng.NextDouble() * 0.4 + 0.8; // 0.8–1.2
            var seconds = Math.Min(6 * 60 * 60, baseSeconds * jitter);
            return TimeSpan.FromSeconds(seconds);
        }
    }
}
