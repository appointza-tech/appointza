import { useState, useEffect, useCallback, useMemo, useRef } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { Calendar } from "@/components/ui/calendar";
import { format } from "date-fns";
import {
  BedDouble,
  CalendarCheck,
  Clock,
  Loader2,
  RefreshCw,
} from "lucide-react";
import { useToast } from "@/hooks/use-toast";
import EventBookingsPanel, {
  type EventBookingsPanelHandle,
} from "@/components/organization/EventBookingsPanel";
import UserAppointmentDetails from "@/components/organization/UserAppointmentDetails";
import OnSpotRegistrationDialog from "@/components/organization/OnSpotRegistrationDialog";
import RoomBookingDetailsDialog from "@/components/organization/RoomBookingDetailsDialog";
import { AdminNewStayDialog } from "@/components/organization/AdminNewStayDialog";
import { BookedAppoinmentRes, UpdateStatusReq } from "@/models/appoinment.model";
import { AppoinmentService } from "@/services/appoinment.service";
import { useAuth } from "@/contexts/AuthContext";
import { useGlobalId } from "@/contexts/GlobalIdContext";
import { useMountWhenOpened } from "@/hooks/useMountWhenOpened";
import {
  bookedAppointmentsQueryKey,
  fetchBookedAppointments,
  useBookedAppointments,
} from "@/hooks/useBookedAppointments";
import { useOrganisationLocations } from "@/hooks/useOrganisationLocations";
import { ReferenceValueService } from "@/services/referencevalue.service";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { REFERENCETYPE } from "@/models/users.model";
import { ReferenceValue, ReferenceValueSelectReq } from "@/models/referencevalue.model";
import { cn } from "@/lib/utils";
import OrganizationPageShell from "@/components/layout/OrganizationPageShell";
import { org } from "@/lib/orgTheme";
import { hospitalityService } from "@/services/hospitality.service";
import { normalizeOrganisationRoom, OrganisationRoom } from "@/models/hospitality.model";
import { OrganisationRoomStatusUpdateReq, OrganisationRoomStayActionReq } from "@/models/hospitality.model";
import type { OrganisationType } from "@/models/organisation.model";
import { useOrganisationCatalogOfferings } from "@/hooks/useOrganisationCatalogOfferings";
import { normalizeCatalogTab } from "@/utils/organisationCatalogOfferings.util";
import { OrganisationServiceTimingService } from "@/services/organisationservicetiming.service";
import {
  OrganisationServiceTimingSelectReq,
} from "@/models/organisationservicetiming.model";
import OrganizationCalendarRoomsView from "@/pages/organization/OrganizationCalendarRoomsView";
import OrganizationCalendarDayPanel, {
  TimingSlot,
} from "@/pages/organization/OrganizationCalendarDayPanel";
import {
  formatAppointmentTime,
  getAppointmentDayNumber,
  sendAppointmentDateToApi,
  toDateKey,
} from "@/utils/appointmentTime.util";
import {
  getAppointmentStatusLabel,
  normalizeAppointmentStatusCode,
  sortAppointmentStatusesByCanonicalOrder,
} from "@/utils/appointmentStatus.util";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { Textarea } from "@/components/ui/textarea";
import { Label } from "@/components/ui/label";

type CalendarKind = "services" | "rooms" | "events";

function parseCalendarKind(value: string | null): CalendarKind {
  if (value === "rooms" || value === "events") return value;
  return "services";
}

