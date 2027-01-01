using appointza.FirebaseNotification.Services;
using appointza.Models.Hospitality;
using appointza.Utils;
using System.Data.Common;

namespace appointza.Services
{
    public class GuestHospitalityBookingService
    {
        readonly IDbProvider dbprovider;
        readonly OrganisationRoomService roomService;
        readonly OrganisationHospitalityContentService hospitalityContentService;
        readonly RequestState requeststate;
        readonly IBookingEmailSender bookingEmailSender;
        readonly BookingCrmEnquiryLinkService bookingCrmEnquiryLinkService;
        readonly ILogger<GuestHospitalityBookingService> logger;
        readonly FirebaseAdminNotificationService firebaseAdminNotificationService;

        /// <summary>
        /// Permanent / operational blocks only. Occupied/reserved/etc. are date-window conflicts,
        /// not a ban on booking other dates.
        /// </summary>
        static readonly HashSet<string> StructurallyBlockedStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            "maintenance", "blocked",
        };

        public GuestHospitalityBookingService(
            IDbProvider dbprovider,
            OrganisationRoomService roomService,
            OrganisationHospitalityContentService hospitalityContentService,
            RequestState requeststate,
            IBookingEmailSender bookingEmailSender,
            BookingCrmEnquiryLinkService bookingCrmEnquiryLinkService,
            ILogger<GuestHospitalityBookingService> logger,
            FirebaseAdminNotificationService firebaseAdminNotificationService)
        {
            this.dbprovider = dbprovider;
            this.roomService = roomService;
            this.hospitalityContentService = hospitalityContentService;
            this.requeststate = requeststate;
            this.bookingEmailSender = bookingEmailSender;
            this.bookingCrmEnquiryLinkService = bookingCrmEnquiryLinkService;
            this.logger = logger;
            this.firebaseAdminNotificationService = firebaseAdminNotificationService;
        }

        public async Task<object> Index(GuestHospitalityBookingIndexReq req)
        {
            ValidateScope(req.organisation_id, req.organisation_location_id);

            using IDb db = await dbprovider.GetDb();
            await db.Connect();

            var profile = await hospitalityContentService.GetProfileTransaction(db, req.organisation_id);
            var orgInfo = await GetOrganisationInfoTransaction(db, req.organisation_id);
            var locationInfo = await GetLocationInfoTransaction(db, req.organisation_location_id);

            var istToday = DateOnly.FromDateTime(IndiaClock.Today(DateTime.UtcNow));
            var resolvedCheckIn = req.check_in ?? istToday.AddDays(1).ToString("yyyy-MM-dd");
            var resolvedCheckOut = req.check_out ?? istToday.AddDays(2).ToString("yyyy-MM-dd");
            if (HospitalityBookingCalculator.TryParseDate(resolvedCheckIn, out var indexIn)
                && indexIn < istToday)
                throw new ArgumentException("Check-in date cannot be in the past.");

            var rooms = await GetBookableRoomsTransaction(
                db,
                req.organisation_id,
                req.organisation_location_id,
                resolvedCheckIn,
                resolvedCheckOut,
                req.check_in_time,
                req.check_out_time,
                profile);

            var packages = (profile.packages ?? []).Where(p => p != null && p.is_active).OrderBy(p => p.sort_order).ToList();
            var legacyNearby = await OrganisationNearbyPlaceService.GetBookingLegacyFallbackTransaction(
                db, profile, req.organisation_id, req.organisation_location_id);
            var selectedPackage = packages.FirstOrDefault(p => p.id == req.package_id);

            PublicBookableRoom? selectedRoom = null;
            if (!string.IsNullOrWhiteSpace(req.room_id))
                selectedRoom = rooms.FirstOrDefault(r => string.Equals(r.id, req.room_id, StringComparison.OrdinalIgnoreCase));

            var requestedAvailable = selectedRoom != null && selectedRoom.available_for_dates;

            return new
            {
                organisation = new
                {
                    id = req.organisation_id,
                    name = orgInfo,
                    location_id = req.organisation_location_id,
                    location_name = locationInfo,
                    booking_type = profile.booking_type,
                    minimum_hours = profile.minimum_hours,
                    check_in_time = NormalizeTimeDisplay(profile.checkin_time),
                    check_out_time = NormalizeTimeDisplay(profile.checkout_time),
                    overnight_time_mode = profile.overnight_time_mode,
                    cancellation_policy = profile.cancellation_policy,
                    payment_policy = profile.payment_policy,
                    packages = packages,
                    guest_services = (profile.guest_services ?? []).Where(s => s != null && s.is_active).OrderBy(s => s.sort_order).ToList(),
                },
                rooms,
                packages,
                legacy_nearby_places = legacyNearby,
                selected_room_id = selectedRoom?.id,
                selected_package_id = selectedPackage?.id,
                check_in = resolvedCheckIn,
                check_out = resolvedCheckOut,
                check_in_time = req.check_in_time,
                check_out_time = req.check_out_time,
                requested_room_id = req.room_id,
                requested_room_available = requestedAvailable,
            };
        }

