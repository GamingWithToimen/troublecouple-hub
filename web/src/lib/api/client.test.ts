import { ApiError, apiGet } from "./client";

const respond = (body: string, init: ResponseInit & { type?: string }) =>
  vi.stubGlobal("fetch", vi.fn(async () => new Response(body, { status: init.status ?? 200, headers: { "Content-Type": init.type ?? "application/json" } })));

afterEach(() => vi.unstubAllGlobals());

test("returns parsed JSON and sends same-origin credentials", async () => {
  respond('{"name":"TroubleCouple"}', {});
  await expect(apiGet<{ name: string }>("/api/workspace")).resolves.toEqual({ name: "TroubleCouple" });
  const [url, init] = (fetch as unknown as ReturnType<typeof vi.fn>).mock.calls[0] as [string, RequestInit];
  expect(url).toBe("/api/workspace");
  expect(init.credentials).toBe("same-origin");
  expect((init.headers as Record<string, string>).Accept).toBe("application/json");
});

test("a problem response becomes an ApiError with title, detail and trace id", async () => {
  respond('{"status":500,"title":"Something went wrong on our side","detail":"Try again.","traceId":"00-abc"}', { status: 500, type: "application/problem+json" });
  const error = await apiGet("/api/workspace").catch((e: unknown) => e);
  expect(error).toBeInstanceOf(ApiError);
  expect(error).toMatchObject({ status: 500, title: "Something went wrong on our side", detail: "Try again.", traceId: "00-abc" });
});

test("an HTML answer (API not reachable through the dev proxy) is an error, not data", async () => {
  respond("<!doctype html><html></html>", { type: "text/html" });
  await expect(apiGet("/api/workspace")).rejects.toMatchObject({ status: 502, title: "The hub API is not reachable" });
});

test("a network failure is an ApiError with status 0", async () => {
  vi.stubGlobal("fetch", vi.fn(async () => Promise.reject(new TypeError("Failed to fetch"))));
  await expect(apiGet("/api/workspace")).rejects.toMatchObject({ status: 0, title: "The hub API is not reachable" });
});
