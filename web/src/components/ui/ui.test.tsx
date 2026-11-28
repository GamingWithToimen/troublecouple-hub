import { act, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { Alert } from "./Alert";
import { Avatar, AvatarStack, avatarBackground, avatarHue } from "./Avatar";
import { Badge } from "./Badge";
import { Button } from "./Button";
import { Card, CardHeader } from "./Card";
import { EmptyState } from "./EmptyState";
import { Icon } from "./Icon";
import { ICON_NAMES } from "./iconNames";
import { Menu, MenuItem } from "./Menu";
import { Modal } from "./Modal";
import { SegmentedControl } from "./SegmentedControl";
import { Skeleton, Spinner } from "./Skeleton";
import { Stepper } from "./Stepper";
import { Switch } from "./Switch";
import { Tabs } from "./Tabs";
import { Tag } from "./Tag";
import { Select, TextField } from "./TextField";
import { ToastProvider, useToast } from "./Toast";

describe("Icon", () => {
  test("uses the prototype sprite and is hidden from screen readers", () => {
    const { container } = render(<Icon name="radio" size="sm" />);
    const svg = container.querySelector("svg");
    expect(svg).toHaveClass("i", "sm");
    expect(svg).toHaveAttribute("aria-hidden", "true");
    expect(svg?.querySelector("use")).toHaveAttribute("href", "#i-radio");
  });

  test("knows every icon of the prototype sprite", () => {
    expect(ICON_NAMES).toHaveLength(57);
    expect(ICON_NAMES).toContain("discord");
  });
});

describe("Button", () => {
  test.each([
    ["primary", "pri"],
    ["ghost", "ghost"],
    ["danger", "dng"],
    ["confirm", "ok"],
    ["twitch", "twitch"],
    ["discord", "discord"],
  ] as const)("variant %s maps to class %s", (variant, cls) => {
    render(<Button variant={variant}>Go</Button>);
    expect(screen.getByRole("button", { name: "Go" })).toHaveClass("btn", cls);
  });

  test("secondary is the plain btn and sizes add sm/lg", () => {
    render(
      <>
        <Button size="sm">Small</Button>
        <Button size="lg">Large</Button>
      </>,
    );
    expect(screen.getByRole("button", { name: "Small" }).className).toBe("btn sm");
    expect(screen.getByRole("button", { name: "Large" }).className).toBe("btn lg");
  });

  test("loading keeps the width, shows the spinner class and blocks clicks", async () => {
    const onClick = vi.fn();
    render(
      <Button variant="primary" loading onClick={onClick}>
        Saving
      </Button>,
    );
    const button = screen.getByRole("button", { name: "Saving" });
    expect(button).toHaveClass("loading");
    expect(button).toHaveAttribute("aria-busy", "true");
    await userEvent.click(button);
    expect(onClick).not.toHaveBeenCalled();
  });

  test("icon-only buttons carry their label and tooltip", () => {
    render(<Button icon="edit" label="Edit stream" />);
    const button = screen.getByRole("button", { name: "Edit stream" });
    expect(button).toHaveClass("btn", "icon");
    expect(button).toHaveAttribute("data-tip", "Edit stream");
  });
});

describe("Badge and Tag", () => {
  test("status badges carry a dot and a word", () => {
    render(<Badge status="scheduled" />);
    const badge = screen.getByText("Scheduled");
    expect(badge).toHaveClass("bd", "scheduled", "d");
  });

  test("integration states use the prototype labels", () => {
    render(<Badge status="error" />);
    expect(screen.getByText("Needs attention")).toHaveClass("bd", "error", "d");
  });

  test("role badges have no dot", () => {
    render(<Badge role="vip" />);
    expect(screen.getByText("VIP")).toHaveClass("bd", "vip");
    expect(screen.getByText("VIP")).not.toHaveClass("d");
  });

  test("a removable tag has a labelled remove button", async () => {
    const onRemove = vi.fn();
    render(<Tag onRemove={onRemove}>Viewer games</Tag>);
    await userEvent.click(screen.getByRole("button", { name: "Remove Viewer games" }));
    expect(onRemove).toHaveBeenCalledOnce();
  });
});

describe("Avatar", () => {
  test("shows the first letter on a gradient derived from the name, like the prototype", () => {
    expect(avatarHue("NachtUil")).toBe(avatarHue("NachtUil"));
    render(<Avatar name="pixelpanda_" size="sm" />);
    const avatar = screen.getByText("P");
    expect(avatar).toHaveClass("av", "sm");
    const h = avatarHue("pixelpanda_");
    expect(avatarBackground("pixelpanda_")).toBe(`linear-gradient(135deg,hsl(${h} 65% 55%),hsl(${(h + 40) % 360} 70% 38%))`);
    expect(avatar.getAttribute("style")).toContain("linear-gradient");
  });

  test("a stack shows at most n avatars and a +count", () => {
    render(<AvatarStack names={["a1", "b2", "c3", "d4", "e5", "f6", "g7"]} max={5} />);
    expect(screen.getByText("+2")).toHaveClass("av", "xs", "more");
  });
});

describe("Card", () => {
  test("header shows title, subtitle and action", () => {
    render(
      <Card>
        <CardHeader title="Upcoming streams" subtitle="Next 14 days" action={<a href="#x">View all</a>} />
      </Card>,
    );
    expect(screen.getByRole("heading", { name: /Upcoming streams/ })).toBeInTheDocument();
    expect(screen.getByText("Next 14 days")).toHaveClass("sub");
    expect(screen.getByRole("link", { name: "View all" })).toBeInTheDocument();
  });
});

describe("Inputs", () => {
  test("label, hint and error: the error replaces the hint and is announced", () => {
    const { rerender } = render(<TextField label="Title" hint="Shown on Twitch" />);
    const input = screen.getByLabelText("Title");
    expect(screen.getByText("Shown on Twitch")).toBeInTheDocument();
    expect(input).toHaveAttribute("aria-invalid", "false");

    rerender(<TextField label="Title" hint="Shown on Twitch" error="Give the stream a title" />);
    expect(screen.queryByText("Shown on Twitch")).not.toBeInTheDocument();
    expect(screen.getByLabelText("Title")).toHaveAttribute("aria-invalid", "true");
    expect(screen.getByLabelText("Title")).toHaveAccessibleDescription("Give the stream a title");
  });

  test("select uses the prototype class", () => {
    render(<Select label="Game" options={["Lethal Company", "Valorant"]} />);
    expect(screen.getByLabelText("Game")).toHaveClass("sel");
  });

  test("switch toggles and keeps its label", async () => {
    const Demo = () => {
      const [on, setOn] = useState(false);
      return <Switch label="Post a go-live alert" checked={on} onChange={setOn} />;
    };
    render(<Demo />);
    const sw = screen.getByRole("switch", { name: "Post a go-live alert" });
    expect(sw).not.toBeChecked();
    await userEvent.click(sw);
    expect(sw).toBeChecked();
  });

  test("stepper stays within its bounds", async () => {
    const Demo = () => {
      const [n, setN] = useState(3);
      return <Stepper label="Max players" value={n} min={2} max={4} onChange={setN} />;
    };
    render(<Demo />);
    const more = screen.getByRole("button", { name: "More" });
    await userEvent.click(more);
    await userEvent.click(more);
    expect(screen.getByRole("status")).toHaveTextContent("4");
    await userEvent.click(screen.getByRole("button", { name: "Fewer" }));
    await userEvent.click(screen.getByRole("button", { name: "Fewer" }));
    await userEvent.click(screen.getByRole("button", { name: "Fewer" }));
    expect(screen.getByRole("status")).toHaveTextContent("2");
  });
});

describe("Segmented control and tabs", () => {
  test("segmented control marks the active option", async () => {
    const onChange = vi.fn();
    render(<SegmentedControl label="Range" value="7d" options={[["7d", "7 days"], ["30d", "30 days"]]} onChange={onChange} />);
    expect(screen.getByRole("button", { name: "7 days" })).toHaveClass("on");
    expect(screen.getByRole("button", { name: "7 days" })).toHaveAttribute("aria-pressed", "true");
    await userEvent.click(screen.getByRole("button", { name: "30 days" }));
    expect(onChange).toHaveBeenCalledWith("30d");
  });

  test("tabs expose tablist semantics and counts", async () => {
    const onChange = vi.fn();
    render(<Tabs value="up" tabs={[{ value: "up", label: "Upcoming", count: 6 }, { value: "past", label: "Past sessions", count: 5 }]} onChange={onChange} />);
    expect(screen.getByRole("tablist")).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "Upcoming, 6" })).toHaveAttribute("aria-selected", "true");
    await userEvent.click(screen.getByRole("tab", { name: "Past sessions, 5" }));
    expect(onChange).toHaveBeenCalledWith("past");
  });
});

