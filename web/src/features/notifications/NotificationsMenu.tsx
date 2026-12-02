import { useNavigate } from "react-router";
import { Button } from "../../components/ui/Button";
import { cx } from "../../components/ui/cx";
import { Icon } from "../../components/ui/Icon";
import { Menu, useCloseMenu } from "../../components/ui/Menu";
import { ago } from "../community/format";
import { useNotifications, useReadAll, type HubNotification } from "./api";

/** The bell in the top bar: unread dot, the latest notifications and "Mark all as read". */
export function NotificationsMenu() {
  const { data, isPending } = useNotifications();
  const readAll = useReadAll();
  const unread = data?.unread ?? 0;
  const items = data?.items ?? [];
  return (
    <Menu
      triggerClassName="ib"
      triggerLabel={unread > 0 ? `Notifications, ${unread} unread` : "Notifications"}
      menuClassName="notif"
      trigger={
        <>
          <Icon name="bell" />
          {unread > 0 && <span className="dot" />}
        </>
      }
    >
      <div className="nh">
        <b>Notifications</b>
        {unread > 0 && (
          <Button size="sm" variant="ghost" disabled={readAll.isPending} onClick={() => readAll.mutate()}>
            Mark all as read
          </Button>
        )}
      </div>
      {items.length > 0 ? (
        items.map((n) => <Item key={n.id} item={n} />)
      ) : (
        <div className="nitem">
          <span className="nico">
            <Icon name={data ? "check" : isPending ? "clock" : "warn"} size="sm" />
          </span>
          <div>
            <p>{data ? "You're all caught up." : isPending ? "Loading notifications…" : "Could not load your notifications."}</p>
            {data ? <small>New follows, clips and alerts show up here.</small> : !isPending && <small>We try again by ourselves in a few minutes.</small>}
          </div>
        </div>
      )}
    </Menu>
  );
}

function Item({ item }: { item: HubNotification }) {
  const navigate = useNavigate();
  const close = useCloseMenu();
  return (
    <button
      type="button"
      role="menuitem"
      className={cx("nitem", item.unread && "unread")}
      style={{ width: "100%", textAlign: "left" }}
      onClick={() => {
        close();
        void navigate(item.link);
      }}
    >
      <span className="nico">
        <Icon name={item.icon} size="sm" />
      </span>
      <div>
        <p>{item.title.map((s, i) => (s.bold ? <b key={i}>{s.text}</b> : <span key={i}>{s.text}</span>))}</p>
        <small>{ago(item.createdAt)}</small>
      </div>
    </button>
  );
}
