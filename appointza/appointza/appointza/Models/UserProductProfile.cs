namespace appointza.Models
{
    public static class ProductCodes
    {
        public const string Campusza = "campusza";
        public const string Appointza = "appointza";
        public const string Webzys = "webzys";
        public const string Napz = "napz";
    }

    /// <summary>Stable markers for product-shell organisations (not booking businesses).</summary>
    public static class ProductOrganisationMarkers
    {
        public const string NapzName = "Napz";
        public const string NapzGst = "PRODUCT_NAPZ";
        public const string NapzNotes = "product:napz";
    }

    public class UserProductProfile
    {
        public long id { get; set; }
        public long userid { get; set; }
        public string product { get; set; } = "";
        public string role { get; set; } = "";
        public string externalorgid { get; set; } = "";
        public string profileid { get; set; } = "";
        public string status { get; set; } = "active";
        public bool isactive { get; set; } = true;
    }
}
