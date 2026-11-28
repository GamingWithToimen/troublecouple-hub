import { useState, type CSSProperties, type ReactNode } from "react";
import { KpiTile } from "../../components/data/KpiTile";
import { TwitchDisconnectedBanner, IntegrationStatusPill } from "../../components/layout/IntegrationBanner";
import { MediaCard } from "../../components/media/MediaCard";
import { Alert } from "../../components/ui/Alert";
import { Badge, ROLE_LABELS, type Role } from "../../components/ui/Badge";
import { Button } from "../../components/ui/Button";
import { EmptyState } from "../../components/ui/EmptyState";
import { Icon, type IconName } from "../../components/ui/Icon";
import { Menu, MenuItem, MenuSeparator } from "../../components/ui/Menu";
import { SegmentedControl } from "../../components/ui/SegmentedControl";
import { Skeleton, Spinner } from "../../components/ui/Skeleton";
import { Stepper } from "../../components/ui/Stepper";
import { Switch, Checkbox } from "../../components/ui/Switch";
import { Tabs } from "../../components/ui/Tabs";
import { Tag } from "../../components/ui/Tag";
import { Select, TextField } from "../../components/ui/TextField";
import { useToast } from "../../components/ui/Toast";
import { GameCard } from "../sessions/GameCard";
import { IntegrationCard } from "../settings/IntegrationCard";
import { DESIGN_SYSTEM_NOW, sampleClip, sampleSession } from "./sampleData";

// Living style guide, rebuilt from the prototype's #design-system page. It is the visual regression reference.

const SECTIONS: [string, string][] = [
  ["colour", "Colour"],
  ["type", "Typography"],
  ["space", "Spacing & radius"],
  ["buttons", "Buttons"],
  ["inputs", "Inputs"],
  ["menus", "Dropdowns & tabs"],
  ["badges", "Badges"],
  ["cards", "Cards"],
  ["overlays", "Modals, tooltips & toasts"],
  ["states", "Empty, loading & error"],
  ["integrations", "Integration states"],
  ["responsive", "Responsive"],
  ["inventory", "Component inventory"],
  ["review", "Review notes"],
];

function Section({ id, title, intro, children }: { id: string; title: string; intro: string; children: ReactNode }) {
  return (
    <section className="card dssec" id={`ds-${id}`}>
      <h3>{title}</h3>
      <p>{intro}</p>
      {children}
    </section>
  );
}

const Label = ({ children, style }: { children: ReactNode; style?: CSSProperties }) => (
  <div className="dslabel" style={style}>
    {children}
  </div>
);

function Swatch({ name, value, use }: { name: string; value: string; use: string }) {
  return (
    <div className="swc">
      <i style={{ background: value }} />
      <div>
        <b>{name}</b>
        <span>
          {value} · {use}
        </span>
      </div>
    </div>
  );
}

const SURFACES: [string, string, string][] = [
  ["bg", "#08080c", "App background"],
  ["surface-1", "#0f0f15", "Cards, sidebar"],
  ["surface-2", "#15151d", "Hover, inset"],
  ["surface-3", "#1c1c26", "Chips, tracks"],
  ["surface-4", "#262633", "Selected"],
  ["line", "#22222d", "Borders"],
];
const TEXT: [string, string, string][] = [
  ["ink", "#eeeef4", "Primary text, 16.9:1"],
  ["ink-2", "#acacbf", "Secondary, 8.6:1"],
  ["ink-3", "#8484a0", "Meta and labels, 5.3:1"],
];
const BRAND: [string, string, string][] = [
  ["accent", "#8b5cf6", "Primary actions, focus"],
  ["accent-2", "#a78bfa", "Accent text and icons"],
  ["blue", "#3b82f6", "Support, gradients"],
  ["cyan", "#38bdf8", "Secondary series"],
  ["live", "#f43f5e", "Live only"],
  ["success", "#22c55e", "Connected, scheduled"],
  ["warning", "#f5a524", "Draft, needs attention"],
  ["danger", "#f04848", "Errors, destructive"],
  ["discord", "#5865f2", "Discord surfaces"],
  ["twitch", "#9146ff", "Twitch connect"],
];

