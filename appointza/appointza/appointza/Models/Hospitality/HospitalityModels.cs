using System.Text.Json;
using System.Text.Json.Serialization;

namespace appointza.Models.Hospitality
{
    public static class OrganisationTypeCodes
    {
        public const string Service = "service";
        public const string Hospitality = "hospitality";
        public const string Both = "both";
    }

    public class OrganisationHospitalityProfile
    {
        public long organisation_id { get; set; }
        public string organisation_type { get; set; } = OrganisationTypeCodes.Service;
        public string property_type { get; set; } = "hotel";
        public string booking_type { get; set; } = "overnight";
        public int minimum_hours { get; set; } = 2;
        public string checkin_time { get; set; } = "14:00";
        public string checkout_time { get; set; } = "11:00";
        public string overnight_time_mode { get; set; } = "fixed";
        public string cancellation_policy { get; set; } = "";
        public int? free_cancellation_hours { get; set; }
        public bool? is_non_refundable { get; set; }
        public string payment_policy { get; set; } = "";
        public List<HospitalityPackage> packages { get; set; } = [];
        public List<HospitalityFoodItem> food_menu { get; set; } = [];
        public List<HospitalityNearbyPlace> nearby_places { get; set; } = [];
        public List<HospitalityGuestService> guest_services { get; set; } = [];
        public DateTime created_at { get; set; }
        public DateTime updated_at { get; set; }

        [JsonIgnore]
        public string packages_json
        {
            get => JsonSerializer.Serialize(packages ?? []);
            set => packages = DeserializeJsonList<HospitalityPackage>(value);
        }

        [JsonIgnore]
        public string food_menu_json
        {
            get => JsonSerializer.Serialize(food_menu ?? []);
            set => food_menu = DeserializeJsonList<HospitalityFoodItem>(value);
        }

        [JsonIgnore]
        public string nearby_places_json
        {
            get => JsonSerializer.Serialize(nearby_places ?? []);
            set => nearby_places = DeserializeLegacyNearby(value);
        }

        [JsonIgnore]
        public string guest_services_json
        {
            get => JsonSerializer.Serialize(guest_services ?? []);
            set => guest_services = DeserializeJsonList<HospitalityGuestService>(value);
        }

        static List<HospitalityNearbyPlace> DeserializeLegacyNearby(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return [];
            try
            {
                using var doc = JsonDocument.Parse(value);
                if (doc.RootElement.ValueKind != JsonValueKind.Array) return [];
                var result = new List<HospitalityNearbyPlace>();
                foreach (var item in doc.RootElement.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    try
                    {
                        var place = item.Deserialize<HospitalityNearbyPlace>();
                        if (place != null) result.Add(place);
                    }
                    catch (JsonException)
                    {
                        // Older entries may store numeric distances or other unexpected values.
                        static string? Read(JsonElement obj, string key)
                        {
                            if (!obj.TryGetProperty(key, out var v)) return null;
                            return v.ValueKind switch
                            {
                                JsonValueKind.String => v.GetString(),
                                JsonValueKind.Number => v.GetRawText(),
                                _ => null,
                            };
                        }
                        var name = Read(item, "name");
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        result.Add(new HospitalityNearbyPlace
                        {
                            name = name,
                            distance = Read(item, "distance") ?? "",
                            travel_time = Read(item, "travel_time"),
                            icon = Read(item, "icon"),
                            image_url = Read(item, "image_url"),
                            map_url = Read(item, "map_url"),
                            category = Read(item, "category"),
                            note = Read(item, "note"),
                        });
                    }
                }
                return result;
            }
            catch (JsonException)
            {
                return [];
            }
        }

        static List<T> DeserializeJsonList<T>(string? value)
        {
            if (string.IsNullOrWhiteSpace(value) || value == "null")
                return [];
            try
            {
                return JsonSerializer.Deserialize<List<T>>(value) ?? [];
            }
            catch
            {
                return [];
            }
        }
    }

    public class HospitalityProfileSelectReq
    {
        public long organisation_id { get; set; }
    }

