// Phase 11 bundle budget: the JavaScript a browser loads before the first page shows (the entry script and its
// modulepreloads in dist/index.html), gzipped. Run after `npm run build`. Raise the budget on purpose, never by accident.
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { gzipSync } from "node:zlib";

const BUDGET_KB = 142; // 129.2 KiB (Vite prints 133.6 kB) measured on 4 Dec 2026 after lazy routes, plus 10 %
const dist = new URL("../dist/", import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, "$1");
const html = readFileSync(join(dist, "index.html"), "utf8");
const files = [
  ...html.matchAll(/<script[^>]+type="module"[^>]+src="\/([^"]+\.js)"/g),
  ...html.matchAll(/<link[^>]+rel="modulepreload"[^>]+href="\/([^"]+\.js)"/g),
].map((m) => m[1]);

if (files.length === 0) {
  console.error("check-bundle: no entry script found in dist/index.html. Did the build run?");
  process.exit(1);
}

let total = 0;
for (const file of new Set(files)) {
  const size = gzipSync(readFileSync(join(dist, file))).length / 1024;
  total += size;
  console.log(`${file.padEnd(48)} ${size.toFixed(1)} KiB gzip`);
}

console.log(`initial JavaScript: ${total.toFixed(1)} KiB gzip (budget ${BUDGET_KB} KiB)`);
if (total > BUDGET_KB) {
  console.error(`check-bundle: over budget by ${(total - BUDGET_KB).toFixed(1)} KiB. Lazy-load the new code or raise BUDGET_KB on purpose.`);
  process.exit(1);
}
