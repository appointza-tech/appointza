using appointza.Models.Hospitality;
using appointza.Utils;
using System.Data.Common;

namespace appointza.Services
{
    /// <summary>
    /// Nearby places for stays, entered by hand by the owner for each location.
    /// Admin calls are scoped to the caller's organisation; the public read returns
    /// only visible, active places.
    /// </summary>
    public class OrganisationNearbyPlaceService
    {
        public const int MaxPlacesPerLocation = 60;

        public static readonly string[] Categories =
        [
            "attraction", "temple", "beach", "restaurant", "cafe", "shopping",
            "bus_stand", "railway_station", "airport", "hospital", "atm", "other",
        ];

        readonly IDbProvider dbprovider;
        readonly TenantAccessService tenantAccess;
        readonly RequestState requestState;

        public OrganisationNearbyPlaceService(
            IDbProvider dbprovider,
            TenantAccessService tenantAccess,
            RequestState requestState)
        {
            this.dbprovider = dbprovider;
            this.tenantAccess = tenantAccess;
            this.requestState = requestState;
        }

        public static string NormalizeCategory(string? category)
        {
            var value = (category ?? "").Trim().ToLowerInvariant().Replace(' ', '_').Replace('-', '_');
            return Categories.Contains(value) ? value : "other";
        }

        public static bool IsKnownCategory(string? category)
        {
            var value = (category ?? "").Trim().ToLowerInvariant().Replace(' ', '_').Replace('-', '_');
            return value.Length == 0 || Categories.Contains(value);
        }

        static string Clean(string? value, int max)
        {
            var text = (value ?? "").Trim();
            return text.Length > max ? text[..max] : text;
        }

        static string? CleanOptional(string? value, int max)
        {
            var text = Clean(value, max);
            return text.Length == 0 ? null : text;
        }

        /// <summary>Validates and normalises a save request. Throws ArgumentException on bad input.</summary>
        public static NearbyPlaceSaveReq NormalizeSave(NearbyPlaceSaveReq? req)
        {
            if (req == null)
                throw new ArgumentException("Nearby place is required.");
            if (req.organisationlocationid <= 0)
                throw new ArgumentException("organisationlocationid is required.");

            var name = Clean(req.name, 200);
            if (name.Length == 0)
                throw new ArgumentException("Place name is required.");
            if (!IsKnownCategory(req.category))
                throw new ArgumentException("Unknown category.");
            if (req.distance_km is < 0 or > 20000)
                throw new ArgumentException("Distance must be between 0 and 20000 km.");

            return new NearbyPlaceSaveReq
            {
                id = req.id,
                organisationlocationid = req.organisationlocationid,
                name = name,
                category = NormalizeCategory(req.category),
                distance_text = Clean(req.distance_text, 80),
                distance_km = req.distance_km,
                travel_time_text = CleanOptional(req.travel_time_text, 80),
                note = CleanOptional(req.note, 500),
                image_url = CleanOptional(req.image_url, 500),
                is_visible = req.is_visible,
            };
        }

        public static string CategoryLabel(string? category) => NormalizeCategory(category) switch
        {
            "attraction" => "Attraction",
            "temple" => "Temple",
            "beach" => "Beach",
            "restaurant" => "Restaurant",
            "cafe" => "Cafe",
            "shopping" => "Shopping",
            "bus_stand" => "Bus stand",
            "railway_station" => "Railway station",
            "airport" => "Airport",
            "hospital" => "Hospital",
            "atm" => "ATM",
            _ => "Other",
        };

        public static string CategoryIcon(string? category) => NormalizeCategory(category) switch
        {
            "attraction" => "\U0001F4F7",
            "temple" => "\U0001F6D5",
            "beach" => "\U0001F3D6\uFE0F",
            "restaurant" => "\U0001F37D\uFE0F",
            "cafe" => "\u2615",
            "shopping" => "\U0001F6CD\uFE0F",
            "bus_stand" => "\U0001F68C",
            "railway_station" => "\U0001F686",
            "airport" => "\u2708\uFE0F",
            "hospital" => "\U0001F3E5",
            "atm" => "\U0001F3E7",
            _ => "\U0001F4CD",
        };

