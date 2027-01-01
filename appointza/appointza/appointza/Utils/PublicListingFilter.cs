using System.Text.RegularExpressions;

namespace appointza.Utils
{
    /// <summary>
    /// Keeps known test/demo organisations, services, and categories out of public listings.
    /// Does not delete or edit database rows. Admin/org screens still see the same records.
    /// </summary>
    public static class PublicListingFilter
    {
        public static readonly HashSet<long> HiddenOrganisationIds = new();

        public static readonly string[] HiddenOrganisationNames =
        [
            "Test1",
            "Test2",
        ];

        public static readonly string[] HiddenServiceNames =
        [
            "Test1",
            "Test2",
            "QA Haircut",
            "Online Booking Website",
            "Event Management",
            "stay management",
        ];

        public static readonly string[] HiddenCategoryNames =
        [
            "Lead Intelligence Field",
        ];

        static readonly Regex TestServiceName = new(
            @"^(test\s*\d*|qa[\s\-_]+)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        static readonly Regex QaOrgName = new(
            @"qa\s*test",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        public static bool IsHiddenOrganisation(long organisationId, string? organisationName)
        {
            if (organisationId > 0 && HiddenOrganisationIds.Contains(organisationId))
                return true;
            var name = (organisationName ?? "").Trim();
            if (name.Length == 0) return false;
            if (QaOrgName.IsMatch(name)) return true;
            return HiddenOrganisationNames.Any(hidden =>
                name.Equals(hidden, StringComparison.OrdinalIgnoreCase));
        }

        public static bool IsHiddenService(string? serviceName, string? organisationName = null, long organisationId = 0)
        {
            if (IsHiddenOrganisation(organisationId, organisationName))
                return true;
            var name = (serviceName ?? "").Trim();
            if (name.Length == 0) return false;
            if (TestServiceName.IsMatch(name)) return true;
            return HiddenServiceNames.Any(hidden =>
                name.Equals(hidden, StringComparison.OrdinalIgnoreCase));
        }

        public static bool IsHiddenCategory(string? categoryName)
        {
            var name = (categoryName ?? "").Trim();
            if (name.Length == 0) return false;
            return HiddenCategoryNames.Any(hidden =>
                name.Equals(hidden, StringComparison.OrdinalIgnoreCase));
        }
    }
}