        public async Task<HospitalityBookingQuote> Quote(GuestHospitalityBookingQuoteReq req)
        {
            ValidateScope(req.organisation_id, req.organisation_location_id);

            using IDb db = await dbprovider.GetDb();
            await db.Connect();

            var profile = await hospitalityContentService.GetProfileTransaction(db, req.organisation_id);
            var (checkIn, checkOut, checkInTime, checkOutTime, inDate, outDate) =
                NormalizeWindow(profile, req.check_in, req.check_out, req.check_in_time, req.check_out_time);
            EnsureStayStartsTodayOrLater(inDate);

            OrganisationRoom? room = null;
            if (!string.IsNullOrWhiteSpace(req.room_id))
            {
                if (!HasValidWindow(checkIn, checkOut, checkInTime, checkOutTime, profile, out var windowStart, out var windowEnd))
                    throw new ArgumentException("Check-out must be after check-in.");

                var allRooms = await roomService.SelectTransaction(db, new OrganisationRoomSelectReq
                {
                    organisation_id = req.organisation_id,
                    organisation_location_id = req.organisation_location_id,
                });
                var matched = allRooms.FirstOrDefault(r => RoomIdentifierMatches(r, req.room_id))
                    ?? throw new ArgumentException("Selected room was not found for this location.");
                if (!IsStructurallyBookable(matched))
                    throw new ArgumentException("This room is currently unavailable for bookings.");
                if (HasRoomConflict(matched, windowStart, windowEnd))
                    throw new ArgumentException(
                        "This room is not available for the selected dates. Please choose different dates.");
                room = matched;
            }

            return HospitalityBookingCalculator.Compute(
                inDate,
                outDate,
                req.persons,
                req.extra_beds,
                room,
                profile.packages,
                req.package_ids,
                profile.guest_services,
                req.guest_service_ids,
                checkInTime,
                checkOutTime,
                profile.booking_type,
                profile.minimum_hours);
        }