const TYPE_ROWS: [string, ReactNode][] = [
  ["Display · Sora 600 · 36/40", <span style={{ fontFamily: "var(--fd)", fontSize: 36, fontWeight: 600, letterSpacing: "-.03em" }}>Good afternoon, Tijme</span>],
  ["H1 page title · Sora 600 · 20", <span style={{ fontFamily: "var(--fd)", fontSize: 20, fontWeight: 600 }}>Stream Management</span>],
  ["H3 card title · Sora 600 · 16", <span style={{ fontFamily: "var(--fd)", fontSize: 16, fontWeight: 600 }}>Upcoming streams</span>],
  ["KPI · Sora 600 · 30 tabular", <span style={{ fontFamily: "var(--fd)", fontSize: 30, fontWeight: 600, fontVariantNumeric: "tabular-nums" }}>8,412</span>],
  ["Body · Inter 400 · 14/21", <span>The final chapter. Chat picks a punishment for every fail.</span>],
  ["Label · Inter 600 · 13", <span style={{ fontSize: 13, fontWeight: 600 }}>Planned start</span>],
  ["Meta · Inter 400 · 13 ink-3", <span className="dim" style={{ fontSize: 13 }}>Clipped by pixelpanda_ · 2 days ago</span>],
];

const RADII: [string, string][] = [
  ["6", "Chips, small"],
  ["10", "Buttons, inputs"],
  ["14", "Cards"],
  ["20", "Modals, phone"],
];

const RESPONSIVE: [string, string, IconName, [number, number]][] = [
  ["Desktop · 1100px and up", "Expanded sidebar with labels, collapsible to a 76px rail. Two-column page grids, full tables.", "monitor", [1440, 900]],
  ["Tablet · 681 to 1100px", "Icon rail with hover labels. Page grids stack to one column, KPI rows go to two, search collapses to an icon.", "tablet", [834, 1112]],
  ["Mobile · up to 680px", "Sidebar becomes a drawer, bottom tab bar with a create button, tables become stacked rows, modals become bottom sheets.", "phone", [390, 844]],
];

/** Opens this page in a window of the device size: the real-app counterpart of the prototype's device switch. */
const preview = ([w, h]: [number, number]) => window.open(window.location.href, "_blank", `popup,width=${w},height=${h}`);

const INVENTORY: [string, string, string][] = [
  ["AppShell, Sidebar, TopBar, MobileTabBar", "collapsed, activeRoute, badges, integrationStatus", "Every page"],
  ["PageHeader", "description, actions (one primary)", "Every page"],
  ["Card, CardHeader", "title, subtitle, action link", "Every page"],
  ["Button", "variant: primary | secondary | ghost | danger | confirm | twitch | discord · size: sm | md | lg · icon, loading, disabled", "Every page"],
  ["Badge", "status: live | scheduled | draft | ended | cancelled | open | soon | full | connected | disconnected | error | unavailable · role variants", "Every page"],
  ["KpiTile", "label, value, delta, previous, sparkline", "Overview, Analytics, Community"],
  ["LineChart", "series[] (line | area | bar | dashed), labels, tooltip formatter, annotation", "Overview, Analytics, Discord"],
  ["BarList, Heatmap", "rows, value formatter", "Analytics"],
  ["StreamCalendar, StreamDetail, StreamForm", "month, selected stream, onCreate on empty day", "Stream Management"],
  ["MediaCard, ClipFilters", "clip, layout: grid | list", "Overview, Content & Clips"],
  ["GameCard, SessionHero, SessionForm, JoinButton", "session, joined, waitlisted, full", "Gaming Sessions"],
  ["MemberTable, MemberDrawer, ModQueue", "members, role filter, queue items", "Community"],
  ["IntegrationCard, ConnectFlow, IntegrationBanner", "provider, state, steps", "Settings, Discord, all Twitch pages"],
  ["Modal, Drawer, Toast, Menu, Tooltip, Tabs, SegmentedControl", "open, onClose; toast kind: success | error | info, undo", "Everywhere"],
  ["EmptyState, Skeleton, ErrorBox", "icon, title, body, action · ErrorBox tone: error | warning | info", "Everywhere"],
];

