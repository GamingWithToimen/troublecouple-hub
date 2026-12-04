import { useNavigate } from "react-router";
import { CREATE_ACTIONS } from "../../app/createActions";
import { Avatar } from "../ui/Avatar";
import { Icon } from "../ui/Icon";
import { Menu, MenuHeading, MenuItem, MenuSeparator } from "../ui/Menu";
import { useToast } from "../ui/Toast";
import { TEAM_ROLE_LABEL, useLogout, useSession } from "../../features/auth/api";
import { GlobalSearch } from "../../features/search/GlobalSearch";
import { NotificationsMenu } from "../../features/notifications/NotificationsMenu";

const ACCOUNT_GRADIENT = "linear-gradient(135deg,#7c3aed,#2563eb)";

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
      <GlobalSearch />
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
        {CREATE_ACTIONS.map((a) => (
          <MenuItem key={a.label} icon={a.icon} shortcut={a.shortcut} added={a.added} onSelect={() => navigate(a.to)}>
            {a.label}
          </MenuItem>
        ))}
      </Menu>
      <NotificationsMenu />
      {/* One shared hub account (decision D2c): no "Switch account". */}
      <Menu
        triggerClassName="me"
        trigger={
          <>
            {/* Named by its visible text, with this prefix for screen readers (axe label-content-name-mismatch). */}
            <span className="sr">Account menu: </span>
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