        public async Task<GuestHospitalityBookingResult> Create(GuestHospitalityBookingCreateReq req)
        {
            ValidateScope(req.organisation_id, req.organisation_location_id);

            if (string.IsNullOrWhiteSpace(req.guest_name))
                throw new ArgumentException("Guest name is required.");
            if (string.IsNullOrWhiteSpace(req.phone))
                throw new ArgumentException("Phone number is required.");

            var phoneDigits = new string(req.phone.Where(char.IsDigit).ToArray());
            if (phoneDigits.Length < 10)
                throw new ArgumentException("Enter a valid phone number.");

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await db.BeginTransaction();

            try
            {
                var profile = await hospitalityContentService.GetProfileTransaction(db, req.organisation_id);
                var (checkIn, checkOut, checkInTime, checkOutTime, inDate, outDate) =
                    NormalizeWindow(profile, req.check_in, req.check_out, req.check_in_time, req.check_out_time);
                EnsureStayStartsTodayOrLater(inDate);

                if (!HasValidWindow(checkIn, checkOut, checkInTime, checkOutTime, profile, out var windowStart, out var windowEnd))
                    throw new ArgumentException("Check-out must be after check-in.");

                var allRooms = await roomService.SelectTransaction(db, new OrganisationRoomSelectReq
                {
                    organisation_id = req.organisation_id,
                    organisation_location_id = req.organisation_location_id,
                });
                var target = allRooms.FirstOrDefault(r => RoomIdentifierMatches(r, req.room_id));
                if (target == null)
                    throw new ArgumentException(
                        "Selected room is not available for these dates. Choose different dates or another room.");

                // Acquire PostgreSQL FOR UPDATE row lock inside transaction so concurrent bookings serialize cleanly.
                var room = await roomService.GetByIdForUpdateTransaction(db, target.id, req.organisation_id);
                if (room == null || !IsStructurallyBookable(room) || HasRoomConflict(room, windowStart, windowEnd))
                    throw new ArgumentException(
                        "Selected room is not available for these dates. Choose different dates or another room.");

                var quote = HospitalityBookingCalculator.Compute(
                    inDate,
                    outDate,
                    req.persons,
                    req.extra_beds,
                    room,
                    profile.packages,
                    req.package_ids,
                    profile.guest_services,
                    req.guest_service_ids,
                    checkInTime,
                    checkOutTime,
                    profile.booking_type,
                    profile.minimum_hours);

                var bookingId = Guid.NewGuid().ToString("N");
                var bookingCode = await BookingReferenceGenerator.ReserveUniqueReferenceTransaction(
                    db,
                    bookingId,
                    req.organisation_id,
                    req.organisation_location_id,
                    target.id,
                    logger);

                var guest = new RoomGuestData
                {
                    name = req.guest_name.Trim(),
                    phone = req.phone.Trim(),
                    email = string.IsNullOrWhiteSpace(req.email) ? null : req.email.Trim(),
                };
                var payment = new RoomPaymentData
                {
                    total = quote.total,
                    paid = 0,
                    balance = quote.total,
                };

                var resolvedUserId = await HospitalityCustomerHelper.ResolveOrCreateCustomerUserIdTransaction(
                    db,
                    guest.name,
                    guest.phone,
                    guest.email,
                    req.organisation_location_id,
                    requeststate.usercontext?.userid ?? 0);

                var stays = RoomStayHistory.Collect(room);
                stays.Add(new RoomStayRecord
                {
                    booking_id = bookingCode,
                    booking_guid = bookingId,
                    check_in = checkIn,
                    check_out = checkOut,
                    check_in_time = checkInTime,
                    check_out_time = checkOutTime,
                    nights = quote.nights,
                    persons = req.persons,
                    guest = guest,
                    payment = payment,
                    package_ids = req.package_ids ?? [],
                    user_id = resolvedUserId,
                    status = "reserved",
                });
                if (RoomStayHistory.OverlapsAnyStay(room, inDate, outDate)
                    || RoomStayHistory.HasOverlappingOccupyingStays(stays))
                    throw new ArgumentException(
                        "Selected room is not available for these dates. Choose different dates or another room.");

                var hadReservedStatus = string.Equals(room.status, "reserved", StringComparison.OrdinalIgnoreCase);
                RoomStayHistory.ApplyToRoom(room, stays, OrganisationRoomService.ResolveOrgToday());
                room.status = RoomStayHistory.HasActiveBooking(room) && room.guest != null ? "reserved" : room.status;
                if (string.IsNullOrWhiteSpace(room.status))
                    room.status = "available";

                await roomService.UpdateTransaction(db, room);
                if (hadReservedStatus)
                {
                    await roomService.LogStayCreatedEventTransaction(
                        db,
                        room,
                        bookingCode,
                        "guest_booking",
                        $"Booked by {guest.name} ({checkIn} to {checkOut})");
                }

                string? adminEmail = null;
                try
                {
                    using var locCmd = db.GetCommand(
                        "SELECT email, name FROM organisationlocation WHERE id = @id LIMIT 1;");
                    db.AddParameter(locCmd, "id", DbTypes.Types.Long).Value = req.organisation_location_id;
                    using var locReader = await db.Execute(locCmd);
                    if (await locReader.ReadAsync())
                    {
                        adminEmail = locReader["email"]?.ToString()?.Trim();
                        if (string.IsNullOrWhiteSpace(adminEmail)) adminEmail = null;
                    }
                }
                catch { /* best-effort */ }

                string orgName = "";
                try
                {
                    using var orgCmd = db.GetCommand("SELECT name FROM organisation WHERE id = @id LIMIT 1;");
                    db.AddParameter(orgCmd, "id", DbTypes.Types.Long).Value = req.organisation_id;
                    using var orgReader = await db.Execute(orgCmd);
                    if (await orgReader.ReadAsync())
                        orgName = orgReader["name"]?.ToString() ?? "";
                }
                catch { /* best-effort */ }

                await bookingCrmEnquiryLinkService.LinkAfterBookingTransaction(
                    db,
                    req.organisation_id,
                    resolvedUserId,
                    guest.name,
                    guest.phone,
                    guest.email,
                    BookingCrmEnquiryLinkService.LeadSourceBooking);

                await db.CommitTransaction();

                // Push notifications to the guest (if they have an account) and the business.
                try
                {
                    var stayGuestName = string.IsNullOrWhiteSpace(guest.name) ? "A guest" : guest.name;
                    firebaseAdminNotificationService.QueueBookingPush(
                        resolvedUserId,
                        req.organisation_id,
                        "Stay booking received",
                        "New stay booking",
                        $"{stayGuestName} booked {room.room_name ?? room.room_number ?? "a room"} ({bookingCode}), {checkIn:dd MMM yyyy} to {checkOut:dd MMM yyyy}.",
                        "stay_booking",
                        new Dictionary<string, string> { { "booking_code", bookingCode ?? "" }, { "booking_id", bookingId.ToString() } });
                }
                catch (Exception pushEx)
                {
                    logger.LogWarning(pushEx, "Failed to queue stay booking push notification");
                }

                if (!string.IsNullOrWhiteSpace(guest.email) || !string.IsNullOrWhiteSpace(adminEmail))
                {
                    bookingEmailSender.QueueStayBooked(new BookingEmailPayload
                    {
                        OrganisationId = req.organisation_id,
                        OrganisationName = orgName,
                        ToEmail = guest.email ?? "",
                        GuestName = guest.name ?? "Guest",
                        Reference = bookingCode,
                        DatesSummary = $"{checkIn} {checkInTime} → {checkOut} {checkOutTime}".Trim(),
                        Amount = quote.total,
                        LocationName = room.room_name ?? room.room_number ?? "",
                    }, adminEmail);
                }

                return new GuestHospitalityBookingResult
                {
                    booking_code = bookingCode,
                    booking_id = bookingId,
                    room_number = room.room_number,
                    room_name = room.room_name,
                    quote = quote,
                    guest_name = guest.name,
                    check_in = checkIn,
                    check_out = checkOut,
                    check_in_time = checkInTime,
                    check_out_time = checkOutTime,
                    persons = req.persons,
                    extra_beds = req.extra_beds,
                };
            }
            catch
            {
                try { await db.RollbackTransaction(); } catch { }
                throw;
            }
        }