const OrganizationBookings = () => {
  const { toast } = useToast();
  const { user, isAuthenticated } = useAuth();
  const { id: globalLocationId, setId: setGlobalLocationId } = useGlobalId();
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();
  const [isNewBookingOpen, setIsNewBookingOpen] = useState(
    () => searchParams.get("new") === "1",
  );
  useEffect(() => {
    if (searchParams.get("new") === "1") {
      setIsNewBookingOpen(true);
    }
  }, [searchParams]);
  const queryClient = useQueryClient();
  const organizationId = user?.organisationid || 1;
  const {
    offerings: catalogOfferings,
    offersServices,
    offersEvents,
    offersRooms,
    isLoading: isOfferingsLoading,
  } = useOrganisationCatalogOfferings(organizationId);
  const eventBookingsRef = useRef<EventBookingsPanelHandle>(null);
  const [eventFiltersHost, setEventFiltersHost] = useState<HTMLDivElement | null>(null);

  const [selectedDate, setSelectedDate] = useState<Date>(new Date());
  const [calendarMonth, setCalendarMonth] = useState<Date>(new Date());
  const [calendarKind, setCalendarKind] = useState<CalendarKind>(() =>
    parseCalendarKind(searchParams.get("kind")),
  );
  const [isRefreshing, setIsRefreshing] = useState(false);
  const [allRooms, setAllRooms] = useState<OrganisationRoom[]>([]);
  const [isLoadingRooms, setIsLoadingRooms] = useState(false);
  const [roomOccupancyByDay, setRoomOccupancyByDay] = useState<Record<string, number>>({});
  const [selectedDayRoomStats, setSelectedDayRoomStats] = useState({
    available: 0,
    occupied: 0,
    reserved: 0,
    checkedIn: 0,
    cleaning: 0,
    maintenance: 0,
  });
  const [isNewStayOpen, setIsNewStayOpen] = useState(false);
  const [organisationType, setOrganisationType] = useState<OrganisationType>("service");
  const [timeSlots, setTimeSlots] = useState<TimingSlot[]>([]);
  const [isLoadingSlots, setIsLoadingSlots] = useState(false);
  const [appointmentStatusList, setAppointmentStatusList] = useState<ReferenceValue[]>([]);
  const [selectedAppointment, setSelectedAppointment] = useState<BookedAppoinmentRes | null>(null);
  const [isDetailsOpen, setIsDetailsOpen] = useState(false);
  const [selectedRoomBooking, setSelectedRoomBooking] = useState<OrganisationRoom | null>(null);
  const [selectedRoomBookingId, setSelectedRoomBookingId] = useState("");
  const [isRoomDetailsOpen, setIsRoomDetailsOpen] = useState(false);
  const [busyRoomId, setBusyRoomId] = useState<number | null>(null);
  const [statusUpdatingId, setStatusUpdatingId] = useState<number | null>(null);
  const [cancelDialog, setCancelDialog] = useState<{
    appointmentId: number;
    previousStatus: string;
  } | null>(null);
  const [cancelReason, setCancelReason] = useState("");
  const mountRoomDetailsDialog = useMountWhenOpened(isRoomDetailsOpen);

  const appointmentService = useMemo(() => new AppoinmentService(), []);
  const timingService = useMemo(() => new OrganisationServiceTimingService(), []);
  const referenceValueService = useMemo(() => new ReferenceValueService(), []);

  const organisationLocationId = globalLocationId
    ? Number(globalLocationId)
    : user?.locationid || 0;

  const showRoomsCalendar = offersRooms;

  useEffect(() => {
    if (isOfferingsLoading || catalogOfferings.length === 0) return;
    const normalized = normalizeCatalogTab(searchParams.get("kind"), catalogOfferings);
    setCalendarKind((prev) => (prev === normalized ? prev : normalized));
    const urlKind = searchParams.get("kind");
    const expectedUrlKind = normalized === "services" ? null : normalized;
    if (urlKind !== expectedUrlKind && (urlKind || expectedUrlKind)) {
      setSearchParams(
        (prev) => {
          const next = new URLSearchParams(prev);
          if (normalized === "services") next.delete("kind");
          else next.set("kind", normalized);
          return next;
        },
        { replace: true },
      );
    }
  }, [isOfferingsLoading, catalogOfferings, searchParams, setSearchParams]);

  const [bookingCountByDay, setBookingCountByDay] = useState<Map<string, number>>(
    () => new Map(),
  );

  const { data: locationsData } = useOrganisationLocations({
    organisationId: user?.organisationid || 0,
    staffLocationId: user?.locationid || 0,
    enabled: isAuthenticated && (!!user?.organisationid || !!user?.locationid),
  });
  const locations = locationsData ?? [];

  const locationLabel = useMemo(() => {
    if (!organisationLocationId) return "";
    const loc = locations.find((l) => l.id === organisationLocationId);
    if (!loc) return "";
    return (
      loc.name?.trim() ||
      [loc.city, loc.state].filter(Boolean).join(", ") ||
      `Location #${loc.id}`
    );
  }, [locations, organisationLocationId]);

  const appointmentDateKey = sendAppointmentDateToApi(selectedDate);
  const {
    data: appointmentsData,
    isLoading: isAppointmentsLoading,
    isFetching: isAppointmentsFetching,
    refetch: refetchAppointments,
  } = useBookedAppointments({
    organisationId: organizationId,
    organisationLocationId,
    appointmentDate: appointmentDateKey,
    enabled: isAuthenticated && calendarKind === "services",
  });
  const appointments = appointmentsData ?? [];
  const isLoadingAppointments = isAppointmentsLoading || isAppointmentsFetching;
  const isLoading = calendarKind === "services" && isAppointmentsLoading;

  const fetchOrgProfile = useCallback(async () => {
    if (!isAuthenticated || !organizationId) return;
    try {
      const profile = await hospitalityService.getProfile(organizationId);
      setOrganisationType(profile.organisation_type ?? "service");
    } catch (error) {
      console.error("❌ Error fetching hospitality profile:", error);
      setOrganisationType("service");
    }
  }, [isAuthenticated, organizationId]);

  const fetchRoomBookings = useCallback(async () => {
    if (!isAuthenticated || !organizationId) return [] as OrganisationRoom[];

    const organisationlocationid = globalLocationId
      ? Number(globalLocationId)
      : (user?.locationid || 0);

    try {
      if (allRooms.length === 0) setIsLoadingRooms(true);
      if (!organisationlocationid) {
        setAllRooms([]);
        setRoomOccupancyByDay({});
        setSelectedDayRoomStats({
          available: 0,
          occupied: 0,
          reserved: 0,
          checkedIn: 0,
          cleaning: 0,
          maintenance: 0,
        });
        return [];
      }

      const board = await hospitalityService.getStatusBoard({
        organisation_id: organizationId,
        organisation_location_id: organisationlocationid,
        date: toDateKey(selectedDate),
        occupancy_month: format(calendarMonth, "yyyy-MM"),
      });
      const normalized = (board?.rooms || []).map((room) => normalizeOrganisationRoom(room));
      setAllRooms(normalized);
      setRoomOccupancyByDay(board?.occupancy_by_day || {});
      setSelectedDayRoomStats({
        available: board?.available_count ?? 0,
        occupied: board?.occupied_count ?? 0,
        reserved: board?.reserved_count ?? 0,
        checkedIn: board?.checked_in_count ?? 0,
        cleaning: board?.cleaning_count ?? 0,
        maintenance: board?.maintenance_count ?? 0,
      });
      return normalized;
    } catch (error) {
      console.error("❌ Error fetching room bookings:", error);
      setAllRooms([]);
      setRoomOccupancyByDay({});
      setSelectedDayRoomStats({
        available: 0,
        occupied: 0,
        reserved: 0,
        checkedIn: 0,
        cleaning: 0,
        maintenance: 0,
      });
      return [];
    } finally {
      setIsLoadingRooms(false);
    }
  }, [
    isAuthenticated,
    organizationId,
    globalLocationId,
    user?.locationid,
    selectedDate,
    calendarMonth,
  ]);

  // Initialize location from shared locations list when not already set
  useEffect(() => {
    if (!isAuthenticated || globalLocationId) return;
    if (locations.length > 0) {
      setGlobalLocationId(locations[0].id);
    }
  }, [isAuthenticated, globalLocationId, locations, setGlobalLocationId]);

  const fetchStatusReferenceTypes = useCallback(async () => {
    try {
      const req = new ReferenceValueSelectReq();
      req.referencetypeid = REFERENCETYPE.APPOINTMENTSTATUS;
      req.organisationid = organizationId;
      const response = await referenceValueService.select(req);
      setAppointmentStatusList(
        sortAppointmentStatusesByCanonicalOrder(response || []),
      );
    } catch (error) {
      console.error("❌ Error fetching status types:", error);
    }
  }, [referenceValueService, organizationId]);

  const fetchSlotsForDate = useCallback(
    async (date: Date) => {
      if (!organizationId || !organisationLocationId) {
        setTimeSlots([]);
        return;
      }
      setIsLoadingSlots(true);
      try {
        const req = new OrganisationServiceTimingSelectReq();
        req.organisationid = organizationId;
        req.organisationlocationid = organisationLocationId;
        req.day_of_week = getAppointmentDayNumber(date);
        req.appointmentdate = sendAppointmentDateToApi(date);
        const response = await timingService.selecttimingslot(req);
        setTimeSlots((response as TimingSlot[]) || []);
      } catch (error) {
        console.error("Error loading time slots", error);
        toast({
          title: "Error",
          description: "Failed to load time slots for this date",
          variant: "destructive",
        });
        setTimeSlots([]);
      } finally {
        setIsLoadingSlots(false);
      }
    },
    [organizationId, organisationLocationId, timingService, toast],
  );

  useEffect(() => {
    void fetchOrgProfile();
  }, [fetchOrgProfile]);

  // Clear day markers when location changes
  useEffect(() => {
    setBookingCountByDay(new Map());
  }, [organisationLocationId]);

  // Load month-wide booking dots so pending/total from the dashboard can be found on the calendar
  useEffect(() => {
    if (calendarKind !== "services" || !organizationId || !organisationLocationId) return;
    let cancelled = false;
    (async () => {
      try {
        const monthAppointments = await fetchBookedAppointments({
          organisationId: organizationId,
          organisationLocationId,
        });
        if (cancelled) return;
        const monthStart = new Date(calendarMonth.getFullYear(), calendarMonth.getMonth(), 1);
        const monthEnd = new Date(calendarMonth.getFullYear(), calendarMonth.getMonth() + 1, 0);
        const next = new Map<string, number>();
        for (const appt of monthAppointments) {
          const raw = appt.appoinmentdate;
          if (!raw) continue;
          const d = new Date(raw);
          if (Number.isNaN(d.getTime())) continue;
          if (d < monthStart || d > monthEnd) continue;
          const key = toDateKey(d);
          next.set(key, (next.get(key) ?? 0) + 1);
        }
        // Keep today's selected-day count accurate if the day query already returned
        next.set(toDateKey(selectedDate), appointments.length);
        setBookingCountByDay(next);
      } catch (error) {
        console.error("Error loading month booking markers:", error);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [
    calendarKind,
    organizationId,
    organisationLocationId,
    calendarMonth,
    selectedDate,
    appointments.length,
  ]);

  useEffect(() => {
    if (calendarKind !== "services" || !organizationId) return;
    void fetchStatusReferenceTypes();
  }, [calendarKind, organizationId, fetchStatusReferenceTypes]);

  useEffect(() => {
    if (calendarKind !== "services") return;
    void fetchSlotsForDate(selectedDate);
  }, [calendarKind, selectedDate, fetchSlotsForDate]);

  useEffect(() => {
    if (calendarKind === "rooms") {
      void fetchRoomBookings();
    }
  }, [calendarKind, fetchRoomBookings, organisationLocationId]);

  // Handle refresh
  const handleRefresh = async () => {
    setIsRefreshing(true);
    try {
      if (calendarKind === "events") {
        await eventBookingsRef.current?.refresh();
        return;
      }
      if (calendarKind === "rooms") {
        await fetchOrgProfile();
        await fetchRoomBookings();
        return;
      }
      await Promise.all([
        refetchAppointments(),
        fetchStatusReferenceTypes(),
        fetchSlotsForDate(selectedDate),
      ]);
    } catch (error) {
      console.error("❌ Error refreshing appointments:", error);
    } finally {
      setIsRefreshing(false);
    }
  };

  const handleCalendarKindChange = (kind: CalendarKind) => {
    if (!catalogOfferings.includes(kind)) return;
    setCalendarKind(kind);
    setSearchParams(
      (prev) => {
        const next = new URLSearchParams(prev);
        if (kind === "services") {
          next.delete("kind");
        } else {
          next.set("kind", kind);
        }
        return next;
      },
      { replace: true },
    );
  };

  const handleSelectDate = (date: Date) => {
    setSelectedDate(date);
    if (
      date.getFullYear() !== calendarMonth.getFullYear() ||
      date.getMonth() !== calendarMonth.getMonth()
    ) {
      setCalendarMonth(date);
    }
  };

  const handleViewDetails = (appointment: BookedAppoinmentRes) => {
    setSelectedAppointment(appointment);
    setIsDetailsOpen(true);
  };

  const handleManageRecord = (appointment: BookedAppoinmentRes) => {
    navigate(`/organization/appointments/${appointment.id}/record`);
  };

  const handleReschedule = (appointment: BookedAppoinmentRes) => {
    const orgId = appointment.organizationid || organizationId;
    const locId = appointment.organisationlocationid || organisationLocationId;
    if (!orgId || !locId || !appointment.id) {
      toast({
        title: "Cannot reschedule",
        description: "Missing organisation or appointment details.",
        variant: "destructive",
      });
      return;
    }
    navigate(`/book-appointment/${orgId}/${locId}?reschedule=${appointment.id}`);
  };

  const applyStatusLocally = (appointmentId: number, status: string) => {
    const key = bookedAppointmentsQueryKey({
      organisationId: organizationId,
      organisationLocationId,
      appointmentDate: appointmentDateKey,
    });
    queryClient.setQueryData<BookedAppoinmentRes[]>(key, (prev) =>
      (prev ?? []).map((apt) =>
        apt.id === appointmentId ? { ...apt, statuscode: status } : apt,
      ),
    );
    setSelectedAppointment((prev) =>
      prev?.id === appointmentId ? { ...prev, statuscode: status } : prev,
    );
  };

  const commitStatusChange = async (
    appointmentId: number,
    status: string,
    options?: { cancellationreason?: string; previousStatus?: string },
  ) => {
    const organisationlocationid = globalLocationId
      ? Number(globalLocationId)
      : user?.locationid || 0;

    if (!organisationlocationid) {
      toast({
        title: "Error",
        description: "No location selected",
        variant: "destructive",
      });
      return;
    }

    const normalized = normalizeAppointmentStatusCode(status);
    const previousStatus =
      options?.previousStatus ||
      appointments.find((a) => a.id === appointmentId)?.statuscode ||
      "PENDING";

    applyStatusLocally(appointmentId, normalized);
    setStatusUpdatingId(appointmentId);

    try {
      const req = new UpdateStatusReq();
      req.appoinmentid = appointmentId;
      req.statuscode = normalized;
      req.organisationid = organizationId;
      req.organisationlocationid = organisationlocationid;
      if (options?.cancellationreason) {
        req.cancellationreason = options.cancellationreason;
      }
      const result = await appointmentService.UpdateStatus(req);
      if (result && result.success === false) {
        throw new Error("Status update was not saved");
      }

      const channels = (result?.channels || []).map((c) => c.toLowerCase());
      const channelLabel = channels.length
        ? channels
            .map((c) => (c === "sms" ? "SMS" : c === "whatsapp" ? "WhatsApp" : c === "email" ? "email" : c))
            .join(", ")
        : "";
      const label = getAppointmentStatusLabel(normalized);
      toast({
        title: "Status updated",
        description: result?.notified && channelLabel
          ? `Changed to ${label}. Customer notified via ${channelLabel}.`
          : `Changed to ${label}. Customer was not notified.`,
      });

      await Promise.all([
        refetchAppointments(),
        fetchSlotsForDate(selectedDate),
        queryClient.invalidateQueries({ queryKey: ["booked-appointments"] }),
        queryClient.invalidateQueries({
          predicate: (q) =>
            String(q.queryKey[0] || "").toLowerCase().includes("dashboard") ||
            String(q.queryKey[0] || "").toLowerCase().includes("client"),
        }),
      ]);
    } catch (error) {
      console.error("❌ Error updating status:", error);
      applyStatusLocally(appointmentId, previousStatus);
      toast({
        title: "Error",
        description: "Failed to update appointment status",
        variant: "destructive",
      });
    } finally {
      setStatusUpdatingId(null);
    }
  };

  const handleStatusChange = (appointmentId: number, status: string) => {
    const normalized = normalizeAppointmentStatusCode(status);
    const previousStatus =
      appointments.find((a) => a.id === appointmentId)?.statuscode || "PENDING";
    if (normalized === "CANCELLED") {
      setCancelReason("");
      setCancelDialog({ appointmentId, previousStatus });
      return;
    }
    void commitStatusChange(appointmentId, normalized, { previousStatus });
  };

  const handleViewRoomDetails = (room: OrganisationRoom) => {
    setSelectedRoomBooking(room);
    setSelectedRoomBookingId(room.booking?.booking_id || "");
    setIsRoomDetailsOpen(true);
  };

  const runRoomAction = async (
    room: OrganisationRoom,
    action: () => Promise<boolean>,
    successMessage: string,
    optimistic?: Partial<OrganisationRoom>,
    preserveBookingId?: string,
  ) => {
    const activeTargetId = (preserveBookingId || room.booking?.booking_id || selectedRoomBookingId || "").trim();
    if (activeTargetId) setSelectedRoomBookingId(activeTargetId);
    setBusyRoomId(room.id);
    try {
      const ok = await action();
      if (!ok) throw new Error("Action failed");
      if (optimistic && selectedRoomBooking?.id === room.id) {
        setSelectedRoomBooking({ ...selectedRoomBooking, ...optimistic });
      }
      toast({ title: successMessage });
      const rooms = await fetchRoomBookings();
      if (selectedRoomBooking?.id === room.id || isRoomDetailsOpen) {
        const next = rooms.find((r) => r.id === room.id);
        if (next) {
          const matchedStay = activeTargetId
            ? (next.booking?.stays ?? []).find(
                (s) => (s.booking_id || "").trim().toLowerCase() === activeTargetId.toLowerCase(),
              )
            : undefined;
          setSelectedRoomBooking(
            matchedStay
              ? {
                  ...next,
                  guest: matchedStay.guest ?? next.guest,
                  payment: matchedStay.payment ?? next.payment,
                  booking: {
                    booking_id: matchedStay.booking_id,
                    check_in: matchedStay.check_in,
                    check_out: matchedStay.check_out,
                    nights: matchedStay.nights,
                    stays: next.booking?.stays ?? [],
                  },
                }
              : next,
          );
        }
      }
    } catch (error) {
      toast({
        title: "Action failed",
        description: error instanceof Error ? error.message : "Unknown error",
        variant: "destructive",
      });
    } finally {
      setBusyRoomId(null);
    }
  };

  const handleRoomStatusChange = (room: OrganisationRoom, status: string) => {
    void runRoomAction(
      room,
      () =>
        hospitalityService.updateRoomStatus({
          ...new OrganisationRoomStatusUpdateReq(),
          id: room.id,
          organisation_id: organizationId,
          status,
        }),
      `Room ${room.room_number} updated to ${status}.`,
      { status },
    );
  };

  const handleRoomCheckout = (room: OrganisationRoom) => {
    const status = (room.status || "").toLowerCase();
    if (status !== "occupied" && status !== "checkout_pending") {
      toast({
        title: "Check in first",
        description: "Checkout is only available after the guest has checked in.",
        variant: "destructive",
      });
      return;
    }
    // Prefer the stay selected in the details dialog — never FirstOrDefault by room alone.
    const bookingId =
      (selectedRoomBookingId || "").trim() ||
      (room.booking?.booking_id || "").trim() ||
      room.booking?.stays?.filter((stay) => stay.status === "checked_in").slice(-1)[0]?.booking_id ||
      "";
    if (!bookingId) {
      toast({
        title: "Stay not found",
        description: "Select the checked-in stay before checking out.",
        variant: "destructive",
      });
      return;
    }
    void runRoomAction(
      room,
      () =>
        hospitalityService.updateStayAction({
          ...new OrganisationRoomStayActionReq(),
          organisation_id: organizationId,
          room_id: room.id,
          booking_id: bookingId,
          action: "check_out",
        }),
      `Room ${room.room_number} checked out. Mark it clean before the next stay.`,
      { status: "cleaning", availability_state: "Cleaning" },
      bookingId,
    ).then(() => {
      void queryClient.invalidateQueries({ queryKey: ["organisation-rooms"] });
      void queryClient.invalidateQueries({ queryKey: ["room-stay", bookingId] });
    });
  };

  const handleRoomMarkClean = (room: OrganisationRoom) => {
    void runRoomAction(
      room,
      () =>
        hospitalityService.markRoomClean({
          id: room.id,
          organisation_id: organizationId,
        }),
      `Room ${room.room_number} marked clean.`,
      { status: "available", availability_state: "Available" },
    );
  };

  const handleStayAction = (
    room: OrganisationRoom,
    action: string,
    extra?: {
      cancel_reason?: string;
      check_in?: string;
      check_out?: string;
      guest_name?: string;
      guest_phone?: string;
      persons?: number;
    },
  ) => {
    const targetBookingId =
      (selectedRoomBookingId || "").trim() ||
      (room.booking?.booking_id || "").trim() ||
      room.booking?.stays?.[room.booking.stays.length - 1]?.booking_id ||
      "";
    void runRoomAction(
      room,
      () =>
        hospitalityService.updateStayAction({
          ...new OrganisationRoomStayActionReq(),
          organisation_id: organizationId,
          room_id: room.id,
          booking_id: targetBookingId,
          booking_guid: "",
          action,
          cancel_reason: extra?.cancel_reason,
          check_in: extra?.check_in,
          check_out: extra?.check_out,
          guest_name: extra?.guest_name,
          guest_phone: extra?.guest_phone,
          persons: extra?.persons,
        }),
      `Booking ${action.replaceAll("_", " ")} saved.`,
      undefined,
      targetBookingId,
    );
  };

  const selectedDayBookings = appointments;

  const calendarControls = (
    <div className={cn(org.segmentGroup, "w-full overflow-x-auto overflow-y-hidden")}>
      {offersServices ? (
        <button
          type="button"
          onClick={() => handleCalendarKindChange("services")}
          className={cn(
            "inline-flex min-h-9 flex-1 items-center justify-center gap-1.5 px-2.5 text-[13px] font-medium transition-colors sm:flex-none",
            calendarKind === "services" ? org.segmentActive : org.segmentInactive,
          )}
        >
          <Clock className="h-4 w-4" />
          Services
        </button>
      ) : null}
      {showRoomsCalendar ? (
        <button
          type="button"
          onClick={() => handleCalendarKindChange("rooms")}
          className={cn(
            "inline-flex min-h-9 flex-1 items-center justify-center gap-1.5 px-2.5 text-[13px] font-medium transition-colors sm:flex-none",
            calendarKind === "rooms" ? org.segmentActive : org.segmentInactive,
          )}
        >
          <BedDouble className="h-4 w-4" />
          Rooms
        </button>
      ) : null}
      {offersEvents ? (
        <button
          type="button"
          onClick={() => handleCalendarKindChange("events")}
          className={cn(
            "inline-flex min-h-9 flex-1 items-center justify-center gap-1.5 px-2.5 text-[13px] font-medium transition-colors sm:flex-none",
            calendarKind === "events" ? org.segmentActive : org.segmentInactive,
          )}
        >
          <CalendarCheck className="h-4 w-4" />
          Events
        </button>
      ) : null}
      <button
        type="button"
        onClick={() => void handleRefresh()}
        disabled={isRefreshing}
        className={cn(
          "inline-flex min-h-9 w-9 shrink-0 items-center justify-center border-l border-[#e6eaf0] text-[#5b6572] transition-colors hover:bg-[#f4f6f9] hover:text-[#1a1a1a] disabled:opacity-50",
        )}
        aria-label="Refresh"
        title="Refresh"
      >
        {isRefreshing ? (
          <Loader2 className="h-4 w-4 animate-spin" />
        ) : (
          <RefreshCw className="h-4 w-4" />
        )}
      </button>
    </div>
  );

  const monthCalendarPanel = (
    <div className={cn(org.card, "p-4")}>
      {calendarControls}
      <div className="mt-4 border-t border-[#eef1f5] pt-4">
        {locationLabel ? (
          <p className="mb-3 text-[13px] text-[#667085]">
            <span className="font-medium text-[#1a1a1a]">{locationLabel}</span>
            <span className="text-[#98a2b3]"> · </span>
            {format(selectedDate, "EEE, d MMM yyyy")}
          </p>
        ) : (
          <p className="mb-3 text-[13px] font-medium text-[#1a1a1a]">
            {format(selectedDate, "EEEE, d MMMM yyyy")}
          </p>
        )}
        {calendarKind === "events" ? (
          <div ref={setEventFiltersHost} className="space-y-3" />
        ) : (
          <>
            <Calendar
              mode="single"
              selected={selectedDate}
              onSelect={(d) => d && handleSelectDate(d)}
              month={calendarMonth}
              onMonthChange={setCalendarMonth}
              className="pointer-events-auto rounded-lg border border-[#e6eaf0] p-2"
              modifiers={{
                hasBookings: (date) => (bookingCountByDay.get(toDateKey(date)) ?? 0) > 0,
                hasRoomActivity: (date) => (roomOccupancyByDay[toDateKey(date)] ?? 0) > 0,
              }}
              modifiersClassNames={{
                hasBookings:
                  "relative after:absolute after:bottom-1 after:left-1/2 after:h-1 after:w-1 after:-translate-x-1/2 after:rounded-full after:bg-[#528ff0]",
                hasRoomActivity:
                  "relative after:absolute after:bottom-1 after:left-1/2 after:h-1 after:w-1 after:-translate-x-1/2 after:rounded-full after:bg-[#f79009]",
              }}
            />
            <p className="mt-3 text-[12px] text-[#98a2b3]">
              Blue dot = day has service bookings
              {showRoomsCalendar ? "; amber = room occupancy" : ""}. Select a
              dotted day to see those appointments (dashboard pending can be on
              other dates).
            </p>
          </>
        )}
      </div>
    </div>
  );

  const roomsViewPanel = (
    <OrganizationCalendarRoomsView
      selectedDate={selectedDate}
      locationLabel={locationLabel}
      rooms={allRooms}
      isLoading={isLoadingRooms}
      availableCount={selectedDayRoomStats.available}
      occupiedCount={selectedDayRoomStats.occupied}
      reservedCount={selectedDayRoomStats.reserved}
      checkedInCount={selectedDayRoomStats.checkedIn}
      cleaningCount={selectedDayRoomStats.cleaning}
      maintenanceCount={selectedDayRoomStats.maintenance}
      busyRoomId={busyRoomId}
      onViewDetails={handleViewRoomDetails}
      onStatusChange={handleRoomStatusChange}
      onCheckout={handleRoomCheckout}
      onMarkClean={handleRoomMarkClean}
      onCreateStay={() => setIsNewStayOpen(true)}
    />
  );

  const locationEmptyPanel = (
    <div className={cn(org.card, "p-6 text-[13px] text-[#667085]")}>
      <p className="font-medium text-[#1a1a1a]">Select a location first</p>
      <p className="mt-1">
        Choose a location on the{" "}
        <Link to="/organization/dashboard" className="font-medium text-[#2a5af5] hover:underline">
          dashboard
        </Link>{" "}
        to view slots and rooms for that branch.
      </p>
    </div>
  );

  const centerPanel =
    !organisationLocationId ? (
      locationEmptyPanel
    ) : calendarKind === "rooms" ? (
      roomsViewPanel
    ) : (
      <OrganizationCalendarDayPanel
        selectedDate={selectedDate}
        timeSlots={timeSlots}
        isLoadingSlots={isLoadingSlots}
        selectedDayBookings={selectedDayBookings}
        isLoadingAppointments={isLoadingAppointments}
        appointmentStatusList={appointmentStatusList}
        statusUpdatingId={statusUpdatingId}
        onViewDetails={handleViewDetails}
        onManageRecord={handleManageRecord}
        onReschedule={handleReschedule}
        onStatusChange={handleStatusChange}
        onSlotClick={(slot) => {
          const date = format(selectedDate, "yyyy-MM-dd");
          const from =
            typeof slot.fromtime === "string"
              ? slot.fromtime
              : formatAppointmentTime(slot.fromtime);
          navigate(
            `/organization/clients/on-spot-registration?date=${encodeURIComponent(date)}&from=${encodeURIComponent(from || "")}`,
          );
        }}
      />
    );

  return (
    <OrganizationPageShell className="min-w-0 bg-[#f5f7f9] p-3 md:p-4 lg:p-5">
      {calendarKind === "events" ? (
        <div className={cn(org.pageSection, "pt-0 pb-2")}>
          <div className="grid gap-4 lg:grid-cols-[minmax(280px,340px)_minmax(0,1fr)]">
            <div className="min-w-0">{monthCalendarPanel}</div>
            <div className="min-w-0">
              <EventBookingsPanel
                ref={eventBookingsRef}
                embedded
                hideRefreshButton
                filtersHost={eventFiltersHost}
              />
            </div>
          </div>
        </div>
      ) : isLoading ? (
        <div className={org.loading}>
          <div className="text-center">
            <Loader2 className="mx-auto mb-4 h-8 w-8 animate-spin text-[#528ff0]" />
            <p className="text-[13px] text-[#667085]">Loading bookings…</p>
          </div>
        </div>
      ) : (
        <div className={cn(org.pageSection, "pt-0 pb-2")}>
          <div className="grid gap-4 lg:grid-cols-[minmax(280px,340px)_minmax(0,1fr)]">
            <div className="min-w-0">{monthCalendarPanel}</div>
            <div className="min-w-0">{centerPanel}</div>
          </div>
        </div>
      )}

      <AlertDialog
        open={!!cancelDialog}
        onOpenChange={(open) => {
          if (!open) setCancelDialog(null);
        }}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Cancel this booking?</AlertDialogTitle>
            <AlertDialogDescription>
              The customer may be notified. You can optionally add a reason that is saved with the booking.
            </AlertDialogDescription>
          </AlertDialogHeader>
          <div className="space-y-2 py-2">
            <Label htmlFor="cancel-reason">Reason (optional)</Label>
            <Textarea
              id="cancel-reason"
              value={cancelReason}
              onChange={(e) => setCancelReason(e.target.value)}
              placeholder="e.g. Customer requested cancellation"
              rows={3}
            />
          </div>
          <AlertDialogFooter>
            <AlertDialogCancel>Keep booking</AlertDialogCancel>
            <AlertDialogAction
              onClick={() => {
                if (!cancelDialog) return;
                const { appointmentId, previousStatus } = cancelDialog;
                setCancelDialog(null);
                void commitStatusChange(appointmentId, "CANCELLED", {
                  cancellationreason: cancelReason.trim(),
                  previousStatus,
                });
              }}
            >
              Cancel booking
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>

      <OnSpotRegistrationDialog
        open={isNewBookingOpen}
        onOpenChange={(open) => {
          setIsNewBookingOpen(open);
          if (!open && searchParams.get("new") === "1") {
            setSearchParams(
              (prev) => {
                const next = new URLSearchParams(prev);
                next.delete("new");
                return next;
              },
              { replace: true },
            );
          }
        }}
      />

      {selectedAppointment ? (
        <UserAppointmentDetails
          appointment={selectedAppointment}
          isOpen={isDetailsOpen}
          onClose={() => {
            setIsDetailsOpen(false);
            setSelectedAppointment(null);
          }}
          onAppointmentUpdate={(updatedAppointment) => {
            setSelectedAppointment(updatedAppointment);
            queryClient.setQueryData(
              bookedAppointmentsQueryKey({
                organisationId: organizationId,
                organisationLocationId,
                appointmentDate: appointmentDateKey,
              }),
              (prev: BookedAppoinmentRes[] | undefined) =>
                (prev || []).map((app) =>
                  app.id === updatedAppointment.id ? updatedAppointment : app,
                ),
            );
          }}
          onRefresh={handleRefresh}
        />
      ) : null}

      {mountRoomDetailsDialog ? (
        <RoomBookingDetailsDialog
          room={selectedRoomBooking}
          selectedBookingId={selectedRoomBookingId}
          open={isRoomDetailsOpen}
          busy={busyRoomId != null && busyRoomId === selectedRoomBooking?.id}
          onClose={() => {
            setIsRoomDetailsOpen(false);
            setSelectedRoomBooking(null);
            setSelectedRoomBookingId("");
          }}
          onStatusChange={handleRoomStatusChange}
          onCheckout={handleRoomCheckout}
          onMarkClean={handleRoomMarkClean}
          onStayAction={handleStayAction}
        />
      ) : null}

      <AdminNewStayDialog
        open={isNewStayOpen}
        onOpenChange={setIsNewStayOpen}
        organisationId={organizationId}
        organisationLocationId={organisationLocationId}
        rooms={allRooms}
        defaultDateIso={toDateKey(selectedDate)}
        onCreated={fetchRoomBookings}
      />
    </OrganizationPageShell>
  );
};

export default OrganizationBookings;