    public class HospitalityProfileSettingsReq
    {
        public long organisation_id { get; set; }
        public string organisation_type { get; set; } = OrganisationTypeCodes.Service;
        public string property_type { get; set; } = "hotel";
        public string booking_type { get; set; } = "overnight";
        public int minimum_hours { get; set; } = 2;
        public string checkin_time { get; set; } = "14:00";
        public string checkout_time { get; set; } = "11:00";
        public string overnight_time_mode { get; set; } = "fixed";
        public string cancellation_policy { get; set; } = "";
        public string payment_policy { get; set; } = "";
    }

    public class HospitalityContentSaveReq
    {
        public long organisation_id { get; set; }
        public List<HospitalityPackage>? packages { get; set; }
        public List<HospitalityFoodItem>? food_menu { get; set; }
        public List<HospitalityNearbyPlace>? nearby_places { get; set; }
        public List<HospitalityGuestService>? guest_services { get; set; }
    }

    public class HospitalityPackage
    {
        public string id { get; set; } = "";
        public string name { get; set; } = "";
        public string price { get; set; } = "";
        public string description { get; set; } = "";
        public string? badge { get; set; }
        public string kind { get; set; } = "stay";
        public bool is_active { get; set; } = true;
        public int sort_order { get; set; }
        public string image_url { get; set; } = "";
        public List<string> includes { get; set; } = [];
        public List<string> add_ons { get; set; } = [];
        public string valid_from { get; set; } = "";
        public string valid_to { get; set; } = "";
        public int minimum_nights { get; set; } = 1;
        /// <summary>Nights covered by the package price. 0 = infer from the description, then minimum_nights.</summary>
        public int included_nights { get; set; }
        /// <summary>Optional stay cap. 0 = no package-specific maximum.</summary>
        public int maximum_nights { get; set; }
        public int max_guests { get; set; } = 2;
        public int included_guests { get; set; }
        public decimal extra_guest_charge { get; set; }
        public string room_type { get; set; } = "";
    }

    public class HospitalityFoodItem
    {
        public string meal { get; set; } = "";
        public string title { get; set; } = "";
        public string description { get; set; } = "";
        public List<string> cuisines { get; set; } = [];
        /// <summary>Optional photo, e.g. /api/Files/Get?id=113. Stored in the food_menu JSONB.</summary>
        public string? image_url { get; set; }
    }

    public class HospitalityNearbyPlace
    {
        public string name { get; set; } = "";
        public string distance { get; set; } = "";
        public string? travel_time { get; set; }
        public string? icon { get; set; }
        public string? image_url { get; set; }
        public string? map_url { get; set; }
        /// <summary>Set for location nearby places (organisation_location_nearby_place).</summary>
        public string? category { get; set; }
        public string? note { get; set; }
    }

    public class HospitalityGuestService
    {
        public string id { get; set; } = "";
        public string name { get; set; } = "";
        public string price { get; set; } = "";
        public string description { get; set; } = "";
        public string category { get; set; } = "other";
        public string icon { get; set; } = "";
        public string? image_url { get; set; }
        public bool is_active { get; set; } = true;
        public int sort_order { get; set; }
    }

    public class OrganisationRoom
    {
        public long id { get; set; }
        public long organisation_id { get; set; }
        public long organisation_location_id { get; set; }
        public string room_number { get; set; } = "";
        public string room_name { get; set; } = "";
        public string room_type { get; set; } = "double";
        public int floor_number { get; set; } = 1;
        public string building_wing { get; set; } = "";
        public string status { get; set; } = "available";
        public RoomCapacityData capacity { get; set; } = new();
        public RoomPricingData pricing { get; set; } = new();
        public List<string> amenities { get; set; } = [];
        public string main_photo { get; set; } = "";
        public List<string> gallery_photos { get; set; } = [];
        public RoomBookingRulesData booking_rules { get; set; } = new();
        public RoomGuestData? guest { get; set; }
        public RoomBookingData? booking { get; set; }
        public RoomPaymentData? payment { get; set; }
        public RoomCleaningAssignmentData? cleaning_assignment { get; set; }
        public bool isactive { get; set; } = true;
        public DateTime created_at { get; set; }
        public DateTime updated_at { get; set; }