        public async Task<bool> CancelMine(GuestHospitalityBookingCancelReq req)
        {
            var ctx = requeststate.usercontext;
            if (ctx == null || ctx.userid <= 0)
                throw new UnauthorizedAccessException("Sign in to cancel a room booking.");

            var room = (await roomService.Select(new OrganisationRoomSelectReq
            {
                id = req.room_id,
                organisation_id = req.organisation_id,
            })).FirstOrDefault()
                ?? throw new InvalidOperationException("Room not found.");

            var email = (ctx.useremail ?? "").Trim().ToLowerInvariant();
            var phoneDigits = new string((ctx.usermobile ?? "").Where(char.IsDigit).ToArray());
            var phoneTail = phoneDigits.Length >= 10 ? phoneDigits[^10..] : phoneDigits;

            var stays = RoomStayHistory.Collect(room);
            var stay = stays.FirstOrDefault(s =>
                    (!string.IsNullOrWhiteSpace(req.booking_guid)
                        && string.Equals(s.booking_guid, req.booking_guid, StringComparison.OrdinalIgnoreCase))
                    || (!string.IsNullOrWhiteSpace(req.booking_id)
                        && string.Equals(s.booking_id, req.booking_id, StringComparison.OrdinalIgnoreCase)))
                ?? throw new InvalidOperationException("Booking not found.");

            if (!StayMatches(stay, ctx.userid, email, phoneTail))
                throw new UnauthorizedAccessException("You can only cancel your own bookings.");
            if (stay.closed || stay.status is "cancelled" or "checked_out" or "no_show")
                throw new InvalidOperationException("This booking is already closed.");

            var profile = await hospitalityContentService.GetProfile(req.organisation_id);
            if (!CanCancelByPolicy(stay, profile, out var policyMessage))
                throw new InvalidOperationException(policyMessage);

            return await roomService.UpdateStayAction(new OrganisationRoomStayActionReq
            {
                organisation_id = req.organisation_id,
                room_id = req.room_id,
                booking_id = stay.booking_id,
                booking_guid = stay.booking_guid,
                action = "cancel",
                cancel_reason = req.reason,
            });
        }

        public async Task<bool> RequestModifyMine(GuestHospitalityBookingModifyReq req)
        {
            var ctx = requeststate.usercontext;
            if (ctx == null || ctx.userid <= 0)
                throw new UnauthorizedAccessException("Sign in to request a booking change.");

            if (string.IsNullOrWhiteSpace(req.requested_check_in) || string.IsNullOrWhiteSpace(req.requested_check_out))
                throw new ArgumentException("Requested check-in and check-out dates are required.");

            var rooms = await roomService.Select(new OrganisationRoomSelectReq
            {
                id = req.room_id,
                organisation_id = req.organisation_id,
            });
            var room = rooms.FirstOrDefault()
                ?? throw new InvalidOperationException("Room not found.");

            var email = (ctx.useremail ?? "").Trim().ToLowerInvariant();
            var phoneDigits = new string((ctx.usermobile ?? "").Where(char.IsDigit).ToArray());
            var phoneTail = phoneDigits.Length >= 10 ? phoneDigits[^10..] : phoneDigits;

            var stays = RoomStayHistory.Collect(room);
            var stay = stays.FirstOrDefault(s =>
                    (!string.IsNullOrWhiteSpace(req.booking_guid)
                        && string.Equals(s.booking_guid, req.booking_guid, StringComparison.OrdinalIgnoreCase))
                    || (!string.IsNullOrWhiteSpace(req.booking_id)
                        && string.Equals(s.booking_id, req.booking_id, StringComparison.OrdinalIgnoreCase)))
                ?? throw new InvalidOperationException("Booking not found.");

            if (!StayMatches(stay, ctx.userid, email, phoneTail))
                throw new UnauthorizedAccessException("You can only modify your own bookings.");
            if (stay.closed)
                throw new InvalidOperationException("This booking is already closed.");

            stay.status = "modification_requested";
            stay.requested_check_in = req.requested_check_in.Trim();
            stay.requested_check_out = req.requested_check_out.Trim();
            stay.modify_request_note = (req.note ?? "").Trim();
            RoomStayHistory.ApplyToRoom(room, stays, DateOnly.FromDateTime(DateTime.Now));
            await roomService.Save(room);
            return true;
        }

        static bool CanCancelByPolicy(RoomStayRecord stay, OrganisationHospitalityProfile profile, out string message)
        {
            message = "";
            if (!RoomStayHistory.TryParseDate(stay.check_in, out var checkIn))
            {
                message = "Check-in date is invalid.";
                return false;
            }

            var checkInTime = TimeOnly.TryParse(profile.checkin_time, out var parsedTime)
                ? parsedTime
                : new TimeOnly(14, 0);
            var istNow = IndiaClock.Now(DateTime.UtcNow);
            var hoursUntil = (checkIn.ToDateTime(checkInTime) - istNow).TotalHours;
            if (profile.is_non_refundable == true)
            {
                message = "This booking is non-cancellable under the property policy.";
                return false;
            }
            // Prefer structured free_cancellation_hours when set; fall back to policy text for legacy properties.
            int freeWindowHours;
            if (profile.free_cancellation_hours.HasValue && profile.free_cancellation_hours.Value >= 0)
            {
                freeWindowHours = profile.free_cancellation_hours.Value;
            }
            else
            {
                freeWindowHours = 24;
                var policyText = (profile.cancellation_policy ?? "").ToLowerInvariant();
                if (policyText.Contains("48"))
                    freeWindowHours = 48;
                else if (policyText.Contains("12"))
                    freeWindowHours = 12;
                else if (policyText.Contains("non-refundable") || policyText.Contains("no cancellation"))
                {
                    message = "This booking is non-cancellable under the property policy.";
                    return false;
                }
            }

            if (hoursUntil < freeWindowHours)
            {
                message = $"Free cancellation ends {freeWindowHours} hours before check-in.";
                return false;
            }

            return true;
        }