describe("Menu", () => {
  test("opens on click and closes on Escape, outside click or choosing an item", async () => {
    const onEdit = vi.fn();
    render(
      <div>
        <Menu trigger={<>Stream actions</>}>
          <MenuItem icon="edit" onSelect={onEdit}>Edit stream</MenuItem>
        </Menu>
        <p>outside</p>
      </div>,
    );
    const trigger = screen.getByRole("button", { name: "Stream actions" });
    await userEvent.click(trigger);
    expect(screen.getByRole("menu")).toBeVisible();
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("menu")).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();

    await userEvent.click(trigger);
    await userEvent.click(screen.getByText("outside"));
    expect(screen.queryByRole("menu")).not.toBeInTheDocument();

    await userEvent.click(trigger);
    await userEvent.click(screen.getByRole("menuitem", { name: "Edit stream" }));
    expect(onEdit).toHaveBeenCalledOnce();
    expect(screen.queryByRole("menu")).not.toBeInTheDocument();
  });
});

describe("Modal", () => {
  test("is a labelled dialog, focuses the first field, closes on Escape and returns focus", async () => {
    const Demo = () => {
      const [open, setOpen] = useState(false);
      return (
        <>
          <Button onClick={() => setOpen(true)}>Open</Button>
          {open && (
            <Modal title="Schedule a stream" onClose={() => setOpen(false)}>
              <TextField label="Title" />
            </Modal>
          )}
        </>
      );
    };
    render(<Demo />);
    const opener = screen.getByRole("button", { name: "Open" });
    await userEvent.click(opener);

    const dialog = screen.getByRole("dialog", { name: "Schedule a stream" });
    expect(dialog).toHaveAttribute("aria-modal", "true");
    expect(screen.getByLabelText("Title")).toHaveFocus();

    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(opener).toHaveFocus();
  });
});