        /// <summary>Server-computed label for the requested board date. Not stored.</summary>
        public string availability_state { get; set; } = "Available";
        /// <summary>True when this room has one or more stay records. Not stored.</summary>
        public bool has_active_booking { get; set; }
        /// <summary>True when the org UI should show guest/stay actions for the requested date. Not stored.</summary>
        public bool can_manage { get; set; }
        /// <summary>True when this create was the organisation's first service, event, or room. Not stored; analytics only.</summary>
        public bool is_first_catalog_item { get; set; }

        [JsonIgnore] public string capacity_json { get => JsonSerializer.Serialize(capacity ?? new()); set => capacity = DeserializeObject(value, new RoomCapacityData()); }
        [JsonIgnore] public string pricing_json { get => JsonSerializer.Serialize(pricing ?? new()); set => pricing = DeserializeObject(value, new RoomPricingData()); }
        [JsonIgnore] public string amenities_json { get => JsonSerializer.Serialize(amenities ?? []); set => amenities = DeserializeStringList(value); }
        [JsonIgnore] public string gallery_photos_json { get => JsonSerializer.Serialize(gallery_photos ?? []); set => gallery_photos = DeserializeGallery(value); }
        [JsonIgnore] public string booking_rules_json { get => JsonSerializer.Serialize(booking_rules ?? new()); set => booking_rules = DeserializeObject(value, new RoomBookingRulesData()); }
        [JsonIgnore] public string guest_json { get => guest == null ? "null" : JsonSerializer.Serialize(guest); set => guest = string.IsNullOrWhiteSpace(value) || value == "null" ? null : DeserializeObject(value, new RoomGuestData()); }
        [JsonIgnore] public string booking_json { get => booking == null ? "null" : JsonSerializer.Serialize(booking); set => booking = string.IsNullOrWhiteSpace(value) || value == "null" ? null : DeserializeObject(value, new RoomBookingData()); }
        [JsonIgnore] public string payment_json { get => payment == null ? "null" : JsonSerializer.Serialize(payment); set => payment = string.IsNullOrWhiteSpace(value) || value == "null" ? null : DeserializeObject(value, new RoomPaymentData()); }
        [JsonIgnore] public string cleaning_assignment_json { get => cleaning_assignment == null ? "null" : JsonSerializer.Serialize(cleaning_assignment); set => cleaning_assignment = string.IsNullOrWhiteSpace(value) || value == "null" ? null : DeserializeObject(value, new RoomCleaningAssignmentData()); }

        static T DeserializeObject<T>(string? value, T fallback) where T : new()
        {
            if (string.IsNullOrWhiteSpace(value) || value == "null") return fallback;
            try { return JsonSerializer.Deserialize<T>(value) ?? fallback; }
            catch { return fallback; }
        }

        static List<string> DeserializeGallery(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return [];
            try
            {
                using var doc = JsonDocument.Parse(value);
                var root = doc.RootElement;
                var result = new List<string>();
                void Add(JsonElement item, bool nested = false)
                {
                    string? photo = item.ValueKind switch
                    {
                        JsonValueKind.String => item.GetString(),
                        JsonValueKind.Number => item.GetRawText(),
                        _ => null,
                    };
                    if (item.ValueKind == JsonValueKind.Object && !nested)
                    {
                        foreach (var key in new[] { "url", "image_url", "src", "id", "file_id", "fileId" })
                        {
                            if (item.TryGetProperty(key, out var child) &&
                                child.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                            {
                                var before = result.Count;
                                Add(child, true);
                                if (result.Count > before) break;
                            }
                        }
                        return;
                    }
                    photo = photo?.Trim();
                    if (!string.IsNullOrEmpty(photo) && photo != "0")
                        result.Add(photo);
                }
                if (root.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in root.EnumerateArray()) Add(item);
                }
                else
                {
                    Add(root);
                }
                return result;
            }
            catch (JsonException)
            {
                return [];
            }
        }

        static List<string> DeserializeStringList(string? value)
        {
            if (string.IsNullOrWhiteSpace(value) || value == "null") return [];
            try { return JsonSerializer.Deserialize<List<string>>(value) ?? []; }
            catch { return []; }
        }
    }