        public async Task<List<GuestHospitalityBookingMineItem>> ListMine()
        {
            var ctx = requeststate.usercontext;
            if (ctx == null || ctx.userid <= 0)
                throw new UnauthorizedAccessException("Sign in to view your room bookings.");

            var email = (ctx.useremail ?? "").Trim().ToLowerInvariant();
            var phoneDigits = new string((ctx.usermobile ?? "").Where(char.IsDigit).ToArray());
            var phoneTail = phoneDigits.Length >= 10 ? phoneDigits[^10..] : phoneDigits;

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await HospitalitySchemaBootstrap.EnsureSchemaTransaction(db);

            var query = @"
                SELECT r.id, r.organisation_id, r.organisation_location_id, r.room_number, r.room_name,
                       r.room_type, r.status, r.booking, r.guest, r.payment,
                       COALESCE(o.name, 'Property') AS organisation_name,
                       COALESCE(ol.name, '') AS location_name,
                       COALESCE(ol.city, '') AS city,
                       COALESCE(ol.state, '') AS state
                FROM organisation_rooms r
                LEFT JOIN Organisation o ON o.id = r.organisation_id
                LEFT JOIN organisationlocation ol ON ol.id = r.organisation_location_id
                WHERE r.isactive = TRUE
                  AND (
                    (@phone_tail <> '' AND (
                      regexp_replace(COALESCE(r.guest->>'phone', ''), '[^0-9]', '', 'g') LIKE '%' || @phone_tail
                      OR regexp_replace(COALESCE(r.booking::text, ''), '[^0-9]', '', 'g') LIKE '%' || @phone_tail
                    ))
                    OR (@email <> '' AND (
                      lower(trim(COALESCE(r.guest->>'email', ''))) = @email
                      OR lower(r.booking::text) LIKE '%' || @email || '%'
                    ))
                    OR (@userid > 0 AND (
                      r.booking::text LIKE '%""user_id"":' || @userid_text || '%'
                      OR r.booking::text LIKE '%""user_id"": ' || @userid_text || '%'
                    ))
                  )";

            DbCommand command = db.GetCommand(query);
            db.AddParameter(command, "phone_tail", DbTypes.Types.String).Value = phoneTail;
            db.AddParameter(command, "email", DbTypes.Types.String).Value = email;
            db.AddParameter(command, "userid", DbTypes.Types.Long).Value = ctx.userid;
            db.AddParameter(command, "userid_text", DbTypes.Types.String).Value = ctx.userid.ToString();

            var items = new List<GuestHospitalityBookingMineItem>();
            using (DbDataReader reader = await db.Execute(command))
            {
                while (await reader.ReadAsync())
                {
                    var room = new OrganisationRoom
                    {
                        id = Convert.ToInt64(reader["id"]),
                        organisation_id = Convert.ToInt64(reader["organisation_id"]),
                        organisation_location_id = Convert.ToInt64(reader["organisation_location_id"]),
                        room_number = reader["room_number"]?.ToString() ?? "",
                        room_name = reader["room_name"]?.ToString() ?? "",
                        room_type = reader["room_type"]?.ToString() ?? "",
                        status = reader["status"]?.ToString() ?? "",
                    };
                    room.booking_json = reader["booking"] == DBNull.Value ? "null" : reader["booking"].ToString() ?? "null";
                    room.guest_json = reader["guest"] == DBNull.Value ? "null" : reader["guest"].ToString() ?? "null";
                    room.payment_json = reader["payment"] == DBNull.Value ? "null" : reader["payment"].ToString() ?? "null";

                    var orgName = reader["organisation_name"]?.ToString() ?? "Property";
                    var locationName = reader["location_name"]?.ToString() ?? "";
                    var city = reader["city"]?.ToString() ?? "";
                    var state = reader["state"]?.ToString() ?? "";

                    var stays = RoomStayHistory.Collect(room);
                    if (stays.Count == 0 && StayGuestMatches(room.guest, email, phoneTail))
                    {
                        stays.Add(new RoomStayRecord
                        {
                            booking_id = room.booking?.booking_id ?? "",
                            check_in = room.booking?.check_in ?? "",
                            check_out = room.booking?.check_out ?? "",
                            nights = room.booking?.nights ?? 0,
                            guest = room.guest,
                            payment = room.payment,
                            user_id = ctx.userid,
                        });
                    }

                    var orgToday = OrganisationRoomService.ResolveOrgToday();
                    foreach (var stay in stays)
                    {
                        if (!StayMatches(stay, ctx.userid, email, phoneTail))
                            continue;

                        items.Add(ToMineItem(room, stay, orgName, locationName, city, state, orgToday));
                    }
                }
            }

            var profiles = new Dictionary<long, OrganisationHospitalityProfile>();
            foreach (var orgId in items.Select(i => i.organisation_id).Distinct())
            {
                try
                {
                    profiles[orgId] = await hospitalityContentService.GetProfile(orgId);
                }
                catch
                {
                    profiles[orgId] = new OrganisationHospitalityProfile { organisation_id = orgId };
                }
            }

            foreach (var item in items)
            {
                if (!profiles.TryGetValue(item.organisation_id, out var profile))
                    continue;
                item.payment_policy = profile.payment_policy ?? "";
                item.cancellation_policy = profile.cancellation_policy ?? "";
                item.pay_at_property = IsPayAtProperty(profile.payment_policy);
                item.can_cancel = !item.closed
                    && item.status is not ("cancelled" or "checked_out" or "no_show" or "checked_in")
                    && CanCancelByPolicy(
                        new RoomStayRecord { check_in = item.check_in, closed = item.closed, status = item.status },
                        profile,
                        out _);
            }

            return items
                .GroupBy(i => string.IsNullOrWhiteSpace(i.booking_guid) ? $"{i.room_id}:{i.booking_id}:{i.check_in}" : i.booking_guid)
                .Select(g => g.First())
                .OrderByDescending(i => i.check_in)
                .ThenByDescending(i => i.booking_id)
                .ToList();
        }

