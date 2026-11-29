/** An error from the hub API, shaped after its RFC 7807 problem responses (api.md §1). */
export class ApiError extends Error {
  readonly status: number;
  readonly title: string;
  readonly detail?: string;
  readonly traceId?: string;
  /** Field errors from a validation problem: field name → messages. */
  readonly errors?: Record<string, string[]>;

  constructor(status: number, title: string, detail?: string, traceId?: string, errors?: Record<string, string[]>) {
    super(detail ? `${title}: ${detail}` : title);
    this.name = "ApiError";
    this.status = status;
    this.title = title;
    this.detail = detail;
    this.traceId = traceId;
    this.errors = errors;
  }
}

const UNREACHABLE = "The hub API is not reachable";

const isJson = (response: Response) => /^application\/(problem\+)?json/.test(response.headers.get("Content-Type") ?? "");

/**
 * GET a JSON resource from the hub API on the same origin (ADR-005). Cookies travel with the request; no tokens are
 * kept in the browser. Anything that is not JSON (for example the SPA page from a misconfigured dev proxy) is an error.
 */
/** Reads the antiforgery token the API put in the XSRF-TOKEN cookie at /api/auth/session (ADR-005). */
export function xsrfToken(): string | undefined {
  const match = document.cookie.split("; ").find((c) => c.startsWith("XSRF-TOKEN="));
  return match ? decodeURIComponent(match.slice("XSRF-TOKEN=".length)) : undefined;
}

async function request<T>(method: string, path: string, body: unknown, signal?: AbortSignal, extra?: Record<string, string>): Promise<T> {
  const headers: Record<string, string> = { Accept: "application/json", ...extra };
  if (method !== "GET") {
    const token = xsrfToken();
    if (token) headers["X-XSRF-TOKEN"] = token;
  }
  // A FormData body (a file upload) sets its own multipart Content-Type with the boundary.
  const form = body instanceof FormData;
  if (body !== undefined && !form) headers["Content-Type"] = "application/json";

  let response: Response;
  try {
    response = await fetch(path, { method, credentials: "same-origin", headers, body: body === undefined ? undefined : form ? body : JSON.stringify(body), signal });
  } catch (error) {
    if (signal?.aborted) throw error;
    throw new ApiError(0, UNREACHABLE, "Check that the API is running (make up / ./dev.ps1 up).");
  }

  if (response.status === 204) return undefined as T;
  if (!isJson(response)) {
    throw new ApiError(response.ok ? 502 : response.status, UNREACHABLE, `Expected JSON from ${path} but got ${response.headers.get("Content-Type") ?? "nothing"}.`);
  }

  const data: unknown = await response.json();
  if (!response.ok) {
    const problem = (data ?? {}) as { title?: string; detail?: string; traceId?: string; errors?: Record<string, string[]> };
    throw new ApiError(response.status, problem.title ?? `Request failed (${response.status})`, problem.detail, problem.traceId, problem.errors);
  }
  return data as T;
}

/**
 * GET a JSON resource from the hub API on the same origin (ADR-005). Cookies travel with the request; no tokens are
 * kept in the browser. Anything that is not JSON (for example the SPA page from a misconfigured dev proxy) is an error.
 */
export const apiGet = <T,>(path: string, signal?: AbortSignal) => request<T>("GET", path, undefined, signal);

/** A text resource such as a CSV export (same origin, same error handling as JSON for failures). */
export async function apiGetText(path: string): Promise<string> {
  const response = await fetch(path, { credentials: "same-origin" });
  if (!response.ok) throw new ApiError(response.status, `Request failed (${response.status})`);
  return response.text();
}

/** POST / PUT / PATCH / DELETE with the antiforgery header. */
export const apiSend = <T = void,>(method: "POST" | "PUT" | "PATCH" | "DELETE", path: string, body?: unknown, headers?: Record<string, string>) =>
  request<T>(method, path, body, undefined, headers);