    public class RoomCapacityData
    {
        public int adults_allowed { get; set; } = 2;
        public int children_allowed { get; set; } = 1;
        public int total_guests { get; set; } = 3;
        public int extra_beds_allowed { get; set; }
    }

    public class RoomPricingData
    {
        public decimal price_per_night { get; set; }
        public decimal price_per_hour { get; set; }
        public decimal weekend_price { get; set; }
        public decimal extra_guest_charge { get; set; }
        public decimal tax_percentage { get; set; } = 12;
    }

    public class RoomBookingRulesData
    {
        public string room_code { get; set; } = "";
        public string description { get; set; } = "";
        public string video_url { get; set; } = "";
        public string check_in_time { get; set; } = "14:00";
        public string check_out_time { get; set; } = "11:00";
        public string cancellation_policy { get; set; } = "Free cancellation up to 24 hours before check-in.";
        public int minimum_stay { get; set; } = 1;
        public int maximum_stay { get; set; } = 30;
        public int minimum_hours { get; set; }
        public int maximum_hours { get; set; } = 12;
    }

    public class RoomGuestData
    {
        public string name { get; set; } = "";
        public string phone { get; set; } = "";
        public string? email { get; set; }
    }

    public class RoomBookingData
    {
        public string booking_id { get; set; } = "";
        public string check_in { get; set; } = "";
        public string check_out { get; set; } = "";
        public int nights { get; set; }
        /// <summary>All stays for this room. Header fields are the stay shown on the board for a given day.</summary>
        public List<RoomStayRecord> stays { get; set; } = [];
    }

    public class RoomStayRecord
    {
        public string booking_id { get; set; } = "";
        public string booking_guid { get; set; } = "";
        public string check_in { get; set; } = "";
        public string check_out { get; set; } = "";
        /// <summary>Optional HH:mm (or HH:mm:ss) for hourly / same-day stays.</summary>
        public string check_in_time { get; set; } = "";
        /// <summary>Optional HH:mm (or HH:mm:ss) for hourly / same-day stays.</summary>
        public string check_out_time { get; set; } = "";
        public int nights { get; set; }
        public int persons { get; set; }
        public RoomGuestData? guest { get; set; }
        public RoomPaymentData? payment { get; set; }
        public List<string> package_ids { get; set; } = [];
        /// <summary>Logged-in Appointza user who created the stay, when known.</summary>
        public long user_id { get; set; }
        /// <summary>
        /// Booking lifecycle (separate from room housekeeping status):
        /// reserved, confirmed, checked_in, checked_out, cancelled, no_show, modification_requested.
        /// </summary>
        public string status { get; set; } = "reserved";
        public string cancel_reason { get; set; } = "";
        public string modify_request_note { get; set; } = "";
        public string requested_check_in { get; set; } = "";
        public string requested_check_out { get; set; } = "";
        public string checked_in_at { get; set; } = "";
        public string checked_in_by { get; set; } = "";
        public string checked_out_at { get; set; } = "";
        public string checked_out_by { get; set; } = "";
        public string cancelled_at { get; set; } = "";
        public string cancelled_by { get; set; } = "";
        public string payment_method { get; set; } = "";
        public string notes { get; set; } = "";
        /// <summary>True after checkout/cancel/no-show. Stay is kept for history and no longer occupies the room.</summary>
        public bool closed { get; set; }
    }

    public class OrganisationRoomAdminCreateStayReq
    {
        public long organisation_id { get; set; }
        public long organisation_location_id { get; set; }
        public long room_id { get; set; }
        public string check_in { get; set; } = "";
        public string check_out { get; set; } = "";
        public string? check_in_time { get; set; }
        public string? check_out_time { get; set; }
        public int persons { get; set; } = 1;
        public string guest_name { get; set; } = "";
        public string guest_phone { get; set; } = "";
        public string? guest_email { get; set; }
        public string payment_status { get; set; } = "unpaid";
        public string payment_method { get; set; } = "";
        public decimal? paid_amount { get; set; }
        public string notes { get; set; } = "";
    }