        async Task<long> RequireOperatorOrgAsync()
        {
            var scope = await tenantAccess.GetAsync();
            scope.RequireOrgOperator();
            return scope.OrganisationId;
        }

        long ActorId() => CallerScope.ActorId(requestState.usercontext);

        static async Task<bool> LocationBelongsToOrgTransaction(IDb db, long organisationId, long locationId)
        {
            if (organisationId <= 0 || locationId <= 0) return false;
            var cmd = db.GetCommand(@"
                SELECT 1 FROM organisationlocation
                WHERE id = @locationid AND organisationid = @organisationid
                LIMIT 1");
            db.AddParameter(cmd, "locationid", DbTypes.Types.Long).Value = locationId;
            db.AddParameter(cmd, "organisationid", DbTypes.Types.Long).Value = organisationId;
            using var reader = await db.Execute(cmd);
            return await reader.ReadAsync();
        }

        static async Task EnsureLocationAsync(IDb db, long organisationId, long locationId)
        {
            if (locationId <= 0)
                throw new ArgumentException("organisationlocationid is required.");
            if (!await LocationBelongsToOrgTransaction(db, organisationId, locationId))
                throw new UnauthorizedAccessException("Unauthorized");
        }

        const string Columns = @"
            id, organisationid, organisationlocationid, name, category, distance_text, distance_km,
            travel_time_text, note, image_url, sort_order, is_visible, isactive";

        static OrganisationLocationNearbyPlace Map(DbDataReader reader) => new()
        {
            id = Convert.ToInt64(reader["id"]),
            organisationid = Convert.ToInt64(reader["organisationid"]),
            organisationlocationid = Convert.ToInt64(reader["organisationlocationid"]),
            name = reader["name"]?.ToString() ?? "",
            category = NormalizeCategory(reader["category"]?.ToString()),
            distance_text = reader["distance_text"] == DBNull.Value ? "" : reader["distance_text"]?.ToString() ?? "",
            distance_km = reader["distance_km"] == DBNull.Value ? null : Convert.ToDecimal(reader["distance_km"]),
            travel_time_text = reader["travel_time_text"] == DBNull.Value ? null : reader["travel_time_text"]?.ToString(),
            note = reader["note"] == DBNull.Value ? null : reader["note"]?.ToString(),
            image_url = reader["image_url"] == DBNull.Value ? null : reader["image_url"]?.ToString(),
            sort_order = reader["sort_order"] == DBNull.Value ? 0 : Convert.ToInt32(reader["sort_order"]),
            is_visible = reader["is_visible"] == DBNull.Value || Convert.ToBoolean(reader["is_visible"]),
            isactive = reader["isactive"] == DBNull.Value || Convert.ToBoolean(reader["isactive"]),
        };

        public const string MissingTableMessage =
            "Nearby places cannot be saved because the table needs to be created by running Database/migrations/create_organisation_location_nearby_place.sql.";

        public static bool IsMissingTable(Exception ex)
        {
            var pg = HospitalitySchemaBootstrap.FindPostgres(ex);
            return pg?.SqlState == Npgsql.PostgresErrorCodes.UndefinedTable
                && pg.MessageText.Contains("organisation_location_nearby_place", StringComparison.OrdinalIgnoreCase);
        }

        static bool IsUnavailable(Exception ex)
        {
            if (IsMissingTable(ex)) return true;
            var pg = HospitalitySchemaBootstrap.FindPostgres(ex);
            return pg?.SqlState == Npgsql.PostgresErrorCodes.InsufficientPrivilege
                && pg.MessageText.Contains("organisation_location_nearby_place", StringComparison.OrdinalIgnoreCase);
        }

        static async Task<List<OrganisationLocationNearbyPlace>> WriteAsync(
            Func<Task<List<OrganisationLocationNearbyPlace>>> action)
        {
            try
            {
                return await action();
            }
            catch (Exception ex) when (IsMissingTable(ex))
            {
                HospitalitySchemaBootstrap.NearbyUnavailable = true;
                HospitalitySchemaBootstrap.Log(
                    "Nearby places write failed. Error: " + HospitalitySchemaBootstrap.Describe(ex), ex);
                throw new NearbyPlacesUnavailableException(ex);
            }
        }

        public static List<HospitalityNearbyPlace> LegacyPlaces(OrganisationHospitalityProfile? profile) =>
            (profile?.nearby_places ?? [])
                .Where(p => p != null && !string.IsNullOrWhiteSpace(p.name))
                .ToList();

        public static List<PublicNearbyPlace> LegacyBookingFallback(OrganisationHospitalityProfile? profile) =>
            LegacyPlaces(profile)
                .Select((p, i) => new PublicNearbyPlace
                {
                    id = -(i + 1),
                    name = p.name,
                    category = NormalizeCategory(p.category),
                    distance_text = p.distance ?? "",
                    travel_time_text = p.travel_time,
                    note = p.note,
                    sort_order = i + 1,
                })
                .ToList();

        public static async Task<List<PublicNearbyPlace>> GetBookingLegacyFallbackTransaction(
            IDb db, OrganisationHospitalityProfile? profile, long organisationId, long locationId)
        {
            if (profile == null || LegacyPlaces(profile).Count == 0)
                return [];
            try
            {
                var (_, unavailable) = await SelectCoreTransaction(db, organisationId, locationId, visibleOnly: true);
                return unavailable ? LegacyBookingFallback(profile) : [];
            }
            catch (Exception ex)
            {
                // Nearby places are optional for booking; keep the booking page available.
                HospitalitySchemaBootstrap.Log(
                    "Booking nearby places could not be read. Error: " + HospitalitySchemaBootstrap.Describe(ex), ex);
                return LegacyBookingFallback(profile);
            }
        }

        /// <summary>Reads active places for a location. visibleOnly for public callers.</summary>
        public static async Task<List<OrganisationLocationNearbyPlace>> SelectTransaction(
            IDb db, long organisationId, long locationId, bool visibleOnly)
        {
            var (list, _) = await SelectCoreTransaction(db, organisationId, locationId, visibleOnly);
            return list;
        }

        static async Task<(List<OrganisationLocationNearbyPlace> List, bool Unavailable)> SelectCoreTransaction(
            IDb db, long organisationId, long locationId, bool visibleOnly)
        {
            await HospitalitySchemaBootstrap.EnsureSchemaTransaction(db);
            var sql = "SELECT " + Columns + @"
                FROM organisation_location_nearby_place
                WHERE organisationlocationid = @locationid AND isactive = TRUE";
            if (organisationId > 0)
                sql += " AND organisationid = @organisationid";
            if (visibleOnly)
                sql += " AND is_visible = TRUE";
            sql += " ORDER BY sort_order ASC, id ASC";

            var cmd = db.GetCommand(sql);
            db.AddParameter(cmd, "locationid", DbTypes.Types.Long).Value = locationId;
            if (organisationId > 0)
                db.AddParameter(cmd, "organisationid", DbTypes.Types.Long).Value = organisationId;

            var list = new List<OrganisationLocationNearbyPlace>();
            var savepoint = await HospitalitySchemaBootstrap.BeginSavepoint(db);
            try
            {
                using (var reader = await db.Execute(cmd))
                {
                    while (await reader.ReadAsync())
                        list.Add(Map(reader));
                }
                await HospitalitySchemaBootstrap.ReleaseSavepoint(db, savepoint);
                HospitalitySchemaBootstrap.NearbyUnavailable = false;
                return (list, false);
            }
            catch (Exception ex)
            {
                await HospitalitySchemaBootstrap.RollbackSavepoint(db, savepoint);
                if (!IsUnavailable(ex))
                    throw;
                HospitalitySchemaBootstrap.NearbyUnavailable = true;
                HospitalitySchemaBootstrap.Log(
                    "Nearby places are unavailable; using the organisation's existing nearby places. Error: "
                    + HospitalitySchemaBootstrap.Describe(ex), ex);
                return ([], true);
            }
        }

        static async Task<OrganisationLocationNearbyPlace?> GetOwnedTransaction(IDb db, long organisationId, long id)
        {
            var cmd = db.GetCommand("SELECT " + Columns + @"
                FROM organisation_location_nearby_place
                WHERE id = @id AND organisationid = @organisationid AND isactive = TRUE");
            db.AddParameter(cmd, "id", DbTypes.Types.Long).Value = id;
            db.AddParameter(cmd, "organisationid", DbTypes.Types.Long).Value = organisationId;
            using var reader = await db.Execute(cmd);
            return await reader.ReadAsync() ? Map(reader) : null;
        }

        static async Task TouchOrganisationTransaction(IDb db, long organisationId)
        {
            // Bump organisation.modifiedon so the public site HTML cache ETag changes.
            var cmd = db.GetCommand("UPDATE organisation SET modifiedon = @now WHERE id = @orgId");
            db.AddParameter(cmd, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(cmd, "orgId", DbTypes.Types.Long).Value = organisationId;
            await db.ExecuteNonQuery(cmd);
        }

        public async Task<List<OrganisationLocationNearbyPlace>> SelectForAdmin(NearbyPlaceSelectReq req)
        {
            var orgId = await RequireOperatorOrgAsync();
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await HospitalitySchemaBootstrap.EnsureSchemaTransaction(db);
            await EnsureLocationAsync(db, orgId, req?.organisationlocationid ?? 0);
            return await SelectTransaction(db, orgId, req!.organisationlocationid, visibleOnly: false);
        }

        public Task<List<OrganisationLocationNearbyPlace>> Save(NearbyPlaceSaveReq request) =>
            WriteAsync(() => SaveCore(request));

        async Task<List<OrganisationLocationNearbyPlace>> SaveCore(NearbyPlaceSaveReq request)
        {
            var orgId = await RequireOperatorOrgAsync();
            var req = NormalizeSave(request);
            var actor = ActorId();

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await HospitalitySchemaBootstrap.EnsureSchemaTransaction(db);
            await EnsureLocationAsync(db, orgId, req.organisationlocationid);

            if (req.id > 0)
            {
                var existing = await GetOwnedTransaction(db, orgId, req.id)
                    ?? throw new ArgumentException("Nearby place not found.");
                if (existing.organisationlocationid != req.organisationlocationid)
                    throw new ArgumentException("Nearby place belongs to another location.");

                var update = db.GetCommand(@"
                    UPDATE organisation_location_nearby_place
                    SET name = @name,
                        category = @category,
                        distance_text = @distance_text,
                        distance_km = @distance_km,
                        travel_time_text = @travel_time_text,
                        note = @note,
                        image_url = @image_url,
                        is_visible = @is_visible,
                        modifiedby = @actor,
                        modifiedon = (NOW() AT TIME ZONE 'UTC')
                    WHERE id = @id AND organisationid = @organisationid AND isactive = TRUE");
                db.AddParameter(update, "id", DbTypes.Types.Long).Value = req.id;
                AddPlaceParameters(db, update, req);
                db.AddParameter(update, "organisationid", DbTypes.Types.Long).Value = orgId;
                db.AddParameter(update, "actor", DbTypes.Types.Long).Value = actor;
                await db.ExecuteNonQuery(update);
            }
            else
            {
                var current = await SelectTransaction(db, orgId, req.organisationlocationid, visibleOnly: false);
                if (current.Count >= MaxPlacesPerLocation)
                    throw new ArgumentException($"You can add up to {MaxPlacesPerLocation} nearby places per location.");
                var nextOrder = current.Count == 0 ? 1 : current.Max(p => p.sort_order) + 1;

                var insert = db.GetCommand(@"
                    INSERT INTO organisation_location_nearby_place
                        (organisationid, organisationlocationid, name, category, distance_text, distance_km,
                         travel_time_text, note, image_url, sort_order, is_visible, isactive, createdby, modifiedby)
                    VALUES
                        (@organisationid, @locationid, @name, @category, @distance_text, @distance_km,
                         @travel_time_text, @note, @image_url, @sort_order, @is_visible, TRUE, @actor, @actor)");
                db.AddParameter(insert, "organisationid", DbTypes.Types.Long).Value = orgId;
                db.AddParameter(insert, "locationid", DbTypes.Types.Long).Value = req.organisationlocationid;
                AddPlaceParameters(db, insert, req);
                db.AddParameter(insert, "sort_order", DbTypes.Types.Integer).Value = nextOrder;
                db.AddParameter(insert, "actor", DbTypes.Types.Long).Value = actor;
                await db.ExecuteNonQuery(insert);
            }

            await TouchOrganisationTransaction(db, orgId);
            return await SelectTransaction(db, orgId, req.organisationlocationid, visibleOnly: false);
        }

        static void AddPlaceParameters(IDb db, DbCommand cmd, NearbyPlaceSaveReq req)
        {
            db.AddParameter(cmd, "name", DbTypes.Types.String).Value = req.name;
            db.AddParameter(cmd, "category", DbTypes.Types.String).Value = req.category;
            db.AddParameter(cmd, "distance_text", DbTypes.Types.String).Value = req.distance_text ?? "";
            db.AddParameter(cmd, "distance_km", DbTypes.Types.Decimal).Value =
                req.distance_km.HasValue ? req.distance_km.Value : DBNull.Value;
            db.AddParameter(cmd, "travel_time_text", DbTypes.Types.String).Value =
                req.travel_time_text == null ? DBNull.Value : req.travel_time_text;
            db.AddParameter(cmd, "note", DbTypes.Types.String).Value =
                req.note == null ? DBNull.Value : req.note;
            db.AddParameter(cmd, "image_url", DbTypes.Types.String).Value =
                req.image_url == null ? DBNull.Value : req.image_url;
            db.AddParameter(cmd, "is_visible", DbTypes.Types.Boolean).Value = req.is_visible;
        }

        public Task<List<OrganisationLocationNearbyPlace>> Delete(NearbyPlaceIdReq req) =>
            WriteAsync(() => DeleteCore(req));

        async Task<List<OrganisationLocationNearbyPlace>> DeleteCore(NearbyPlaceIdReq req)
        {
            var orgId = await RequireOperatorOrgAsync();
            if (req == null || req.id <= 0)
                throw new ArgumentException("Nearby place id is required.");

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await HospitalitySchemaBootstrap.EnsureSchemaTransaction(db);
            var existing = await GetOwnedTransaction(db, orgId, req.id)
                ?? throw new ArgumentException("Nearby place not found.");

            var cmd = db.GetCommand(@"
                UPDATE organisation_location_nearby_place
                SET isactive = FALSE, modifiedby = @actor, modifiedon = (NOW() AT TIME ZONE 'UTC')
                WHERE id = @id AND organisationid = @organisationid");
            db.AddParameter(cmd, "actor", DbTypes.Types.Long).Value = ActorId();
            db.AddParameter(cmd, "id", DbTypes.Types.Long).Value = req.id;
            db.AddParameter(cmd, "organisationid", DbTypes.Types.Long).Value = orgId;
            await db.ExecuteNonQuery(cmd);

            await TouchOrganisationTransaction(db, orgId);
            return await SelectTransaction(db, orgId, existing.organisationlocationid, visibleOnly: false);
        }

        public Task<List<OrganisationLocationNearbyPlace>> SetVisibility(NearbyPlaceVisibilityReq req) =>
            WriteAsync(() => SetVisibilityCore(req));

        async Task<List<OrganisationLocationNearbyPlace>> SetVisibilityCore(NearbyPlaceVisibilityReq req)
        {
            var orgId = await RequireOperatorOrgAsync();
            if (req == null || req.id <= 0)
                throw new ArgumentException("Nearby place id is required.");

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await HospitalitySchemaBootstrap.EnsureSchemaTransaction(db);
            var existing = await GetOwnedTransaction(db, orgId, req.id)
                ?? throw new ArgumentException("Nearby place not found.");

            var cmd = db.GetCommand(@"
                UPDATE organisation_location_nearby_place
                SET is_visible = @is_visible, modifiedby = @actor, modifiedon = (NOW() AT TIME ZONE 'UTC')
                WHERE id = @id AND organisationid = @organisationid AND isactive = TRUE");
            db.AddParameter(cmd, "is_visible", DbTypes.Types.Boolean).Value = req.is_visible;
            db.AddParameter(cmd, "actor", DbTypes.Types.Long).Value = ActorId();
            db.AddParameter(cmd, "id", DbTypes.Types.Long).Value = req.id;
            db.AddParameter(cmd, "organisationid", DbTypes.Types.Long).Value = orgId;
            await db.ExecuteNonQuery(cmd);

            await TouchOrganisationTransaction(db, orgId);
            return await SelectTransaction(db, orgId, existing.organisationlocationid, visibleOnly: false);
        }

        public Task<List<OrganisationLocationNearbyPlace>> Reorder(NearbyPlaceReorderReq req) =>
            WriteAsync(() => ReorderCore(req));

        async Task<List<OrganisationLocationNearbyPlace>> ReorderCore(NearbyPlaceReorderReq req)
        {
            var orgId = await RequireOperatorOrgAsync();
            if (req == null || req.organisationlocationid <= 0)
                throw new ArgumentException("organisationlocationid is required.");
            var ids = (req.ids ?? []).Where(id => id > 0).Distinct().ToList();
            if (ids.Count == 0)
                throw new ArgumentException("ids are required.");

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await HospitalitySchemaBootstrap.EnsureSchemaTransaction(db);
            await EnsureLocationAsync(db, orgId, req.organisationlocationid);

            var current = await SelectTransaction(db, orgId, req.organisationlocationid, visibleOnly: false);
            var known = current.Select(p => p.id).ToHashSet();
            if (ids.Any(id => !known.Contains(id)))
                throw new ArgumentException("One or more nearby places do not belong to this location.");

            // Places missing from the request keep their relative order after the listed ones.
            var ordered = ids.Concat(current.Select(p => p.id).Where(id => !ids.Contains(id))).ToList();
            var actor = ActorId();
            for (var i = 0; i < ordered.Count; i++)
            {
                var cmd = db.GetCommand(@"
                    UPDATE organisation_location_nearby_place
                    SET sort_order = @sort_order, modifiedby = @actor, modifiedon = (NOW() AT TIME ZONE 'UTC')
                    WHERE id = @id AND organisationid = @organisationid
                      AND organisationlocationid = @locationid AND isactive = TRUE");
                db.AddParameter(cmd, "sort_order", DbTypes.Types.Integer).Value = i + 1;
                db.AddParameter(cmd, "actor", DbTypes.Types.Long).Value = actor;
                db.AddParameter(cmd, "id", DbTypes.Types.Long).Value = ordered[i];
                db.AddParameter(cmd, "organisationid", DbTypes.Types.Long).Value = orgId;
                db.AddParameter(cmd, "locationid", DbTypes.Types.Long).Value = req.organisationlocationid;
                await db.ExecuteNonQuery(cmd);
            }

            await TouchOrganisationTransaction(db, orgId);
            return await SelectTransaction(db, orgId, req.organisationlocationid, visibleOnly: false);
        }

        /// <summary>Public: visible, active places for a location.</summary>
        public async Task<List<PublicNearbyPlace>> SelectPublic(long locationId, long organisationId = 0)
        {
            if (locationId <= 0)
                throw new ArgumentException("locationId is required.");

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var rows = await SelectTransaction(db, organisationId, locationId, visibleOnly: true);
            return rows.Select(ToPublic).ToList();
        }

        public static PublicNearbyPlace ToPublic(OrganisationLocationNearbyPlace p) => new()
        {
            id = p.id,
            name = p.name,
            category = p.category,
            distance_text = p.distance_text,
            distance_km = p.distance_km,
            travel_time_text = p.travel_time_text,
            note = p.note,
            image_url = p.image_url,
            sort_order = p.sort_order,
        };
    }
}

namespace appointza.Services
{
    public sealed class NearbyPlacesUnavailableException : Exception
    {
        public NearbyPlacesUnavailableException(Exception inner)
            : base(OrganisationNearbyPlaceService.MissingTableMessage, inner) { }
    }
}
