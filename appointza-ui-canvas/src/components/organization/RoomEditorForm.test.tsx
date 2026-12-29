import { describe, it, expect, vi, afterEach } from "vitest";
import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { RoomEditorForm } from "./RoomEditorForm";
import { OrganisationRoom, RoomBookingRulesData } from "@/models/hospitality.model";

vi.mock("@/components/organization/OrgImageAssetField", () => ({
  OrgImageAssetField: () => <div data-testid="mock-image-field" />,
}));

vi.mock("@/components/organization/RoomCardPreview", () => ({
  RoomCardPreview: () => <div data-testid="mock-room-preview" />,
}));

function makeRoom(overrides: Partial<OrganisationRoom> = {}): OrganisationRoom {
  const room = new OrganisationRoom();
  room.organisation_id = 35;
  room.organisation_location_id = 37;
  room.room_number = "101";
  room.room_name = "Deluxe 101";
  room.room_type = "deluxe";
  return Object.assign(room, overrides);
}

let container: HTMLDivElement | null = null;
let root: Root | null = null;

function mount(element: React.ReactElement) {
  container = document.createElement("div");
  document.body.appendChild(container);
  root = createRoot(container);
  act(() => {
    root!.render(element);
  });
  return container;
}

function setNativeValue(el: HTMLInputElement | HTMLTextAreaElement, value: string) {
  const proto = el instanceof HTMLTextAreaElement ? HTMLTextAreaElement.prototype : HTMLInputElement.prototype;
  const setter = Object.getOwnPropertyDescriptor(proto, "value")?.set;
  setter?.call(el, value);
  el.dispatchEvent(new Event("input", { bubbles: true }));
}

afterEach(() => {
  if (root) {
    act(() => root!.unmount());
    root = null;
  }
  if (container) {
    container.remove();
    container = null;
  }
});

describe("RoomEditorForm (QA Dec 29 r2 #3)", () => {
  it("renders for a new room and updates room_code to room-999 and description", () => {
    const onChange = vi.fn();
    const draft = makeRoom({ id: 0, room_number: "", room_name: "" });

    const el = mount(
      <RoomEditorForm
        draft={draft}
        onChange={onChange}
        onSave={vi.fn()}
        onCancel={vi.fn()}
        saving={false}
      />,
    );

    const desc = el.querySelector("#room-description") as HTMLTextAreaElement | null;
    expect(desc).not.toBeNull();
    act(() => setNativeValue(desc!, "Quiet garden view"));
    expect(onChange).toHaveBeenCalledWith(
      expect.objectContaining({
        booking_rules: expect.objectContaining({ description: "Quiet garden view" }),
      }),
    );

    const numInput = el.querySelectorAll('input')[1] as HTMLInputElement | null;
    expect(numInput).not.toBeNull();
    act(() => setNativeValue(numInput!, "999"));
    expect(onChange).toHaveBeenCalledWith(
      expect.objectContaining({
        room_number: "999",
        booking_rules: expect.objectContaining({ room_code: "room-999" }),
      }),
    );
  });

  it("renders for an existing room with object booking_rules", () => {
    const rules = new RoomBookingRulesData();
    rules.room_code = "room-101";
    rules.description = "Existing description";
    const draft = makeRoom({ id: 1, booking_rules: rules });

    const el = mount(
      <RoomEditorForm
        draft={draft}
        onChange={vi.fn()}
        onSave={vi.fn()}
        onCancel={vi.fn()}
        saving={false}
      />,
    );

    const desc = el.querySelector("#room-description") as HTMLTextAreaElement | null;
    expect(desc?.value).toBe("Existing description");
  });

  it("renders without crashing when booking_rules is null", () => {
    const draft = makeRoom({ id: 2, booking_rules: null as unknown as RoomBookingRulesData });

    const el = mount(
      <RoomEditorForm
        draft={draft}
        onChange={vi.fn()}
        onSave={vi.fn()}
        onCancel={vi.fn()}
        saving={false}
      />,
    );

    const desc = el.querySelector("#room-description") as HTMLTextAreaElement | null;
    expect(desc?.value).toBe("");
  });

  it("renders without crashing when booking_rules is a JSON string", () => {
    const draft = makeRoom({
      id: 3,
      booking_rules: JSON.stringify({ room_code: "room-103", description: "From JSON string" }) as unknown as RoomBookingRulesData,
    });

    const el = mount(
      <RoomEditorForm
        draft={draft}
        onChange={vi.fn()}
        onSave={vi.fn()}
        onCancel={vi.fn()}
        saving={false}
      />,
    );

    const desc = el.querySelector("#room-description") as HTMLTextAreaElement | null;
    expect(desc?.value).toBe("From JSON string");
  });
});
