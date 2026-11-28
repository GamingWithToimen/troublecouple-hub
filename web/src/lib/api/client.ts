/** An error from the hub API, shaped after its RFC 7807 problem responses (api.md §1). */
export class ApiError extends Error {
  readonly status: number;
  readonly title: string;
  readonly detail?: string;
  readonly traceId?: string;

  constructor(status: number, title: string, detail?: string, traceId?: string) {
    super(detail ? `${title}: ${detail}` : title);
    this.name = "ApiError";
    this.status = status;
    this.title = title;
    this.detail = detail;
    this.traceId = traceId;
  }
}

const UNREACHABLE = "The hub API is not reachable";

const isJson = (response: Response) => /^application\/(problem\+)?json/.test(response.headers.get("Content-Type") ?? "");

/**
 * GET a JSON resource from the hub API on the same origin (ADR-005). Cookies travel with the request; no tokens are
 * kept in the browser. Anything that is not JSON (for example the SPA page from a misconfigured dev proxy) is an error.
 */
export async function apiGet<T>(path: string, signal?: AbortSignal): Promise<T> {
  let response: Response;
  try {
    response = await fetch(path, { credentials: "same-origin", headers: { Accept: "application/json" }, signal });
  } catch (error) {
    if (signal?.aborted) throw error;
    throw new ApiError(0, UNREACHABLE, "Check that the API is running (make up / ./dev.ps1 up).");
  }

  if (!isJson(response)) {
    throw new ApiError(response.ok ? 502 : response.status, UNREACHABLE, `Expected JSON from ${path} but got ${response.headers.get("Content-Type") ?? "nothing"}.`);
  }

  const body: unknown = await response.json();
  if (!response.ok) {
    const problem = (body ?? {}) as { title?: string; detail?: string; traceId?: string };
    throw new ApiError(response.status, problem.title ?? `Request failed (${response.status})`, problem.detail, problem.traceId);
  }
  return body as T;
}