    public class OrganisationRoomStayActionReq
    {
        public long organisation_id { get; set; }
        public long room_id { get; set; }
        public string booking_id { get; set; } = "";
        public string booking_guid { get; set; } = "";
        /// <summary>confirm | check_in | check_out | cancel | no_show | edit</summary>
        public string action { get; set; } = "";
        public string? cancel_reason { get; set; }
        public string? check_in { get; set; }
        public string? check_out { get; set; }
        public string? guest_name { get; set; }
        public string? guest_phone { get; set; }
        public string? guest_email { get; set; }
        public int? persons { get; set; }
    }

    public class RoomPaymentData
    {
        public decimal total { get; set; }
        public decimal paid { get; set; }
        public decimal balance { get; set; }
    }

    public class RoomCleaningAssignmentData
    {
        public long staff_id { get; set; }
        public string staff_name { get; set; } = "";
        public DateTime assigned_at { get; set; }
    }

    public class OrganisationRoomSelectReq
    {
        public long id { get; set; }
        public long organisation_id { get; set; }
        public long organisation_location_id { get; set; }
        public int skip { get; set; }
        public int take { get; set; }
    }

    public class OrganisationRoomDeleteReq
    {
        public long id { get; set; }
        public long organisation_id { get; set; }
    }

    public class OrganisationRoomStatusReq
    {
        public long organisation_id { get; set; }
        public long organisation_location_id { get; set; }
        public long? room_id { get; set; }
        public string? date { get; set; }
        /// <summary>yyyy-MM. Occupancy heatmap month; defaults to the month of <see cref="date"/>.</summary>
        public string? occupancy_month { get; set; }
    }

    public class OrganisationRoomStatusUpdateReq
    {
        public long id { get; set; }
        public long organisation_id { get; set; }
        public string status { get; set; } = "available";
        public string source { get; set; } = "api";
        public string notes { get; set; } = "";
    }

    public class OrganisationRoomIdReq
    {
        public long id { get; set; }
        public long organisation_id { get; set; }
        public string booking_id { get; set; } = "";
    }

    public class OrganisationRoomStatusEvent
    {
        public long id { get; set; }
        public long organisation_id { get; set; }
        public long organisation_location_id { get; set; }
        public long organisation_room_id { get; set; }
        public string booking_id { get; set; } = "";
        public string from_status { get; set; } = "";
        public string to_status { get; set; } = "";
        public string event_type { get; set; } = "";
        public long? changed_by_user_id { get; set; }
        public string changed_by_name { get; set; } = "";
        public string source { get; set; } = "api";
        public string notes { get; set; } = "";
        public DateTime occurred_at { get; set; }
        public DateTime created_at { get; set; }
    }

    public class OrganisationRoomStatusEventSelectReq
    {
        public long organisation_id { get; set; }
        public long organisation_room_id { get; set; }
        public string booking_id { get; set; } = "";
        public int limit { get; set; } = 50;
    }

    public class OrganisationRoomStatusBoardRes
    {
        public long organisation_id { get; set; }
        public string today { get; set; } = "";
        public string as_of { get; set; } = "";
        public long? selected_id { get; set; }
        public OrganisationRoom? selected_room { get; set; }
        public Dictionary<string, int> counts { get; set; } = new();
        /// <summary>Ready-to-render status chips (server-computed for as_of date).</summary>
        public List<OrganisationRoomStatusSummaryItem> status_summary { get; set; } = [];
        public List<OrganisationRoomStatusFloorGroup> floors { get; set; } = [];
        public List<OrganisationRoom> rooms { get; set; } = [];
        /// <summary>Busy room count per yyyy-MM-dd for the occupancy month. UI binds only.</summary>
        public Dictionary<string, int> occupancy_by_day { get; set; } = new();
        public int available_count { get; set; }
        public int occupied_count { get; set; }
        public int reserved_count { get; set; }
        public int checked_in_count { get; set; }
        public int cleaning_count { get; set; }
        public int maintenance_count { get; set; }
    }

    public class OrganisationRoomStatusSummaryItem
    {
        public string value { get; set; } = "";
        public string label { get; set; } = "";
        public int count { get; set; }
    }

    public class OrganisationRoomStatusFloorGroup
    {
        public int floor_number { get; set; }
        public string label { get; set; } = "";
        public List<OrganisationRoom> rooms { get; set; } = [];
    }
}
