import { useInfiniteQuery } from "@tanstack/react-query";
import { OrganisationRoom, normalizeOrganisationRoom } from "@/models/hospitality.model";
import { OrganisationRoomSelectReq } from "@/models/hospitality.model";
import { hospitalityService } from "@/services/hospitality.service";
import { organisationRoomsQueryKey } from "@/hooks/useOrganisationRooms";

export const ROOM_PAGE_SIZE = 60;

async function fetchOrganisationRoomsPage(
  organisationId: number,
  locationId: number,
  skip = 0,
  take = ROOM_PAGE_SIZE,
): Promise<OrganisationRoom[]> {
  if (organisationId <= 0 || locationId <= 0) return [];

  const items = await hospitalityService.selectRooms({
    ...new OrganisationRoomSelectReq(),
    organisation_id: organisationId,
    organisation_location_id: locationId,
    skip,
    take,
  });
  return (items ?? []).map((item) => normalizeOrganisationRoom(item));
}

export function useOrganisationRoomsInfinite(params: {
  organisationId: number;
  locationId: number;
  enabled?: boolean;
}) {
  const { organisationId, locationId, enabled = true } = params;

  return useInfiniteQuery({
    queryKey: [...organisationRoomsQueryKey(organisationId, locationId), "paged"],
    queryFn: ({ pageParam }) =>
      fetchOrganisationRoomsPage(organisationId, locationId, pageParam, ROOM_PAGE_SIZE),
    initialPageParam: 0,
    getNextPageParam: (lastPage, allPages) =>
      lastPage.length < ROOM_PAGE_SIZE ? undefined : allPages.length * ROOM_PAGE_SIZE,
    enabled: enabled && organisationId > 0 && locationId > 0,
    staleTime: 60_000,
  });
}