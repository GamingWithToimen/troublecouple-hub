import { clipToast } from "./notify";

const prefs = (inApp: boolean) => ({ events: [{ event: "new_clip", inApp, email: false, discordDm: false }], quietHoursEnabled: false, quietHoursStart: "23:00", quietHoursEnd: "08:00" });

test("a pushed new clip shows a toast when the preference is on and stays quiet when it is off", () => {
  expect(clipToast({ added: 1, title: "Quota or divorce", creatorName: "pixelpanda_" }, prefs(true))).toEqual({
    kind: "info",
    title: "New clip",
    body: "Quota or divorce · clipped by pixelpanda_. Review it in Content & Clips.",
  });
  expect(clipToast({ added: 3, title: "Quota or divorce", creatorName: "pixelpanda_" }, prefs(true))).toEqual({
    kind: "info",
    title: "3 new clips",
    body: "Review them in Content & Clips.",
  });
  expect(clipToast({ added: 1, title: "Best of November", creatorName: null }, prefs(true))?.body).toBe("Best of November. Review it in Content & Clips.");
  expect(clipToast({ added: 1, title: "Quota or divorce", creatorName: "pixelpanda_" }, prefs(false))).toBeNull();
  expect(clipToast({ added: 0, title: null, creatorName: null }, prefs(true))).toBeNull();
});
