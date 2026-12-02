import { NavLink, useNavigate } from "react-router";
import { CREATE_ACTIONS } from "../../app/createActions";
import { Icon } from "../ui/Icon";
import { Menu, MenuHeading, MenuItem } from "../ui/Menu";

const tabClass = ({ isActive }: { isActive: boolean }) => (isActive ? "on" : undefined);

/** Phone only (≤ 680 px): Home, Streams, Create, Sessions, More. */
export function MobileTabBar({ onOpenNav }: { onOpenNav: () => void }) {
  const navigate = useNavigate();
  return (
    <nav className="tabbar" aria-label="Mobile navigation">
      <NavLink to="/" end className={tabClass}>
        <Icon name="home" />
        Home
      </NavLink>
      <NavLink to="/streams" className={tabClass}>
        <Icon name="radio" />
        Streams
      </NavLink>
      <Menu wrapperStyle={{ display: "contents" }} triggerClassName="fab" triggerLabel="Create" trigger={<Icon name="plus" />} menuStyle={{ bottom: 78, top: "auto", right: 12, position: "fixed" }}>
        <MenuHeading>Quick actions</MenuHeading>
        {CREATE_ACTIONS.map((a) => (
          <MenuItem key={a.label} icon={a.icon} added={a.added} onSelect={() => navigate(a.to)}>
            {a.label}
          </MenuItem>
        ))}
      </Menu>
      <NavLink to="/sessions" className={tabClass}>
        <Icon name="pad" />
        Sessions
      </NavLink>
      <button type="button" onClick={onOpenNav}>
        <Icon name="menu" />
        More
      </button>
    </nav>
  );
}
