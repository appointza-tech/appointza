import { NavLink, Outlet } from "react-router-dom";
import { CalendarDays, PenSquare, Share2 } from "lucide-react";
import { OrganizationPageShell } from "@/components/layout/OrganizationPageShell";
import { cn } from "@/lib/utils";

const links = [
  { to: "/organization/social/accounts", label: "Accounts", icon: Share2 },
  { to: "/organization/social/compose", label: "Composer", icon: PenSquare },
  { to: "/organization/social/calendar", label: "Calendar", icon: CalendarDays },
];

export default function SocialLayout() {
  return (
    <OrganizationPageShell
      title="Social"
      description="Schedule and publish posts for your Appointza business. Connect networks as the owner; permitted staff can draft and schedule."
    >
      <div className="mb-4 flex flex-wrap gap-2">
        {links.map((link) => {
          const Icon = link.icon;
          return (
            <NavLink
              key={link.to}
              to={link.to}
              className={({ isActive }) =>
                cn(
                  "inline-flex items-center gap-2 rounded-md border px-3 py-1.5 text-[13px] font-medium",
                  isActive
                    ? "border-[#528ff0] bg-[#eef4ff] text-[#528ff0]"
                    : "border-[#e6eaf0] bg-white text-[#5b6572] hover:bg-[#f8fafc]",
                )
              }
            >
              <Icon className="size-4" />
              {link.label}
            </NavLink>
          );
        })}
      </div>
      <Outlet />
    </OrganizationPageShell>
  );
}
