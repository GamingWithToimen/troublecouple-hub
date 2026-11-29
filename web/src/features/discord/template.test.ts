import { describe, expect, test } from "vitest";
import { insertAtCaret, previewParts, templateError } from "./template";

describe("go-live template", () => {
  test("unknown variables are named like the server does", () => {
    expect(templateError("Live with {viewers}")).toBe("Unknown variable {viewers}. Use {streamer}, {title}, {game}, {role} or {link}.");
    expect(templateError("  ")).toBe("Write a message first");
    expect(templateError("x".repeat(2001))).toBe("Keep it under 2,000 characters");
    expect(templateError("Hey {role}! {streamer} is live")).toBeNull();
  });

  test("the preview fills the values, marks the mention and bolds **text**", () => {
    const parts = previewParts("Hey {role}! {streamer} is live: **{title}** ({game})", { streamer: "TroubleCouple", title: "Finale", game: "It Takes Two", link: "twitch.tv/troublecouple", role: "@Stream Pings" });

    expect(parts).toEqual([
      { kind: "text", text: "Hey " },
      { kind: "mention", text: "@Stream Pings" },
      { kind: "text", text: "! TroubleCouple is live: " },
      { kind: "bold", text: "Finale" },
      { kind: "text", text: " (It Takes Two)" },
    ]);
  });

  test("variables are inserted at the caret", () => {
    expect(insertAtCaret("Hey ! is live", 4, 4, "{role}")).toEqual({ value: "Hey {role}! is live", caret: 10 });
    expect(insertAtCaret("Hey there", 4, 9, "{streamer}")).toEqual({ value: "Hey {streamer}", caret: 14 });
  });
});
