import { ApiError, xsrfToken } from "./client";

/**
 * POSTs a form with a file to the hub API and reports upload progress (0–1). fetch cannot report upload progress, so
 * this uses XMLHttpRequest, with the same antiforgery header and problem handling as the JSON client (ADR-005).
 */
export function uploadFile<T>(path: string, form: FormData, onProgress?: (fraction: number) => void): Promise<T> {
  return new Promise((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    xhr.open("POST", path);
    xhr.withCredentials = true;
    xhr.setRequestHeader("Accept", "application/json");
    const token = xsrfToken();
    if (token) xhr.setRequestHeader("X-XSRF-TOKEN", token);
    xhr.upload.onprogress = (e) => {
      if (e.lengthComputable) onProgress?.(e.loaded / e.total);
    };
    xhr.onload = () => {
      let data: unknown;
      try {
        data = JSON.parse(xhr.responseText);
      } catch {
        data = undefined;
      }
      if (xhr.status >= 200 && xhr.status < 300) {
        resolve(data as T);
        return;
      }
      const problem = (data ?? {}) as { title?: string; detail?: string; traceId?: string; errors?: Record<string, string[]> };
      reject(new ApiError(xhr.status, problem.title ?? `Upload failed (${xhr.status})`, problem.detail, problem.traceId, problem.errors));
    };
    xhr.onerror = () => reject(new ApiError(0, "The hub API is not reachable", "Check the connection and try again."));
    xhr.send(form);
  });
}
