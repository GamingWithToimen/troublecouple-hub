import { useNavigate } from "react-router";
import { Avatar } from "../ui/Avatar";
import { Icon } from "../ui/Icon";
import { Menu, MenuHeading, MenuItem, MenuSeparator } from "../ui/Menu";
import { useToast } from "../ui/Toast";
import { TEAM_ROLE_LABEL, useLogout, useSession } from "../../features/auth/api";

const ACCOUNT_GRADIENT = "linear-gradient(135deg,#8b5cf6,#3b82f6)";

/** Sticky top bar: page title, search, Create, notifications and the account menu. */
export function TopBar({ title, onOpenNav }: { title: string; onOpenNav: () => void }) {
  const navigate = useNavigate();
  const toast = useToast();
  const { data: session } = useSession();
  const logout = useLogout();
  const name = session?.user.displayName ?? "TroubleCouple";
  const role = session ? TEAM_ROLE_LABEL[session.user.teamRole] : "Owner";
  const login = session?.user.twitchLogin ?? "troublecouple";
  const signOut = () => logout.mutate(undefined, { onSettled: () => navigate("/sign-in", { replace: true }) });

  return (
    <header className="top">
      <button type="button" className="ib menu-btn" aria-label="Open menu" onClick={onOpenNav}>
        <Icon name="menu" />
      </button>
      <h1>{title}</h1>
      <div className="search mw">
        <Icon name="search" />
        {/* Global search is wired in Phase 10; the field and its shortcut hint are already in place. */}
        <input type="search" placeholder="Search streams, clips, members…" autoComplete="off" aria-label="Search" />
        <span className="kbd">/</span>
      </div>
      <Menu
        wrapperClassName="qa-top"
        triggerClassName="btn pri"
        triggerLabel="Create"
        trigger={
          <>
            <Icon name="plus" />
            <span className="qaitems">Create</span>
          </>
        }
      >
        <MenuHeading>Quick actions</MenuHeading>
        <MenuItem icon="radio" shortcut="S" onSelect={() => navigate("/streams?new=1")}>
          Schedule a stream
        </MenuItem>
        <MenuItem icon="pad" shortcut="G" onSelect={() => navigate("/sessions?new=1")}>
          Plan a gaming session
        </MenuItem>
        <MenuItem icon="cal" added onSelect={() => navigate("/community?event=new")}>
          Create community event
        </MenuItem>
        <MenuItem icon="discord" onSelect={() => navigate({ search: "?announce=1" })}>
          Post Discord announcement
        </MenuItem>
        <MenuItem icon="scissors" onSelect={() => navigate("/clips")}>
          Review new clips
        </MenuItem>
      </Menu>
      <Menu triggerClassName="ib" triggerLabel="Notifications" menuClassName="notif" trigger={<Icon name="bell" />}>
        <div className="nh">
          <b>Notifications</b>
        </div>
        <div className="nitem">
          <span className="nico">
            <Icon name="check" size="sm" />
          </span>
          <div>
            <p>You&apos;re all caught up.</p>
            <small>New follows, clips and alerts show up here.</small>
          </div>
        </div>
      </Menu>
      {/* One shared hub account (decision D2c): no "Switch account". */}
      <Menu
        triggerClassName="me"
        triggerLabel="Account menu"
        trigger={
          <>
            <Avatar name={name} size="sm" background={ACCOUNT_GRADIENT} initialOverride={name.charAt(0).toUpperCase()} />
            <span className="who">
              <b>{name}</b>
              <small>{role}</small>
            </span>
            <Icon name="down" size="sm" className="dim" />
          </>
        }
      >
        <MenuHeading>Signed in as</MenuHeading>
        <div className="mi" style={{ pointerEvents: "none" }}>
          <Avatar name={name} size="xs" background={ACCOUNT_GRADIENT} initialOverride={name.charAt(0).toUpperCase()} />
          <span>
            <b>{name}</b>
            <br />
            <span className="dim" style={{ fontSize: 12 }}>
              {role} · {login}
            </span>
          </span>
        </div>
        <MenuSeparator />
        <MenuItem icon="cog" onSelect={() => navigate("/settings")}>
          Settings
        </MenuItem>
        <MenuItem icon="layers" onSelect={() => navigate("/design-system")}>
          Design system
        </MenuItem>
        <MenuItem icon="zap" onSelect={() => toast({ kind: "info", title: "Keyboard shortcuts", body: "Press / to search, S to schedule a stream, G to plan a session." })}>
          Keyboard shortcuts
        </MenuItem>
        <MenuSeparator />
        <MenuItem icon="out" danger onSelect={signOut}>
          Sign out
        </MenuItem>
      </Menu>
    </header>
  );
}
