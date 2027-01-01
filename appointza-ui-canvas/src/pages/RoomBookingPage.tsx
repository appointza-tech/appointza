import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { zodResolver } from "@hookform/resolvers/zod";
import { AlertCircle, ArrowLeft, Loader2, Minus, Plus, Users } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { useToast } from "@/hooks/use-toast";
import { extractErrorReason, setAnalyticsContext, track } from "@/lib/analytics";
import {
  GuestHospitalityBookingService,
  type HospitalityBookingQuote,
} from "@/services/guestHospitalityBooking.service";
import { parseRoomBookingSearchParams } from "@/utils/roomBookingLinks.util";
import { formatRoomTypeLabel } from "@/utils/roomAmenities.util";
import { formatRoomPricingRateSummary } from "@/utils/roomBooking.util";
import { formatAppointzaInr } from "@/utils/appointzaFormatters";
import { useAuth } from "@/contexts/AuthContext";
import { NearbyPlacesSection } from "@/components/public/NearbyPlacesSection";
import { RoomPhotos } from "@/components/public/RoomPhotos";
import { cn } from "@/lib/utils";
import { collectRoomPhotos, roomPhotoName } from "@/utils/roomPhotos.util";
import {
  getCurrentAppPath,
  redirectToLogin,
} from "@/utils/authNavigation.util";