const REVIEW: [string, string][] = [
  ["Added screens", "Sign-in with Twitch and a first-run setup step; disconnected states for Twitch (banner on Overview, Streams, Clips, Analytics) and Discord (Overview card and Discord page); a failed-connection screen."],
  ["Calmer dashboard", "The header keeps one primary action. Secondary actions moved into a Quick actions block with their to-do counts, which also fills the empty space under Last 7 days."],
  ["Consistent badges", 'Sidebar counts now only mean "needs your attention" (drafts, clips to review, held messages, integration problems). All status badges carry a dot and a word. Full sessions are amber, not red, because full is not an error.'],
  ["Clearer joining", 'A joined session shows a "You\'re in" badge next to a quiet Leave button, instead of one button with two meanings.'],
  ["Readable charts", "Rounder axis ticks, readable retention labels (15m, 1h, 1h30), one delta format (▲ / ▼ with the previous value) everywhere, and text descriptions for screen readers."],
  ["Interaction states", "Dates in the past are rejected in stream and session forms, analytics shows a skeleton while a range loads, and table rows and calendar days work with the keyboard."],
  ["Mobile and tablet", "Header actions fill the width, the stream detail image no longer spills out of its card, a lone KPI spans the row, and tapping a calendar day on a phone opens that day's stream."],
];

