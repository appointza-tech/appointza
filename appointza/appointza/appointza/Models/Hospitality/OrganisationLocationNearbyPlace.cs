namespace appointza.Models.Hospitality
{
    /// <summary>A nearby place typed in by the business owner for one stay location.</summary>
    public class OrganisationLocationNearbyPlace
    {
        public long id { get; set; }
        public long organisationid { get; set; }
        public long organisationlocationid { get; set; }
        public string name { get; set; } = "";
        public string category { get; set; } = "other";
        public string distance_text { get; set; } = "";
        public decimal? distance_km { get; set; }
        public string? travel_time_text { get; set; }
        public string? note { get; set; }
        public string? image_url { get; set; }
        public int sort_order { get; set; }
        public bool is_visible { get; set; } = true;
        public bool isactive { get; set; } = true;
    }

    public class NearbyPlaceSelectReq
    {
        public long organisationlocationid { get; set; }
    }

    public class NearbyPlaceSaveReq
    {
        public long id { get; set; }
        public long organisationlocationid { get; set; }
        public string name { get; set; } = "";
        public string category { get; set; } = "other";
        public string? distance_text { get; set; }
        public decimal? distance_km { get; set; }
        public string? travel_time_text { get; set; }
        public string? note { get; set; }
        public string? image_url { get; set; }
        public bool is_visible { get; set; } = true;
    }

    public class NearbyPlaceIdReq
    {
        public long id { get; set; }
    }

    public class NearbyPlaceVisibilityReq
    {
        public long id { get; set; }
        public bool is_visible { get; set; } = true;
    }

    public class NearbyPlaceReorderReq
    {
        public long organisationlocationid { get; set; }
        /// <summary>Place ids in the wanted order.</summary>
        public List<long> ids { get; set; } = [];
    }

    /// <summary>Public shape: no audit or tenant columns.</summary>
    public class PublicNearbyPlace
    {
        public long id { get; set; }
        public string name { get; set; } = "";
        public string category { get; set; } = "other";
        public string distance_text { get; set; } = "";
        public decimal? distance_km { get; set; }
        public string? travel_time_text { get; set; }
        public string? note { get; set; }
        public string? image_url { get; set; }
        public int sort_order { get; set; }
    }
}
