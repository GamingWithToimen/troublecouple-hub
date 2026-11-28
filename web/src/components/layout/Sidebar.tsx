import { NavLink } from "react-router";
import { NAV } from "../../app/navigation";
import { Icon } from "../ui/Icon";
import { IntegrationStatusPill } from "./IntegrationBanner";

interface SidebarProps {
  collapsed: boolean;
  onToggleCollapsed: () => void;
}

/** Full sidebar, 76px icon rail (collapsed or ≤ 1100 px) or drawer (≤ 680 px); the CSS container queries pick the mode. */
export function Sidebar({ collapsed, onToggleCollapsed }: SidebarProps) {
  return (
    <aside className="side" aria-label="Main navigation sidebar">
      <NavLink className="brand" to="/">
        <svg className="logo" aria-hidden="true">
          <use href="#logo" />
        </svg>
        <span className="bname">
          TroubleCouple<small>Creator hub</small>
        </span>
      </NavLink>
      <nav className="nav" aria-label="Main navigation">
        {NAV.map(({ group, items }) => (
          <div key={group || "top"} style={{ display: "contents" }}>
            {group && <div className="grp">{group}</div>}
            {items.map((item) => (
              <NavLink key={item.path} to={item.path} end={item.path === "/"} className={({ isActive }) => (isActive ? "ni on" : "ni")} data-label={item.label}>
                <Icon name={item.icon} />
                <span>{item.label}</span>
              </NavLink>
            ))}
          </div>
        ))}
      </nav>
      <div className="sfoot">
        {/* Real integration states arrive with Phase 4 (Twitch) and Phase 7 (Discord). */}
        <div className="istats" aria-label="Integration status">
          <IntegrationStatusPill name="Twitch" connected={false} href="/settings/integrations" />
          <IntegrationStatusPill name="Discord" connected={false} href="/settings/integrations" />
        </div>
        <button type="button" className="collapse-btn" aria-label={collapsed ? "Expand sidebar" : "Collapse sidebar"} onClick={onToggleCollapsed}>
          <Icon name="panel" />
          <span>Collapse</span>
        </button>
      </div>
    </aside>
  );
}
