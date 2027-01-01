import { describe, expect, it } from "vitest";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { RoomPhotos } from "@/components/public/RoomPhotos";
import { OrganisationRoom } from "@/models/hospitality.model";
import { buildTemplateRooms } from "@/utils/hospitalityTemplate.util";
import { prepareTemplateRoomPhotos } from "@/utils/roomPhotoTemplate.util";
import { collectRoomPhotos, roomPhotoName, roomPhotoUrl } from "@/utils/roomPhotos.util";

describe("room photos", () => {
  it("puts the main photo first and removes duplicates", () => {
    expect(collectRoomPhotos("109", ["108", "109", "", "0"])).toEqual(["109", "108"]);
    expect(collectRoomPhotos("", ["108"])).toEqual(["108"]);
    expect(collectRoomPhotos(null, null)).toEqual([]);
  });

  it("requests resized images", () => {
    expect(roomPhotoUrl("108", "thumb", "https://appointza.com")).toBe("https://appointza.com/api/Files/Get?id=108&w=400");
    expect(roomPhotoUrl("108", "detail", "https://appointza.com")).toBe("https://appointza.com/api/Files/Get?id=108&w=960");
    expect(roomPhotoUrl("https://example.com/a.jpg", "thumb", "")).toBe("https://example.com/a.jpg");
    expect(roomPhotoUrl("javascript:alert(1)", "thumb", "")).toBe("");
  });

  it("uses the room number when the room has no name", () => {
    expect(roomPhotoName({ room_name: " Deluxe ", room_number: "103" })).toBe("Deluxe");
    expect(roomPhotoName({ room_name: "", room_number: "101" })).toBe("Room 101");
  });

  it("renders lazy 4:3 images, a gallery and a placeholder", () => {
    const html = renderToStaticMarkup(createElement(RoomPhotos, {
      mainPhoto: "108", gallery: ["108", "109"], name: "Deluxe Double Room", swipe: true,
    }));
    expect(html.match(/<img /g)).toHaveLength(2);
    expect(html).toContain('alt="Deluxe Double Room"');
    expect(html).toContain('loading="lazy"');
    expect(html).toContain("object-cover");
    expect(html).toContain("aspect-ratio:4 / 3");

    const empty = renderToStaticMarkup(createElement(RoomPhotos, { mainPhoto: "", name: "Room 101" }));
    expect(empty).not.toContain("<img ");
    expect(empty).toContain('data-testid="room-photo-placeholder"');
    expect(empty).toContain('aria-label="Room 101"');
  });

  it("adds photos to business site room templates", () => {
    const room = new OrganisationRoom();
    room.id = 1;
    room.room_number = "103";
    room.room_name = "Deluxe";
    room.main_photo = "108";
    room.gallery_photos = ["108", "109"];
    const [item] = buildTemplateRooms([room], 35, 37, "https://appointza.com", "/placeholder.svg");
    expect(item.image_url).toBe("https://appointza.com/api/Files/Get?id=108&w=400");

    const existing = prepareTemplateRoomPhotos('<article><img src="{{room.main_photo}}" alt="{{room.name}}" /><h3>{{room.name}}</h3></article>', item);
    expect(existing).toContain("w=400");
    expect(existing.match(/<img /g)).toHaveLength(2);

    const missing = prepareTemplateRoomPhotos("<article><h3>{{room.name}}</h3></article>", item);
    expect(missing).toMatch(/^<article><div data-room-photos/);
  });
});