function todayIsoLocal(): string {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

function addDaysIso(iso: string, days: number): string {
  const d = new Date(`${iso}T12:00:00`);
  d.setDate(d.getDate() + days);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

const schema = z
  .object({
    roomId: z.string().optional().default(""),
    checkIn: z.string().min(1, "Check-in date is required"),
    checkOut: z.string().min(1, "Check-out date is required"),
    checkInTime: z.string().min(1),
    checkOutTime: z.string().min(1),
    guestName: z.string().min(1, "Guest name is required"),
    guestPhone: z.string().min(1, "Phone number is required"),
    guestEmail: z.string().email().optional().or(z.literal("")),
    persons: z.coerce.number().min(1).default(2),
  })
  .refine(
    (data) => {
      const start = new Date(`${data.checkIn}T${data.checkInTime}`);
      const end = new Date(`${data.checkOut}T${data.checkOutTime}`);
      return !Number.isNaN(start.getTime()) && !Number.isNaN(end.getTime()) && end > start;
    },
    { message: "Check-out must be after check-in.", path: ["checkOut"] },
  );

type BookingForm = z.infer<typeof schema>;

type PublicRoom = {
  id: string;
  room_number: string;
  room_name: string;
  room_type: string;
  capacity?: { total_guests?: number; extra_beds_allowed?: number };
  pricing?: { price_per_night?: number; weekend_price?: number; price_per_hour?: number };
  main_photo?: string;
  gallery_photos?: string[];
  available_for_dates?: boolean;
};

function pickRecord(value: unknown): Record<string, unknown> {
  return value && typeof value === "object" ? (value as Record<string, unknown>) : {};
}

function pickStr(obj: Record<string, unknown>, ...keys: string[]): string {
  for (const key of keys) {
    const val = obj[key];
    if (val !== undefined && val !== null) return String(val);
  }
  return "";
}

function pickNum(obj: Record<string, unknown>, ...keys: string[]): number {
  for (const key of keys) {
    const val = obj[key];
    if (val !== undefined && val !== null && val !== "") return Number(val);
  }
  return 0;
}

function formatInr(amount: number) {
  return formatAppointzaInr(amount);
}

function normalizeTime(value: string, fallback: string): string {
  const trimmed = (value || fallback).trim();
  if (/^\d{2}:\d{2}$/.test(trimmed)) return trimmed;
  if (/^\d{2}:\d{2}:\d{2}$/.test(trimmed)) return trimmed.slice(0, 5);
  return fallback;
}

const nativeSelectClass =
  "flex h-11 w-full rounded-md border border-input bg-background px-3 py-2 text-base sm:h-10 sm:text-sm ring-offset-background focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2";

export default function RoomBookingPage() {
  const [searchParams] = useSearchParams();
  const parsed = useMemo(() => parseRoomBookingSearchParams(searchParams), [searchParams]);
  const bookingService = useMemo(() => new GuestHospitalityBookingService(), []);
  const { toast } = useToast();
  const { isAuthenticated, authReady, user, mobile } = useAuth();

  const [quote, setQuote] = useState<HospitalityBookingQuote | null>(null);
  const [quoteLoading, setQuoteLoading] = useState(false);
  const [quoteError, setQuoteError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [extraBeds, setExtraBeds] = useState(0);
  const [confirmed, setConfirmed] = useState<{
    bookingCode?: string;
    total?: number;
    checkIn?: string;
    checkOut?: string;
    roomLabel?: string;
    persons?: number;
    paymentPolicy?: string;
  } | null>(null);

  const scopeReady = parsed.organisationId > 0 && parsed.organisationLocationId > 0;
  const preferredRoomId = (parsed.roomId || "").trim();
  const preferredPackageId = (parsed.packageId || "").trim();

  const form = useForm<BookingForm>({
    resolver: zodResolver(schema),
    defaultValues: {
      roomId: "",
      checkIn: parsed.checkIn || "",
      checkOut: parsed.checkOut || "",
      checkInTime: parsed.checkInTime || "14:00",
      checkOutTime: parsed.checkOutTime || "11:00",
      guestName: "",
      guestPhone: "",
      guestEmail: "",
      persons: 2,
    },
  });

  const roomId = form.watch("roomId");
  const checkIn = form.watch("checkIn");
  const checkOut = form.watch("checkOut");
  const checkInTime = form.watch("checkInTime");
  const checkOutTime = form.watch("checkOutTime");
  const persons = form.watch("persons");

  const datesReady = useMemo(() => {
    if (!checkIn || !checkOut) return false;
    // Overnight: date-only readiness (policy times applied later). Hourly: include times.
    if (checkOut > checkIn) return true;
    const start = new Date(`${checkIn}T${checkInTime || "14:00"}`);
    const end = new Date(`${checkOut}T${checkOutTime || "11:00"}`);
    return !Number.isNaN(start.getTime()) && !Number.isNaN(end.getTime()) && end > start;
  }, [checkIn, checkOut, checkInTime, checkOutTime]);

  useEffect(() => {
    if (!user) return;
    const name =
      [user.firstname, user.lastname].filter(Boolean).join(" ").trim() ||
      user.username ||
      "";
    if (name && !form.getValues("guestName")) {
      form.setValue("guestName", name);
    }
    const phone = (user.mobile || mobile || "").trim();
    if (phone && !form.getValues("guestPhone")) {
      form.setValue("guestPhone", phone);
    }
    if (user.email && !form.getValues("guestEmail")) {
      form.setValue("guestEmail", user.email);
    }
  }, [user, mobile, form]);

  const hasInitialDates = Boolean(parsed.checkIn && parsed.checkOut);

  // Property / policy bootstrap (skip extra request if URL already supplied stay dates).
  const {
    data: bootstrapData,
    isLoading: bootstrapLoading,
    error: bootstrapError,
  } = useQuery({
    queryKey: ["room-booking-bootstrap", parsed.organisationId, parsed.organisationLocationId],
    enabled: scopeReady && !hasInitialDates,
    queryFn: () =>
      bookingService.index({
        organisationId: parsed.organisationId,
        organisationLocationId: parsed.organisationLocationId,
        packageId: parsed.packageId || undefined,
      }),
  });

  const bootstrapOrg = useMemo(() => {
    const page = pickRecord(bootstrapData);
    return pickRecord(page.organisation);
  }, [bootstrapData]);
  const initialHourly =
    pickStr(bootstrapOrg, "booking_type", "bookingType").toLowerCase() === "hourly";
  const initialCheckInTime = normalizeTime(
    pickStr(bootstrapOrg, "check_in_time", "checkInTime"),
    "14:00",
  );
  const initialCheckOutTime = normalizeTime(
    pickStr(bootstrapOrg, "check_out_time", "checkOutTime"),
    "11:00",
  );

  // Rooms for the selected stay window only.
  const {
    data: availabilityData,
    isLoading: roomsLoading,
    error: roomsError,
  } = useQuery({
    queryKey: [
      "room-booking-availability",
      parsed.organisationId,
      parsed.organisationLocationId,
      checkIn,
      checkOut,
      // Only bind times into availability when hourly — avoids remount/mangling on keystrokes.
      initialHourly ? checkInTime : "policy",
      initialHourly ? checkOutTime : "policy",
    ],
    enabled: scopeReady && datesReady,
    queryFn: () =>
      bookingService.index({
        organisationId: parsed.organisationId,
        organisationLocationId: parsed.organisationLocationId,
        roomId: preferredRoomId || undefined,
        packageId: parsed.packageId || undefined,
        checkIn,
        checkOut,
        checkInTime: initialHourly ? checkInTime : initialCheckInTime,
        checkOutTime: initialHourly ? checkOutTime : initialCheckOutTime,
      }),
  });

  const page = useMemo(
    () => pickRecord(availabilityData ?? bootstrapData),
    [availabilityData, bootstrapData],
  );
  const organisation = useMemo(() => pickRecord(page.organisation), [page.organisation]);
  const effectiveLoading = hasInitialDates
    ? roomsLoading && !availabilityData
    : bootstrapLoading;

  const isHourlyBooking =
    pickStr(
      organisation.booking_type ? organisation : bootstrapOrg,
      "booking_type",
      "bookingType",
    ).toLowerCase() === "hourly";
  const policyCheckInTime = normalizeTime(
    pickStr(
      organisation.check_in_time || organisation.checkInTime ? organisation : bootstrapOrg,
      "check_in_time",
      "checkInTime",
    ),
    "14:00",
  );
  const policyCheckOutTime = normalizeTime(
    pickStr(
      organisation.check_out_time || organisation.checkOutTime ? organisation : bootstrapOrg,
      "check_out_time",
      "checkOutTime",
    ),
    "11:00",
  );
  const paymentPolicy = pickStr(
    organisation.payment_policy || organisation.paymentPolicy ? organisation : bootstrapOrg,
    "payment_policy",
    "paymentPolicy",
  );

  const preferredPackage = useMemo(() => {
    if (!preferredPackageId) return null;
    const packages = (pickRecord(bootstrapData).packages as unknown[]) ??
      (pickRecord(organisation).packages as unknown[]) ??
      [];
    return (
      packages
        .map((item) => pickRecord(item))
        .find((pkg) => pickStr(pkg, "id") === preferredPackageId) ?? null
    );
  }, [bootstrapData, organisation, preferredPackageId]);

  const packageRoomType = pickStr(preferredPackage ?? {}, "room_type", "roomType").toLowerCase();

  const mapPublicRooms = useCallback((rawRooms: unknown[]): PublicRoom[] => {
    return rawRooms
      .map((item) => {
        const r = pickRecord(item);
        const cap = pickRecord(r.capacity);
        const pricing = pickRecord(r.pricing);
        const availableRaw = r.available_for_dates ?? r.availableForDates;
        return {
          id: pickStr(r, "id"),
          room_number: pickStr(r, "room_number", "roomNumber"),
          room_name: pickStr(r, "room_name", "roomName"),
          room_type: pickStr(r, "room_type", "roomType"),
          capacity: {
            total_guests: pickNum(cap, "total_guests", "totalGuests") || 2,
            extra_beds_allowed: pickNum(cap, "extra_beds_allowed", "extraBedsAllowed"),
          },
          pricing: {
            price_per_night: pickNum(pricing, "price_per_night", "pricePerNight"),
            weekend_price: pickNum(pricing, "weekend_price", "weekendPrice"),
            price_per_hour: pickNum(pricing, "price_per_hour", "pricePerHour"),
          },
          main_photo: pickStr(r, "main_photo", "mainPhoto"),
          gallery_photos: collectRoomPhotos("", r.gallery_photos ?? r.galleryPhotos),
          available_for_dates: availableRaw === false ? false : true,
        } satisfies PublicRoom;
      })
      .filter((room) => !!room.id);
  }, []);

  const formatRoomLabel = useCallback((room: Pick<PublicRoom, "room_number" | "room_name"> | null | undefined) => {
    if (!room) return "";
    const number = (room.room_number || "").trim();
    const name = (room.room_name || "").trim();
    if (number && name) return `Room ${number} — ${name}`;
    if (number) return `Room ${number}`;
    if (name) return name;
    return "";
  }, []);

  /** Prefer bootstrap rooms so preferred-room labels never flash raw "room-1". */
  const bootstrapRooms = useMemo(() => {
    const raw = (pickRecord(bootstrapData).rooms as unknown[]) ?? [];
    return mapPublicRooms(raw);
  }, [bootstrapData, mapPublicRooms]);

  const availableRooms = useMemo(() => {
    if (!datesReady || !availabilityData) return [];
    const raw = (pickRecord(availabilityData).rooms as unknown[]) ?? [];
    const mapped = mapPublicRooms(raw).filter((room) => room.available_for_dates !== false);

    if (!packageRoomType) return mapped;
    const typed = mapped.filter((room) => room.room_type.toLowerCase() === packageRoomType);
    // Never empty the list solely due to package room_type mismatch.
    return typed.length > 0 ? typed : mapped;
  }, [availabilityData, datesReady, packageRoomType, mapPublicRooms]);

  const policyHydratedRef = useRef(false);
  const preferredRoomMeta =
    bootstrapRooms.find((r) => r.id === preferredRoomId) ??
    availableRooms.find((r) => r.id === preferredRoomId) ??
    null;
  const selectedRoom =
    availableRooms.find((r) => r.id === roomId) ??
    bootstrapRooms.find((r) => r.id === roomId) ??
    null;
  const minBookingDate = todayIsoLocal();
  const roomViewTrackedRef = useRef(false);
  const lastTrackedDatesRef = useRef("");
  const lastUnavailableRef = useRef("");

  useEffect(() => {
    if (!scopeReady) return;
    setAnalyticsContext({
      org_id: parsed.organisationId,
      location_id: parsed.organisationLocationId,
      booking_type: "room",
    });
    if (!roomViewTrackedRef.current) {
      roomViewTrackedRef.current = true;
      track("room_view", {
        org_id: parsed.organisationId,
        location_id: parsed.organisationLocationId,
        room_id: parsed.roomId || undefined,
        booking_type: "room",
      });
    }
  }, [scopeReady, parsed.organisationId, parsed.organisationLocationId, parsed.roomId]);

  useEffect(() => {
    if (!datesReady || !scopeReady) return;
    const key = checkIn + ":" + checkOut;
    if (lastTrackedDatesRef.current !== key) {
      lastTrackedDatesRef.current = key;
      track("room_dates_selected", {
        check_in: checkIn,
        check_out: checkOut,
        booking_type: "room",
      });
    }
  }, [datesReady, scopeReady, checkIn, checkOut]);
  const minCheckOutDate = checkIn && checkIn >= minBookingDate ? checkIn : minBookingDate;

  // Apply property check-in/out times once; leave dates empty so the guest chooses first.
  useEffect(() => {
    if (effectiveLoading || policyHydratedRef.current) return;
    policyHydratedRef.current = true;
    form.setValue("checkInTime", policyCheckInTime);
    form.setValue("checkOutTime", policyCheckOutTime);
    if (!form.getValues("checkIn") && parsed.checkIn) {
      form.setValue("checkIn", parsed.checkIn);
    }
    if (!form.getValues("checkOut") && parsed.checkOut) {
      form.setValue("checkOut", parsed.checkOut);
    }
  }, [
    effectiveLoading,
    policyCheckInTime,
    policyCheckOutTime,
    parsed.checkIn,
    parsed.checkOut,
    form,
  ]);

  // When dates change, clear room until availability returns; then prefer URL room if free.
  useEffect(() => {
    if (!datesReady) {
      if (roomId) form.setValue("roomId", "");
      return;
    }
    if (roomsLoading) return;

    const stillValid = availableRooms.some((r) => r.id === roomId);
    if (roomId && stillValid) return;

    const preferred =
      preferredRoomId && availableRooms.some((r) => r.id === preferredRoomId)
        ? preferredRoomId
        : availableRooms[0]?.id || "";
    form.setValue("roomId", preferred);
  }, [datesReady, roomsLoading, availableRooms, roomId, preferredRoomId, form]);

  // Keep check-out at least one night after check-in for overnight.
  useEffect(() => {
    if (!checkIn || isHourlyBooking) return;
    if (!checkOut || checkOut <= checkIn) {
      form.setValue("checkOut", addDaysIso(checkIn, 1));
    }
  }, [checkIn, checkOut, isHourlyBooking, form]);

  const refreshQuote = useCallback(async () => {
    if (!scopeReady || !datesReady || !roomId) {
      setQuote(null);
      setQuoteError(null);
      return;
    }
    setQuoteLoading(true);
    setQuoteError(null);
    try {
      const result = await bookingService.quote({
        organisationId: parsed.organisationId,
        organisationLocationId: parsed.organisationLocationId,
        checkIn,
        checkOut,
        roomId,
        persons,
        extraBeds,
        packageIds: preferredPackageId ? [preferredPackageId] : undefined,
        checkInTime,
        checkOutTime,
      });
      setQuote(result);
    } catch (err) {
      setQuote(null);
      setQuoteError(err instanceof Error ? err.message : "Could not calculate price.");
    } finally {
      setQuoteLoading(false);
    }
  }, [
    scopeReady,
    datesReady,
    bookingService,
    parsed.organisationId,
    parsed.organisationLocationId,
    checkIn,
    checkOut,
    roomId,
    persons,
    extraBeds,
    preferredPackageId,
    checkInTime,
    checkOutTime,
  ]);

  useEffect(() => {
    const timer = window.setTimeout(() => {
      void refreshQuote();
    }, 80);
    return () => window.clearTimeout(timer);
  }, [refreshQuote]);

  const onSubmit = form.handleSubmit(async (values) => {
    if (!isAuthenticated) {
      toast({
        title: "Login required",
        description: "Please log in to confirm your booking. You will be redirected to the login page.",
        variant: "destructive",
      });
      redirectToLogin(getCurrentAppPath());
      return;
    }
    if (!datesReady) {
      toast({
        title: "Choose dates",
        description: "Pick check-in and check-out before selecting a room.",
        variant: "destructive",
      });
      return;
    }
    if (!roomId) {
      toast({
        title: "Select a room",
        description: "Choose an available room for your dates.",
        variant: "destructive",
      });
      return;
    }

    setSubmitting(true);
    track("details_submitted", { booking_type: "room", room_id: roomId });
    try {
      const result = await bookingService.create({
        organisation_id: parsed.organisationId,
        organisation_location_id: parsed.organisationLocationId,
        room_id: roomId,
        guest_name: values.guestName.trim(),
        phone: values.guestPhone.trim(),
        email: values.guestEmail?.trim() || undefined,
        check_in: values.checkIn,
        check_out: values.checkOut,
        check_in_time: values.checkInTime,
        check_out_time: values.checkOutTime,
        persons: values.persons,
        extra_beds: extraBeds,
        package_ids: preferredPackageId ? [preferredPackageId] : [],
        guest_service_ids: [],
      });

      if (!result?.booking_code) throw new Error("Booking failed.");

      const roomLabel =
        formatRoomLabel(selectedRoom) ||
        formatRoomLabel({
          room_number: String(result.room_number || ""),
          room_name: String(result.room_name || ""),
        });
      setConfirmed({
        bookingCode: result.booking_code,
        total: result.quote?.total,
        checkIn: result.check_in,
        checkOut: result.check_out,
        roomLabel,
        persons: values.persons,
        paymentPolicy: paymentPolicy || undefined,
      });
      toast({
        title: (track("booking_completed", { value: Number(result.quote?.total || 0), currency: "INR", booking_type: "room" }), "Booking confirmed"),
        description: `Reference ${result.booking_code}`,
      });
    } catch (err) {
      toast({
        title: (track("booking_failed", { step: "create_room_booking", reason: extractErrorReason(err, "room_booking_failed"), booking_type: "room" }), "Booking failed"),
        description: err instanceof Error ? err.message : "Please try again.",
        variant: "destructive",
      });
    } finally {
      setSubmitting(false);
    }
  });

  if (!scopeReady) {
    return (
      <div className="flex min-h-screen items-center justify-center bg-stone-50 p-6">
        <Card className="w-full max-w-lg">
          <CardHeader>
            <CardTitle>Room booking</CardTitle>
          </CardHeader>
          <CardContent className="space-y-3 text-sm text-stone-600">
            <p>
              Add <code className="rounded bg-stone-100 px-1 py-0.5 text-xs">organisationId</code> and{" "}
              <code className="rounded bg-stone-100 px-1 py-0.5 text-xs">locationId</code> to the URL.
            </p>
          </CardContent>
        </Card>
      </div>
    );
  }

  if (confirmed) {
    const formatConfirmDate = (iso?: string) => {
      if (!iso) return "";
      const d = new Date(`${iso.slice(0, 10)}T12:00:00`);
      if (Number.isNaN(d.getTime())) return iso;
      return d.toLocaleDateString("en-IN", {
        weekday: "short",
        day: "numeric",
        month: "short",
        year: "numeric",
      });
    };
    return (
      <div className="flex min-h-screen items-center justify-center bg-stone-50 p-6">
        <Card className="w-full max-w-lg border-emerald-200">
          <CardHeader>
            <CardTitle className="text-emerald-800">Booking confirmed</CardTitle>
          </CardHeader>
          <CardContent className="space-y-3 text-sm">
            <p>
              Reference: <span className="font-semibold">{confirmed.bookingCode}</span>
            </p>
            {confirmed.roomLabel ? <p>{confirmed.roomLabel}</p> : null}
            {confirmed.checkIn && confirmed.checkOut ? (
              <p>
                Stay: {formatConfirmDate(confirmed.checkIn)} → {formatConfirmDate(confirmed.checkOut)}
              </p>
            ) : null}
            {confirmed.persons ? <p>Guests: {confirmed.persons}</p> : null}
            {confirmed.paymentPolicy ? (
              <p className="text-stone-600">Payment: {confirmed.paymentPolicy}</p>
            ) : null}
            {confirmed.total != null ? <p className="font-medium">{formatInr(confirmed.total)}</p> : null}
            <Button asChild variant="outline" className="mt-2">
              <Link to="/">Back to home</Link>
            </Button>
          </CardContent>
        </Card>
      </div>
    );
  }

  const locationName = pickStr(organisation, "location_name", "locationName");
  const legalName = pickStr(organisation, "name");
  const looksLegal = /\b(private\s+limited|pvt\.?\s*ltd\.?|opc|llp|limited|ltd\.?)\b/i;
  const orgName =
    locationName && looksLegal.test(legalName) && !looksLegal.test(locationName)
      ? locationName
      : legalName || locationName || "Property";
  const preferredUnavailable =
    datesReady &&
    !roomsLoading &&
    !!preferredRoomId &&
    !availableRooms.some((r) => r.id === preferredRoomId);

  useEffect(() => {
    if (!datesReady || roomsLoading || !scopeReady) return;
    const reason = availableRooms.length === 0
      ? "no_rooms_available"
      : preferredUnavailable
        ? "preferred_room_unavailable"
        : "";
    if (!reason) return;
    const key = checkIn + ":" + checkOut + ":" + reason;
    if (lastUnavailableRef.current !== key) {
      lastUnavailableRef.current = key;
      track("room_unavailable", { reason, check_in: checkIn, check_out: checkOut, booking_type: "room" });
    }
  }, [datesReady, roomsLoading, scopeReady, availableRooms.length, preferredUnavailable, checkIn, checkOut]);

  return (
    <div className="min-h-screen bg-stone-50">
      <div className="border-b bg-white">
        <div className="mx-auto flex max-w-5xl items-center gap-3 px-4 py-4">
          <Button variant="ghost" size="icon" asChild>
            <Link to="/">
              <ArrowLeft className="h-5 w-5" />
            </Link>
          </Button>
          <div>
            <h1 className="text-lg font-semibold text-stone-900">Book a room</h1>
            <p className="text-sm text-stone-500">
              {orgName}
            </p>
          </div>
        </div>
      </div>

      {authReady && !isAuthenticated ? (
        <div className="border-b border-orange-200 bg-orange-50">
          <div className="mx-auto flex max-w-5xl items-center gap-3 px-4 py-3">
            <AlertCircle className="h-5 w-5 shrink-0 text-orange-600" />
            <p className="text-sm text-orange-800">
              Please log in to confirm your booking.{" "}
              <Button
                variant="link"
                className="h-auto p-0 text-orange-600 underline"
                onClick={() => redirectToLogin(getCurrentAppPath())}
              >
                Click here to login
              </Button>
            </p>
          </div>
        </div>
      ) : null}

      <div className="mx-auto grid max-w-5xl gap-6 px-4 py-6 lg:grid-cols-[1.2fr_0.8fr]">
        <form onSubmit={onSubmit} className="space-y-6">
          {effectiveLoading ? (
            <div className="flex items-center gap-2 text-sm text-stone-500">
              <Loader2 className="h-4 w-4 animate-spin" /> Loading property…
            </div>
          ) : bootstrapError ? (
            <Card className="border-red-200">
              <CardContent className="pt-6 text-sm text-red-700">
                Could not load booking details. Check organisation and location IDs.
              </CardContent>
            </Card>
          ) : (
            <>
              <Card>
                <CardHeader>
                  <CardTitle className="text-base">
                    1. {isHourlyBooking ? "Choose date & time" : "Choose stay dates"}
                  </CardTitle>
                </CardHeader>
                <CardContent className="space-y-3">
                  {preferredPackageId ? (
                    <p className="rounded-lg border border-orange-100 bg-orange-50/80 p-3 text-sm text-stone-700">
                      Package booking
                      {pickStr(preferredPackage ?? {}, "name")
                        ? `: ${pickStr(preferredPackage ?? {}, "name")}`
                        : ""}
                      . Choose dates, then pick an available room.
                    </p>
                  ) : preferredRoomId ? (
                    <p className="text-sm text-stone-500">
                      Preferred room{" "}
                      <strong>
                        {formatRoomLabel(preferredRoomMeta) ||
                          formatRoomLabel(selectedRoom?.id === preferredRoomId ? selectedRoom : null) ||
                          "selected room"}
                      </strong>{" "}
                      will be selected if it’s free for your dates.
                    </p>
                  ) : (
                    <p className="text-sm text-stone-500">
                      Pick your dates first. We’ll then show rooms available for that stay.
                    </p>
                  )}
                  <div className="grid gap-3 sm:grid-cols-2">
                    <div className="space-y-1.5">
                      <Label>{isHourlyBooking ? "Start date" : "Check-in"}</Label>
                      <Input type="date" min={minBookingDate} {...form.register("checkIn")} />
                    </div>
                    <div className="space-y-1.5">
                      <Label>{isHourlyBooking ? "End date" : "Check-out"}</Label>
                      <Input type="date" min={minCheckOutDate} {...form.register("checkOut")} />
                      {form.formState.errors.checkOut ? (
                        <p className="text-xs text-red-600">{form.formState.errors.checkOut.message}</p>
                      ) : null}
                    </div>
                  </div>
                  {isHourlyBooking ? (
                    <div className="grid gap-3 sm:grid-cols-2">
                      <div className="space-y-1.5">
                        <Label>Start time</Label>
                        <Input
                          type="time"
                          value={checkInTime}
                          onChange={(e) => form.setValue("checkInTime", e.target.value, { shouldDirty: true })}
                        />
                      </div>
                      <div className="space-y-1.5">
                        <Label>End time</Label>
                        <Input
                          type="time"
                          value={checkOutTime}
                          onChange={(e) => form.setValue("checkOutTime", e.target.value, { shouldDirty: true })}
                        />
                      </div>
                    </div>
                  ) : (
                    <p className="rounded-lg border border-stone-100 bg-stone-50 px-3 py-2 text-sm text-stone-600">
                      Property times: check-in {policyCheckInTime} · check-out {policyCheckOutTime}
                    </p>
                  )}
                </CardContent>
              </Card>

              {datesReady ? (
                <Card>
                  <CardHeader>
                    <CardTitle className="text-base">2. Select a room</CardTitle>
                  </CardHeader>
                  <CardContent className="space-y-3">
                    {roomsLoading ? (
                      <div className="flex items-center gap-2 text-sm text-stone-500">
                        <Loader2 className="h-4 w-4 animate-spin" /> Checking availability…
                      </div>
                    ) : roomsError ? (
                      <p className="text-sm text-red-600">Could not check room availability. Try again.</p>
                    ) : availableRooms.length === 0 ? (
                      <p className="text-sm text-amber-800">
                        No rooms are available for these dates. Please choose different dates.
                      </p>
                    ) : (
                      <>
                        {preferredUnavailable ? (
                          <p className="rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-900">
                            Your preferred room is not free for these dates. Pick another available
                            room below.
                          </p>
                        ) : preferredRoomId && roomId === preferredRoomId && selectedRoom ? (
                          <p className="text-sm text-stone-500">
                            Preferred room{" "}
                            <strong>{formatRoomLabel(selectedRoom)}</strong>{" "}
                            is available for your dates.
                          </p>
                        ) : null}

                        <select
                          className={nativeSelectClass}
                          value={roomId}
                          onChange={(e) => form.setValue("roomId", e.target.value)}
                        >
                          <option value="">Select an available room</option>
                          {availableRooms.map((room) => {
                            const rateSummary = formatRoomPricingRateSummary(room.pricing);
                            return (
                              <option key={room.id} value={room.id}>
                                {formatRoomLabel(room)} (
                                {formatRoomTypeLabel(room.room_type)})
                                {rateSummary ? ` · ${rateSummary}` : ""}
                              </option>
                            );
                          })}
                        </select>

                        <div className="grid grid-cols-2 gap-3" role="group" aria-label="Available rooms">
                          {availableRooms.map((room) => (
                            <button
                              key={room.id}
                              type="button"
                              aria-pressed={roomId === room.id}
                              onClick={() => form.setValue("roomId", room.id)}
                              className={cn(
                                "min-w-0 overflow-hidden rounded-lg border bg-white p-2 text-left text-sm transition-colors hover:border-orange-300",
                                roomId === room.id && "border-orange-500 ring-1 ring-orange-500",
                              )}
                            >
                              <RoomPhotos mainPhoto={room.main_photo} gallery={room.gallery_photos} name={roomPhotoName(room)} />
                              <p className="mt-2 truncate font-medium text-stone-900">{formatRoomLabel(room)}</p>
                              <p className="truncate text-xs text-stone-500">
                                {formatRoomTypeLabel(room.room_type)}
                                {formatRoomPricingRateSummary(room.pricing) ? " · " + formatRoomPricingRateSummary(room.pricing) : ""}
                              </p>
                            </button>
                          ))}
                        </div>

                        {selectedRoom ? (
                          <>
                          <div className="rounded-lg border bg-stone-50 p-3 text-sm">
                            <RoomPhotos
                              key={selectedRoom.id}
                              mainPhoto={selectedRoom.main_photo}
                              gallery={selectedRoom.gallery_photos}
                              name={roomPhotoName(selectedRoom)}
                              size="detail"
                              swipe
                              className="mb-3"
                            />
                            <p className="font-medium">{formatRoomLabel(selectedRoom)}</p>
                            <p className="text-stone-500">
                              Up to {selectedRoom.capacity?.total_guests ?? 2} guests
                              {formatRoomPricingRateSummary(selectedRoom.pricing)
                                ? ` · ${formatRoomPricingRateSummary(selectedRoom.pricing)}`
                                : null}
                            </p>
                          </div>
                          <NearbyPlacesSection
                            organisationId={parsed.organisationId}
                            locationId={parsed.organisationLocationId}
                            legacyPlaces={page.legacy_nearby_places}
                            source="room_details"
                            className="mt-3"
                          />
                          </>
                        ) : null}
                      </>
                    )}
                  </CardContent>
                </Card>
              ) : (
                <Card className="border-dashed">
                  <CardContent className="pt-6 text-sm text-stone-500">
                    Select check-in and check-out dates to see available rooms.
                  </CardContent>
                </Card>
              )}

              {datesReady && roomId ? (
                <>
                  <Card>
                    <CardHeader>
                      <CardTitle className="text-base">3. Guests</CardTitle>
                    </CardHeader>
                    <CardContent className="space-y-4">
                      <div className="flex items-center justify-between rounded-lg border p-3">
                        <div className="flex items-center gap-2">
                          <Users className="h-4 w-4 text-stone-500" />
                          <span className="text-sm">Guests</span>
                        </div>
                        <div className="flex items-center gap-2">
                          <Button
                            type="button"
                            variant="outline"
                            size="icon"
                            className="h-8 w-8"
                            onClick={() => form.setValue("persons", Math.max(1, persons - 1))}
                          >
                            <Minus className="h-4 w-4" />
                          </Button>
                          <span className="w-8 text-center text-sm font-medium">{persons}</span>
                          <Button
                            type="button"
                            variant="outline"
                            size="icon"
                            className="h-8 w-8"
                            onClick={() => form.setValue("persons", persons + 1)}
                          >
                            <Plus className="h-4 w-4" />
                          </Button>
                        </div>
                      </div>

                      {(selectedRoom?.capacity?.extra_beds_allowed ?? 0) > 0 ? (
                        <div className="flex items-center justify-between rounded-lg border p-3">
                          <span className="text-sm">Extra beds</span>
                          <div className="flex items-center gap-2">
                            <Button
                              type="button"
                              variant="outline"
                              size="icon"
                              className="h-8 w-8"
                              onClick={() => setExtraBeds(Math.max(0, extraBeds - 1))}
                            >
                              <Minus className="h-4 w-4" />
                            </Button>
                            <span className="w-8 text-center text-sm font-medium">{extraBeds}</span>
                            <Button
                              type="button"
                              variant="outline"
                              size="icon"
                              className="h-8 w-8"
                              onClick={() =>
                                setExtraBeds(
                                  Math.min(
                                    selectedRoom?.capacity?.extra_beds_allowed ?? 0,
                                    extraBeds + 1,
                                  ),
                                )
                              }
                            >
                              <Plus className="h-4 w-4" />
                            </Button>
                          </div>
                        </div>
                      ) : null}
                    </CardContent>
                  </Card>

                  <Card>
                    <CardHeader>
                      <CardTitle className="text-base">4. Guest details</CardTitle>
                    </CardHeader>
                    <CardContent className="space-y-3">
                      <div className="space-y-1.5">
                        <Label>Full name</Label>
                        <Input {...form.register("guestName")} placeholder="Guest name" />
                        {form.formState.errors.guestName ? (
                          <p className="text-xs text-red-600">
                            {form.formState.errors.guestName.message}
                          </p>
                        ) : null}
                      </div>
                      <div className="space-y-1.5">
                        <Label>Phone</Label>
                        <Input {...form.register("guestPhone")} placeholder="+91 …" />
                        {form.formState.errors.guestPhone ? (
                          <p className="text-xs text-red-600">
                            {form.formState.errors.guestPhone.message}
                          </p>
                        ) : null}
                      </div>
                      <div className="space-y-1.5">
                        <Label>Email (optional)</Label>
                        <Input
                          type="email"
                          {...form.register("guestEmail")}
                          placeholder="you@example.com"
                        />
                      </div>
                    </CardContent>
                  </Card>
                </>
              ) : null}
            </>
          )}
        </form>

        <aside className="space-y-4">
          <Card className="sticky top-4">
            <CardHeader>
              <CardTitle className="text-base">Price summary</CardTitle>
            </CardHeader>
            <CardContent className="space-y-3 text-sm">
              {!datesReady ? (
                <p className="text-stone-500">Choose stay dates to continue.</p>
              ) : !roomId ? (
                <p className="text-stone-500">Select an available room to see pricing.</p>
              ) : quoteLoading ? (
                <div className="flex items-center gap-2 text-stone-500">
                  <Loader2 className="h-4 w-4 animate-spin" /> Calculating…
                </div>
              ) : quoteError ? (
                <p className="text-red-600">{quoteError}</p>
              ) : quote ? (
                <>
                  {quote.duration_label ? (
                    <p className="text-stone-600">Duration: {quote.duration_label}</p>
                  ) : null}
                  {(quote.room_total ?? 0) > 0 ? (
                    <div className="space-y-1">
                      {(quote.packages_total ?? 0) > 0 ? (
                        <p className="text-stone-600">Extra nights at the room rate</p>
                      ) : null}
                      {quote.booking_type !== "hourly" &&
                      (quote.weekday_nights ?? 0) > 0 &&
                      (quote.weekend_nights ?? 0) > 0 &&
                      (quote.weekday_rate ?? 0) > 0 &&
                      (quote.weekend_rate ?? 0) > 0 ? (
                        <>
                          <div className="flex justify-between gap-2">
                            <span>
                              {quote.weekday_nights} weekday night{quote.weekday_nights === 1 ? "" : "s"} ×{" "}
                              {formatInr(quote.weekday_rate ?? 0)}
                            </span>
                            <span className="shrink-0 font-medium">
                              {formatInr(quote.weekday_room_total ?? (quote.weekday_nights ?? 0) * (quote.weekday_rate ?? 0))}
                            </span>
                          </div>
                          <div className="flex justify-between gap-2">
                            <span>
                              {quote.weekend_nights} weekend night{quote.weekend_nights === 1 ? "" : "s"} ×{" "}
                              {formatInr(quote.weekend_rate ?? 0)} (Fri–Sun)
                            </span>
                            <span className="shrink-0 font-medium">
                              {formatInr(quote.weekend_room_total ?? (quote.weekend_nights ?? 0) * (quote.weekend_rate ?? 0))}
                            </span>
                          </div>
                        </>
                      ) : quote.booking_type !== "hourly" && (quote.nights ?? 0) > 0 ? (
                        <div className="flex justify-between gap-2">
                          <span>
                            {quote.nights} night{quote.nights === 1 ? "" : "s"} ×{" "}
                            {formatInr(
                              Math.round(
                                ((quote.room_total ?? 0) / Math.max(quote.nights ?? 1, 1)) * 100,
                              ) / 100,
                            )}
                          </span>
                          <span className="shrink-0 font-medium">
                            = {formatInr(quote.room_total ?? 0)}
                          </span>
                        </div>
                      ) : (
                        <div className="flex justify-between">
                          <span>Room</span>
                          <span>{formatInr(quote.room_total ?? 0)}</span>
                        </div>
                      )}
                    </div>
                  ) : null}
                  {(quote.extra_bed_total ?? 0) > 0 ? (
                    <div className="flex justify-between">
                      <span>Extra beds</span>
                      <span>{formatInr(quote.extra_bed_total ?? 0)}</span>
                    </div>
                  ) : null}
                  {(quote.extra_guest_total ?? 0) > 0 ? (
                    <div className="flex justify-between">
                      <span>Extra guests</span>
                      <span>{formatInr(quote.extra_guest_total ?? 0)}</span>
                    </div>
                  ) : null}
                  {(quote.packages_total ?? 0) > 0 ? (
                    <div className="flex justify-between">
                      <span>Package</span>
                      <span>{formatInr(quote.packages_total ?? 0)}</span>
                    </div>
                  ) : null}
                  <div className="flex justify-between border-t pt-3 text-base font-semibold">
                    <span>Total</span>
                    <span>{formatInr(quote.total ?? 0)}</span>
                  </div>
                </>
              ) : (
                <p className="text-stone-500">Select dates and a room to see pricing.</p>
              )}

              <Button
                className="w-full"
                disabled={
                  isAuthenticated
                    ? submitting || quoteLoading || !quote || !datesReady || !roomId
                    : !authReady
                }
                onClick={
                  isAuthenticated
                    ? onSubmit
                    : () => redirectToLogin(getCurrentAppPath())
                }
              >
                {submitting ? (
                  <>
                    <Loader2 className="mr-2 h-4 w-4 animate-spin" /> Confirming…
                  </>
                ) : isAuthenticated ? (
                  "Confirm booking"
                ) : (
                  "Log in to book"
                )}
              </Button>

              {pickStr(organisation, "cancellation_policy", "cancellationPolicy") ? (
                <p className="text-xs text-stone-500">
                  {pickStr(organisation, "cancellation_policy", "cancellationPolicy")}
                </p>
              ) : null}
            </CardContent>
          </Card>
          <NearbyPlacesSection
            organisationId={parsed.organisationId}
            locationId={parsed.organisationLocationId}
                            legacyPlaces={page.legacy_nearby_places}
            source="stay_booking"
            hidden={Boolean(selectedRoom)}
            className="mt-4"
          />
        </aside>
      </div>
    </div>
  );
}
