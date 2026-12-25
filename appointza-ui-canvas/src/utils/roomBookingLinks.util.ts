

export function parseRoomBookingSearchParams(searchParams: URLSearchParams) {
  const organisationId = Number(
    searchParams.get("organisationId") ||
      searchParams.get("organisation_id") ||
      searchParams.get("org") ||
      "0",
  );
  const organisationLocationId = Number(
    searchParams.get("locationId") ||
      searchParams.get("organisation_location_id") ||
      searchParams.get("location") ||
      searchParams.get("loc") ||
      "0",
  );
  return {
    roomId: (searchParams.get("roomId") || "").trim(),
    packageId: (searchParams.get("packageId") || "").trim(),
    organisationId,
    organisationLocationId,
    checkIn: searchParams.get("checkIn") || "",
    checkOut: searchParams.get("checkOut") || "",
    checkInTime: searchParams.get("checkInTime") || "",
    checkOutTime: searchParams.get("checkOutTime") || "",
  };
}