export function DesignSystemPage() {
  const toast = useToast();
  const [steps, setSteps] = useState(4);
  const [range, setRange] = useState("7d");
  const [tab, setTab] = useState("up");
  const [loading, setLoading] = useState(false);
  const [switchOn, setSwitchOn] = useState(true);
  const [switchOff, setSwitchOff] = useState(false);
  const [checked, setChecked] = useState(true);

  const jump = (id: string) => (e: React.MouseEvent) => {
    e.preventDefault();
    document.getElementById(`ds-${id}`)?.scrollIntoView({ behavior: "smooth", block: "start" });
  };

  return (
    <>
      <div className="ph">
        <div className="tx">
          <h2>Design system</h2>
          <p>The tokens and components every TroubleCouple Hub screen is built from. Names map one-to-one to CSS variables and React components, so this page doubles as the hand-off reference.</p>
        </div>
      </div>
      <nav className="dsnav" aria-label="Design system sections">
        {SECTIONS.map(([id, title]) => (
          <a key={id} href={`#ds-${id}`} onClick={jump(id)}>
            {title}
          </a>
        ))}
      </nav>

      <Section id="colour" title="Colour" intro="Near-black surfaces in four steps, one leading accent (purple, swappable in Appearance), electric blue as support. Red is reserved for live and destructive actions; green and amber only describe state.">
        <Label>Surfaces</Label>
        <div className="swg">{SURFACES.map(([n, v, u]) => <Swatch key={n} name={n} value={v} use={u} />)}</div>
        <Label style={{ marginTop: 18 }}>Text</Label>
        <div className="swg">{TEXT.map(([n, v, u]) => <Swatch key={n} name={n} value={v} use={u} />)}</div>
        <Label style={{ marginTop: 18 }}>Brand and state</Label>
        <div className="swg">{BRAND.map(([n, v, u]) => <Swatch key={n} name={n} value={v} use={u} />)}</div>
      </Section>

      <Section id="type" title="Typography" intro="Sora for titles and numbers that should feel like a scoreboard; Inter for everything you read or click. Minimum size 12px for meta, 14px for interface text.">
        {TYPE_ROWS.map(([label, sample]) => (
          <div className="typerow" key={label}>
            <span>{label}</span>
            {sample}
          </div>
        ))}
      </Section>

      <Section id="space" title="Spacing & radius" intro="A 4px base. Cards use 20px padding and 20px gaps; 16px on phones. Radius grows with the size of the object.">
        <div className="g c2">
          <div>
            {[4, 8, 12, 16, 20, 24, 32, 48].map((n) => (
              <div className="spc" key={n}>
                <b>{n}px</b>
                <i style={{ width: n * 3 }} />
                <span className="dim">space-{n / 4}</span>
              </div>
            ))}
          </div>
          <div className="demo" style={{ alignItems: "flex-end" }}>
            {RADII.map(([r, l]) => (
              <div style={{ textAlign: "center" }} key={r}>
                <div style={{ width: 84, height: 84, borderRadius: `${r}px`, background: "var(--s3)", border: "1px solid var(--line2)" }} />
                <div style={{ fontSize: 13, marginTop: 6 }}>
                  <b>{r}px</b>
                  <br />
                  <span className="dim">{l}</span>
                </div>
              </div>
            ))}
            <div style={{ textAlign: "center" }}>
              <div style={{ width: 84, height: 84, borderRadius: 14, background: "var(--s1)", boxShadow: "var(--sh2)", border: "1px solid var(--line)" }} />
              <div style={{ fontSize: 13, marginTop: 6 }}>
                <b>Elevation 2</b>
                <br />
                <span className="dim">Menus</span>
              </div>
            </div>
            <div style={{ textAlign: "center" }}>
              <div style={{ width: 84, height: 84, borderRadius: 14, background: "var(--acc)", boxShadow: "var(--glow)" }} />
              <div style={{ fontSize: 13, marginTop: 6 }}>
                <b>Accent glow</b>
                <br />
                <span className="dim">Primary only</span>
              </div>
            </div>
          </div>
        </div>
      </Section>

      <Section id="buttons" title="Buttons" intro="One primary action per view. The glow is only used on primary buttons so the main action always reads first.">
        <Label>Variants</Label>
        <div className="demo">
          <Button variant="primary" icon="plus">Primary</Button>
          <Button>Secondary</Button>
          <Button variant="ghost">Ghost</Button>
          <Button variant="danger" icon="trash" iconSize="sm">Destructive</Button>
          <Button variant="confirm" icon="check" iconSize="sm">Confirm</Button>
          <Button variant="twitch" icon="radio" iconSize="sm">Connect Twitch</Button>
          <Button variant="discord" icon="discord" iconSize="sm">Connect Discord</Button>
        </div>
        <Label style={{ marginTop: 18 }}>Sizes and states</Label>
        <div className="demo">
          <Button variant="primary" size="lg">Large 48</Button>
          <Button variant="primary">Default 40</Button>
          <Button variant="primary" size="sm">Small 32</Button>
          <Button icon="edit" label="Edit" />
          <Button variant="primary" disabled>Disabled</Button>
          <Button variant="primary" loading>Saving</Button>
          <Button
            loading={loading}
            onClick={() => {
              setLoading(true);
              setTimeout(() => setLoading(false), 1400);
            }}
          >
            Click to load
          </Button>
        </div>
      </Section>

      <Section id="inputs" title="Inputs" intro="42px fields with a visible edge, labels above, help or error below. Focus uses the accent ring; errors replace the hint and never rely on colour alone.">
        <div className="frm">
          <div className="three">
            <TextField label="Default" placeholder="Stream title" hint="Shown on Twitch" />
            <TextField label="Error" defaultValue="" error="Give the stream a title" />
            <TextField label="Disabled" defaultValue="troublecouple" disabled />
          </div>
          <div className="three">
            <Select label="Select" options={["Lethal Company", "Valorant"]} />
            <TextField label="With icon" icon="search" placeholder="Search" />
            <Stepper label="Stepper" value={steps} min={2} max={32} onChange={setSteps} />
          </div>
          <div className="row" style={{ gap: 28 }}>
            <Switch label="Switch on" checked={switchOn} onChange={setSwitchOn} />
            <Switch label="Switch off" checked={switchOff} onChange={setSwitchOff} />
            <Switch label="Disabled" checked={false} disabled />
            <Checkbox label="Checkbox" checked={checked} onChange={setChecked} />
          </div>
        </div>
      </Section>

      <Section id="menus" title="Dropdowns & tabs" intro="Menus open below their trigger, close on outside click or Escape. Tabs switch views inside a page; segmented controls switch filters or modes.">
        <div className="g c2">
          <div>
            <Label>Dropdown</Label>
            <Menu trigger="Stream actions" align="left" wrapperStyle={{ display: "inline-block" }}>
              <MenuItem icon="edit">Edit stream</MenuItem>
              <MenuItem icon="copy" shortcut="D">Duplicate</MenuItem>
              <MenuItem icon="share">Share schedule</MenuItem>
              <MenuSeparator />
              <MenuItem icon="ban" danger>Cancel stream</MenuItem>
            </Menu>
          </div>
          <div>
            <Label>Segmented</Label>
            <SegmentedControl label="Range" value={range} onChange={setRange} options={[["7d", "7 days"], ["30d", "30 days"], ["90d", "90 days"]]} />
          </div>
        </div>
        <Label style={{ marginTop: 18 }}>Tabs</Label>
        <Tabs
          value={tab}
          onChange={setTab}
          tabs={[
            { value: "up", label: "Upcoming", count: 6 },
            { value: "mine", label: "Joined by me", count: 2 },
            { value: "past", label: "Past sessions", count: 5 },
          ]}
        />
      </Section>

      <Section id="badges" title="Badges" intro="Status badges carry a dot and a word, so state is never colour only. Role badges have no dot.">
        <Label>Stream and session status</Label>
        <div className="demo">
          {(["live", "scheduled", "draft", "ended", "cancelled"] as const).map((s) => (
            <Badge key={s} status={s} />
          ))}
          <span className="bd open">Open</span>
          <span className="bd soon">Starting soon</span>
          <span className="bd full">Full</span>
        </div>
        <Label style={{ marginTop: 14 }}>Integration status</Label>
        <div className="demo">
          {(["connected", "disconnected", "error", "unavailable"] as const).map((s) => (
            <Badge key={s} status={s} />
          ))}
        </div>
        <Label style={{ marginTop: 14 }}>Roles and content</Label>
        <div className="demo">
          {(Object.keys(ROLE_LABELS) as Role[]).map((r) => (
            <Badge key={r} role={r} />
          ))}
          <Badge tone="clip">Clip</Badge>
          <Badge tone="highlight">Highlight</Badge>
          <Tag>Tag</Tag>
          <Tag onRemove={() => {}}>Removable</Tag>
        </div>
      </Section>

      <Section id="cards" title="Cards" intro="One card style: surface-1, 1px line, 14px radius. Media cards drop the frame and let the thumbnail carry the shape.">
        <div className="g c3">
          <KpiTile icon="eye" label="Average viewers" value="205" current={205} previous={186} style={{ background: "var(--s2)" }} spark={[150, 168, 176, 189, 198, 241, 168, 212]} />
          <MediaCard clip={sampleClip} now={DESIGN_SYSTEM_NOW} />
          <GameCard session={sampleSession} now={DESIGN_SYSTEM_NOW} me="Tijme" />
        </div>
      </Section>

      <Section id="overlays" title="Modals, tooltips & toasts" intro="Modals for focused tasks (create, edit, connect), drawers for details you inspect next to a list, toasts for feedback after an action. On phones, modals become bottom sheets.">
        <div className="demo">
          <a className="btn" href="/sign-in">
            <Icon name="user" size="sm" />
            Open sign-in screen
          </a>
          <Button variant="primary" onClick={() => toast({ kind: "info", title: "Create-stream modal", body: "The stream form arrives in Phase 4." })}>
            Open create-stream modal
          </Button>
          <Button onClick={() => toast({ kind: "info", title: "Member drawer", body: "The member drawer arrives in Phase 8." })}>Open member drawer</Button>
          <Button onClick={() => toast({ kind: "ok", title: "Stream scheduled", body: "It is on Twitch and posted in #stream-schedule." })}>Success toast</Button>
          <Button onClick={() => toast({ kind: "err", title: "Could not save stream", body: "Twitch did not respond. Your changes are kept, try again." })}>Error toast</Button>
          <Button onClick={() => toast({ kind: "info", title: "Stream deleted", body: "Removed from Twitch and Discord.", undo: () => toast({ kind: "ok", title: "Stream restored" }) })}>
            Info toast with undo
          </Button>
          <button type="button" className="btn ghost" data-tip="Tooltips explain icon-only buttons">
            Hover for tooltip
          </button>
        </div>
      </Section>

      <Section id="states" title="Empty, loading & error" intro="Every list has an empty state that says why it is empty and what to do next. Loading uses skeletons shaped like the content; errors explain the cause and offer a retry.">
        <div className="g c3">
          <EmptyState className="statebox" icon="film" title="No clips yet" action={<Button size="sm">Share clip guide</Button>}>
            Clips your viewers make during streams will appear here automatically.
          </EmptyState>
          <div className="statebox" style={{ padding: 20, display: "flex", flexDirection: "column", gap: 12 }}>
            <Skeleton style={{ aspectRatio: "16/9" }} />
            <Skeleton style={{ height: 14, width: "80%" }} />
            <Skeleton style={{ height: 12, width: "50%" }} />
            <div className="row">
              <Skeleton style={{ width: 28, height: 28, borderRadius: "50%" }} />
              <Skeleton style={{ height: 12, flex: 1 }} />
            </div>
          </div>
          <div className="statebox" style={{ padding: 20, display: "flex", flexDirection: "column", gap: 12 }}>
            <Alert tone="error" title="Could not load analytics">Twitch returned an error (503). Your data is safe; try again in a minute.</Alert>
            <Alert tone="warning" title="StreamElements needs attention">Token expired on 27 Nov.</Alert>
            <Alert tone="info" title="Draft streams are hidden">Publish to show them on Twitch.</Alert>
            <Spinner label="Connecting to Twitch…" size={24} />
          </div>
        </div>
      </Section>

      <Section id="integrations" title="Integration states" intro="Twitch and Discord status is visible in three places: the sidebar footer, a banner on every page that depends on the platform, and Settings. Each state pairs a colour with a word and an action.">
        <div className="stackc" style={{ gap: 12 }}>
          <IntegrationCard provider="twitch" state="connected" />
          <IntegrationCard provider="discord" state="disconnected" />
          <IntegrationCard provider="streamelements" state="error" />
          <IntegrationCard provider="kick" state="unavailable" />
        </div>
        <Label style={{ marginTop: 16 }}>Sidebar status pills</Label>
        <div className="istats" style={{ maxWidth: 240, display: "flex" }}>
          <IntegrationStatusPill name="Twitch" connected />
          <IntegrationStatusPill name="Discord" connected={false} />
        </div>
        <Label style={{ marginTop: 16 }}>Page banner when Twitch is disconnected</Label>
        <TwitchDisconnectedBanner lastSync="today, 14:32" />
      </Section>

      <Section id="responsive" title="Responsive" intro="Desktop is the full experience. Use the Desktop / Tablet / Mobile buttons below to open this page in a window of that size.">
        <div className="g c3">
          {RESPONSIVE.map(([title, text, icon, size]) => (
            <div key={title} style={{ border: "1px solid var(--line)", borderRadius: 12, padding: 16, display: "flex", flexDirection: "column", gap: 8 }}>
              <span className="nico" style={{ background: "color-mix(in srgb,var(--acc) 18%,transparent)", color: "var(--acc2)" }}>
                <Icon name={icon} />
              </span>
              <b>{title}</b>
              <p className="mut" style={{ fontSize: 13 }}>
                {text}
              </p>
              <Button size="sm" style={{ alignSelf: "flex-start", marginTop: "auto" }} onClick={() => preview(size)}>
                Preview
              </Button>
            </div>
          ))}
        </div>
      </Section>

      <Section id="inventory" title="Component inventory" intro="Suggested React components and their props. Every screen in this prototype is composed from these; nothing is one-off except the chart drawings.">
        <div className="tw">
          <table className="stack">
            <thead>
              <tr>
                <th>Component</th>
                <th>Props and variants</th>
                <th className="hide-m">Used on</th>
              </tr>
            </thead>
            <tbody>
              {INVENTORY.map(([c, p, u]) => (
                <tr key={c}>
                  <td>
                    <b>{c}</b>
                  </td>
                  <td className="mut">{p}</td>
                  <td className="hide-m dim">{u}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Section>

      <Section id="review" title="Review notes" intro="What changed in the design review, so the build follows the final version.">
        <div className="g c2" style={{ gap: "12px 32px" }}>
          {REVIEW.map(([t, d]) => (
            <div key={t} style={{ padding: "12px 0", borderTop: "1px solid var(--line)" }}>
              <b>{t}</b>
              <p className="mut" style={{ fontSize: 14, marginTop: 4 }}>
                {d}
              </p>
            </div>
          ))}
        </div>
      </Section>
    </>
  );
}
