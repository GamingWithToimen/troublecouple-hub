import type { IconName } from "../components/ui/Icon";

export interface NavItem {
  path: string;
  label: string;
  icon: IconName;
}

// Sidebar groups from the prototype (design-analysis.md §2).
export const NAV: { group: string; items: NavItem[] }[] = [
  { group: "", items: [{ path: "/", label: "Overview", icon: "home" }] },
  {
    group: "Broadcast",
    items: [
      { path: "/streams", label: "Stream Management", icon: "radio" },
      { path: "/clips", label: "Content & Clips", icon: "film" },
    ],
  },
  {
    group: "Community",
    items: [
      { path: "/community", label: "Community", icon: "users" },
      { path: "/discord", label: "Discord", icon: "discord" },
      { path: "/sessions", label: "Gaming Sessions", icon: "pad" },
    ],
  },
  {
    group: "Insights",
    items: [
      { path: "/analytics", label: "Analytics", icon: "chart" },
      { path: "/settings", label: "Settings", icon: "cog" },
    ],
  },
];

/** Top bar titles per first path segment; the browser tab shows "<title> · TroubleCouple Hub" except on the Overview. */
export const TITLES: Record<string, string> = {
  "": "Overview",
  streams: "Stream Management",
  clips: "Content & Clips",
  community: "Community",
  discord: "Discord",
  sessions: "Gaming Sessions",
  analytics: "Analytics",
  settings: "Settings",
  "design-system": "Design system",
};

export const titleFor = (pathname: string) => TITLES[pathname.split("/")[1] ?? ""] ?? "Page not found";