describe("Toast", () => {
  test("success toasts dismiss after 4.2 s; toasts with Undo stay 7 s and call undo", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    const undo = vi.fn();
    const Demo = () => {
      const toast = useToast();
      return (
        <>
          <button onClick={() => toast({ kind: "ok", title: "Stream scheduled" })}>a</button>
          <button onClick={() => toast({ kind: "info", title: "Stream deleted", undo })}>b</button>
        </>
      );
    };
    render(
      <ToastProvider>
        <Demo />
      </ToastProvider>,
    );
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });

    await user.click(screen.getByText("a"));
    expect(screen.getByText("Stream scheduled").closest(".toast")).toHaveClass("ok");
    act(() => vi.advanceTimersByTime(4300));
    expect(screen.queryByText("Stream scheduled")).not.toBeInTheDocument();

    await user.click(screen.getByText("b"));
    act(() => vi.advanceTimersByTime(5000));
    await user.click(screen.getByRole("button", { name: "Undo" }));
    expect(undo).toHaveBeenCalledOnce();
    expect(screen.queryByText("Stream deleted")).not.toBeInTheDocument();
    vi.useRealTimers();
  });
});

describe("States", () => {
  test("empty state says why and offers one action", () => {
    render(<EmptyState icon="film" title="No clips yet" action={<Button size="sm">Share clip guide</Button>}>Clips will appear here.</EmptyState>);
    expect(screen.getByRole("heading", { name: "No clips yet" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Share clip guide" })).toBeInTheDocument();
  });

  test("alerts use the prototype tones and the right live region", () => {
    render(
      <>
        <Alert tone="error" title="Could not load analytics">Twitch returned an error (503).</Alert>
        <Alert tone="warning" title="StreamElements needs attention">Token expired on 27 Nov.</Alert>
      </>,
    );
    expect(screen.getByRole("alert")).toHaveClass("errbox");
    expect(screen.getByRole("status")).toHaveClass("errbox", "warn");
  });

  test("skeleton is decorative and the spinner is announced", () => {
    const { container } = render(
      <>
        <Skeleton style={{ height: 14 }} />
        <Spinner label="Connecting to Twitch…" />
      </>,
    );
    expect(container.querySelector(".sk")).toHaveAttribute("aria-hidden", "true");
    expect(screen.getByRole("status", { name: "Connecting to Twitch…" })).toBeInTheDocument();
  });
});