        static bool IsPayAtProperty(string? policy)
        {
            var text = (policy ?? "").Trim().ToLowerInvariant();
            return text.Contains("pay at property")
                || text.Contains("pay at hotel")
                || text.Contains("pay on arrival")
                || text.Contains("pay later")
                || text == "property";
        }

        static bool StayMatches(RoomStayRecord stay, long userId, string email, string phoneTail)
        {
            if (userId > 0 && stay.user_id == userId)
                return true;
            return StayGuestMatches(stay.guest, email, phoneTail);
        }

        static bool StayGuestMatches(RoomGuestData? guest, string email, string phoneTail)
        {
            if (guest == null)
                return false;
            if (!string.IsNullOrEmpty(email)
                && string.Equals((guest.email ?? "").Trim(), email, StringComparison.OrdinalIgnoreCase))
                return true;
            var digits = new string((guest.phone ?? "").Where(char.IsDigit).ToArray());
            if (phoneTail.Length >= 10 && digits.Length >= 10 && digits.EndsWith(phoneTail, StringComparison.Ordinal))
                return true;
            if (phoneTail.Length is > 0 and < 10 && digits == phoneTail)
                return true;
            return false;
        }

        static GuestHospitalityBookingMineItem ToMineItem(
            OrganisationRoom room,
            RoomStayRecord stay,
            string orgName,
            string locationName,
            string city,
            string state,
            DateOnly orgToday)
        {
            var guest = stay.guest ?? room.guest;
            var payment = stay.payment ?? room.payment;
            var stayClosed = stay.closed;
            var stayStatus = (stay.status ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(stayStatus))
            {
                stayStatus = stayClosed
                    ? "checked_out"
                    : !string.IsNullOrWhiteSpace(stay.checked_in_at) ? "checked_in" : "reserved";
            }

            if (!stayClosed
                && stayStatus is not ("cancelled" or "checked_out" or "no_show" or "checked_in" or "occupied")
                && RoomStayHistory.TryParseDate(stay.check_out, out var outDate)
                && outDate < orgToday)
            {
                stayStatus = "no_show";
                stayClosed = true;
            }

            return new GuestHospitalityBookingMineItem
            {
                booking_id = stay.booking_id,
                booking_guid = stay.booking_guid,
                organisation_id = room.organisation_id,
                organisation_location_id = room.organisation_location_id,
                organisation_name = orgName,
                location_name = locationName,
                city = city,
                state = state,
                room_id = room.id,
                room_number = room.room_number,
                room_name = room.room_name,
                room_type = room.room_type,
                guest_name = guest?.name ?? "",
                phone = guest?.phone ?? "",
                email = guest?.email ?? "",
                check_in = stay.check_in,
                check_out = stay.check_out,
                nights = stay.nights,
                persons = stay.persons,
                closed = stayClosed,
                status = stayStatus,
                total = payment?.total ?? 0,
                paid = payment?.paid ?? 0,
                balance = payment?.balance ?? Math.Max(0, (payment?.total ?? 0) - (payment?.paid ?? 0)),
                requested_check_in = stay.requested_check_in ?? "",
                requested_check_out = stay.requested_check_out ?? "",
                modify_request_note = stay.modify_request_note ?? "",
            };
        }

        async Task<List<PublicBookableRoom>> GetBookableRoomsTransaction(
            IDb db,
            long organisationId,
            long locationId,
            string checkIn,
            string checkOut,
            string? checkInTime,
            string? checkOutTime,
            OrganisationHospitalityProfile profile)
        {
            if (!HasValidWindow(checkIn, checkOut, checkInTime, checkOutTime, profile, out var windowStart, out var windowEnd))
                return [];

            var allRooms = await roomService.SelectTransaction(db, new OrganisationRoomSelectReq
            {
                organisation_id = organisationId,
                organisation_location_id = locationId,
            });

            return allRooms
                .Where(IsStructurallyBookable)
                .OrderBy(r => r.floor_number)
                .ThenBy(r => r.room_number)
                .Select(r =>
                {
                    var pub = ToPublicRoom(r);
                    pub.available_for_dates = !HasRoomConflict(r, windowStart, windowEnd);
                    return pub;
                })
                .ToList();
        }

        async Task<OrganisationRoom?> TryGetBookableRoom(
            long organisationId,
            long locationId,
            string? roomId,
            string checkIn,
            string checkOut,
            string checkInTime,
            string checkOutTime,
            OrganisationHospitalityProfile profile)
        {
            if (string.IsNullOrWhiteSpace(roomId))
                return null;

            if (!HasValidWindow(checkIn, checkOut, checkInTime, checkOutTime, profile, out var windowStart, out var windowEnd))
                return null;

            var allRooms = await roomService.Select(new OrganisationRoomSelectReq
            {
                organisation_id = organisationId,
                organisation_location_id = locationId,
            });

            var room = allRooms.FirstOrDefault(r => RoomIdentifierMatches(r, roomId));
            if (room == null || !IsStructurallyBookable(room))
                return null;

            if (HasRoomConflict(room, windowStart, windowEnd))
                return null;

            return room;
        }

        static bool IsStructurallyBookable(OrganisationRoom room) =>
            room.isactive && !StructurallyBlockedStatuses.Contains(room.status ?? "");

        /// <summary>
        /// Blocks when the requested datetime window overlaps an occupying stay.
        /// Hourly/same-day uses precise time ranges; overnight uses night coverage plus housekeeping.
        /// </summary>
        static bool HasRoomConflict(OrganisationRoom room, DateTime windowStart, DateTime windowEnd)
        {
            if (windowEnd <= windowStart)
                return true;

            if (RoomStayHistory.OverlapsAnyStayWindow(room, windowStart, windowEnd))
                return true;

            var requestStart = DateOnly.FromDateTime(windowStart);
            var requestEnd = DateOnly.FromDateTime(windowEnd);

            // Hourly same calendar day — also respect housekeeping for that day.
            if (requestEnd <= requestStart)
                return !IsDayAvailableForGuestIgnoringStayWindows(room, requestStart);

            // Overnight nights: [check-in date, check-out date) housekeeping only
            // (stay windows already checked above).
            for (var day = requestStart; day < requestEnd; day = day.AddDays(1))
            {
                if (!IsDayAvailableForGuestIgnoringStayWindows(room, day))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Housekeeping / structural day availability without re-checking stay date windows
        /// (those are handled by <see cref="RoomStayHistory.OverlapsAnyStayWindow"/>).
        /// </summary>
        static bool IsDayAvailableForGuestIgnoringStayWindows(OrganisationRoom room, DateOnly day)
        {
            var status = (room.status ?? "").Trim().ToLowerInvariant();

            if (status is "maintenance" or "blocked")
                return false;
            if (status == "cleaning")
            {
                var todayIst = OrganisationRoomService.ResolveOrgToday();
                if (day <= todayIst)
                    return false;
            }

            if (RoomStayHistory.HasAnyStay(room))
                return true;

            var today = OrganisationRoomService.ResolveOrgToday();
            if (day != today)
                return true;

            return status is not ("occupied" or "reserved" or "checkout_pending" or "hold");
        }

        /// <summary>
        /// Mirrors appointza-ui-canvas getRoomAvailabilityState → "Available".
        /// </summary>
        static bool IsDayAvailableForGuest(OrganisationRoom room, DateOnly day)
        {
            var status = (room.status ?? "").Trim().ToLowerInvariant();

            if (status is "maintenance" or "blocked")
                return false;
            if (status == "cleaning")
                return false;

            if (RoomStayHistory.HasAnyStay(room))
            {
                if (RoomStayHistory.AnyStayCoversDay(room, day))
                    return false;

                // Org board: checkout morning still occupied / check-out pending
                if (RoomStayHistory.AnyStayOnCheckoutMorning(room, day) &&
                    status is "occupied" or "checkout_pending")
                    return false;

                return true;
            }

            // No valid stay dates — status only affects "today" (same as org UI).
            var today = DateOnly.FromDateTime(DateTime.Now);
            if (day != today)
                return true;

            return status is not ("occupied" or "reserved" or "checkout_pending" or "hold");
        }

        static bool HasValidWindow(
            string checkIn,
            string checkOut,
            string? checkInTime,
            string? checkOutTime,
            OrganisationHospitalityProfile profile,
            out DateTime windowStart,
            out DateTime windowEnd)
        {
            windowStart = default;
            windowEnd = default;

            if (!HospitalityBookingCalculator.TryParseDate(checkIn, out var inDate) ||
                !HospitalityBookingCalculator.TryParseDate(checkOut, out var outDate))
                return false;

            var hourly = string.Equals(profile.booking_type, "hourly", StringComparison.OrdinalIgnoreCase);
            var resolvedCheckInTime = HospitalityBookingTimeHelper.Resolve(
                checkInTime,
                NormalizeTimeDisplay(profile.checkin_time));
            var resolvedCheckOutTime = HospitalityBookingTimeHelper.Resolve(
                checkOutTime,
                NormalizeTimeDisplay(profile.checkout_time));

            if (hourly && outDate < inDate)
                outDate = inDate;

            var inTime = HospitalityBookingTimeHelper.ParseTimeOrDefault(resolvedCheckInTime);
            var outTime = HospitalityBookingTimeHelper.ParseTimeOrDefault(resolvedCheckOutTime);
            windowStart = inDate.ToDateTime(inTime);
            windowEnd = outDate.ToDateTime(outTime);
            return windowEnd > windowStart;
        }

        static (string checkIn, string checkOut, string checkInTime, string checkOutTime, DateOnly inDate, DateOnly outDate)
            NormalizeWindow(
                OrganisationHospitalityProfile profile,
                string checkIn,
                string checkOut,
                string? checkInTime,
                string? checkOutTime)
        {
            var hourly = string.Equals(profile.booking_type, "hourly", StringComparison.OrdinalIgnoreCase);
            string resolvedCheckInTime;
            string resolvedCheckOutTime;

            if (hourly)
            {
                if (string.IsNullOrWhiteSpace(checkOut))
                    checkOut = checkIn;
                resolvedCheckInTime = HospitalityBookingTimeHelper.Resolve(checkInTime, "14:00");
                resolvedCheckOutTime = HospitalityBookingTimeHelper.Resolve(checkOutTime, "17:00");
            }
            else
            {
                var fixedTimes = !string.Equals(profile.overnight_time_mode, "dynamic", StringComparison.OrdinalIgnoreCase);
                resolvedCheckInTime = fixedTimes
                    ? HospitalityBookingTimeHelper.Resolve(null, NormalizeTimeDisplay(profile.checkin_time))
                    : HospitalityBookingTimeHelper.Resolve(checkInTime, NormalizeTimeDisplay(profile.checkin_time));
                resolvedCheckOutTime = fixedTimes
                    ? HospitalityBookingTimeHelper.Resolve(null, NormalizeTimeDisplay(profile.checkout_time))
                    : HospitalityBookingTimeHelper.Resolve(checkOutTime, NormalizeTimeDisplay(profile.checkout_time));
            }

            if (!HospitalityBookingCalculator.TryParseDate(checkIn, out var inDate) ||
                !HospitalityBookingCalculator.TryParseDate(checkOut, out var outDate))
            {
                throw new ArgumentException(
                    hourly
                        ? "Enter a valid booking date."
                        : "Enter valid check-in and check-out dates.");
            }

            if (hourly && outDate < inDate)
                outDate = inDate;

            return (
                inDate.ToString("yyyy-MM-dd"),
                outDate.ToString("yyyy-MM-dd"),
                resolvedCheckInTime,
                resolvedCheckOutTime,
                inDate,
                outDate);
        }

        static void EnsureStayStartsTodayOrLater(DateOnly checkIn)
        {
            var today = DateOnly.FromDateTime(IndiaClock.Today(DateTime.UtcNow));
            if (checkIn < today)
                throw new ArgumentException("Check-in date cannot be in the past.");
        }

        static PublicBookableRoom ToPublicRoom(OrganisationRoom? room)
        {
            room ??= new OrganisationRoom();
            var photos = appointza.Utils.RoomPhotoTemplate.Collect(room);
            return new PublicBookableRoom
            {
            id = ResolveRoomCode(room),
            room_number = room.room_number,
            room_name = room.room_name,
            room_type = room.room_type,
            floor_number = room.floor_number,
            capacity = room.capacity ?? new RoomCapacityData(),
            pricing = room.pricing ?? new RoomPricingData(),
            amenities = room.amenities ?? [],
            main_photo = photos.FirstOrDefault(p => appointza.Utils.RoomPhotoTemplate.Url(p, "").Length > 0)
                ?? photos.FirstOrDefault() ?? "",
            gallery_photos = (room.gallery_photos ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).ToList(),
            image_url = appointza.Utils.RoomPhotoTemplate.FirstUrl(room, ""),
            };
        }

        static string ResolveRoomCode(OrganisationRoom room)
        {
            if (!string.IsNullOrWhiteSpace(room.booking_rules?.room_code))
                return room.booking_rules.room_code.Trim();
            var slug = room.room_number.Trim().ToLowerInvariant().Replace(' ', '-');
            return string.IsNullOrWhiteSpace(slug) ? $"room-{room.id}" : $"room-{slug}";
        }

        public static bool RoomIdentifierMatches(OrganisationRoom room, string roomId)
        {
            var target = (roomId ?? "").Trim();
            if (string.IsNullOrEmpty(target))
                return false;
            if (long.TryParse(target, out var numericId) && numericId > 0 && room.id == numericId)
                return true;
            if (string.Equals(ResolveRoomCode(room), target, StringComparison.OrdinalIgnoreCase))
                return true;
            return !string.IsNullOrWhiteSpace(room.room_number)
                && string.Equals(room.room_number.Trim(), target, StringComparison.OrdinalIgnoreCase);
        }


        static void ValidateScope(long organisationId, long locationId)
        {
            if (organisationId <= 0)
                throw new ArgumentException("organisation_id is required.");
            if (locationId <= 0)
                throw new ArgumentException("organisation_location_id is required.");
        }

        static string NormalizeTimeDisplay(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "14:00";
            if (TimeOnly.TryParse(value.Trim(), out var time))
                return time.ToString("HH:mm");
            return value.Trim();
        }

        async Task<string> GetOrganisationInfoTransaction(IDb db, long organisationId)
        {
            DbCommand command = db.GetCommand(@"
                SELECT name FROM Organisation
                WHERE id = @id AND isactive = true
                LIMIT 1");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = organisationId;

            using DbDataReader reader = await db.Execute(command);
            if (await reader.ReadAsync())
                return reader["name"]?.ToString() ?? "Property";

            return "Property";
        }

        async Task<string> GetLocationInfoTransaction(IDb db, long locationId)
        {
            DbCommand command = db.GetCommand(@"
                SELECT name FROM organisationlocation
                WHERE id = @id AND isactive = true
                LIMIT 1");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = locationId;

            using DbDataReader reader = await db.Execute(command);
            if (await reader.ReadAsync())
                return reader["name"]?.ToString() ?? "Location";

            return "Location";
        }
    }
}
