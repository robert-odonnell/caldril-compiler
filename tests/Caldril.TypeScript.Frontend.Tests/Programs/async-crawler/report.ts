import type { CrawlReport, Finding } from "./crawler.ts";

export function short(url: string): string {
  return url.startsWith("http://") ? url.slice(7) : url;
}

// The redirects from `from` to where they end, as far as the map knows (a loop stops at its repeat).
export function redirectChain(redirects: ReadonlyMap<string, string>, from: string): string[] {
  const chain = [from];
  let next = redirects.get(from);
  while (next !== undefined && !chain.includes(next)) {
    chain.push(next);
    next = redirects.get(next);
  }
  if (next !== undefined) chain.push(next);
  return chain;
}

function finding(label: string, entry: Finding): string {
  return `${label} ${short(entry.url)}: ${entry.detail}; linked from ${entry.referrers.map(short).join(", ")}`;
}

// The part of a report that does not depend on how the fetches were batched: no ticks, no batch counts.
export function describe(report: CrawlReport): string[] {
  const lines: string[] = [];
  let depth = 0;
  let pages = 0;
  for (const level of report.levels) {
    const pagesHere = level.pages.length === 0 ? "no page, only redirects" : level.pages.map(short).join(" ");
    lines.push(`depth ${depth} (${level.pages.length}): ${pagesHere}`);
    pages += level.pages.length;
    depth++;
  }
  for (const entry of report.broken) {
    lines.push(finding("broken", entry));
  }
  for (const from of [...report.redirects.keys()].sort()) {
    lines.push(`redirect ${redirectChain(report.redirects, from).map(short).join(" -> ")}`);
  }
  for (const entry of report.excluded) {
    lines.push(finding("excluded", entry));
  }
  lines.push(
    `totals: ${pages} pages, ${report.broken.length} broken, ${report.redirects.size} redirects, ` +
      `${report.excluded.length} excluded, ${report.ignoredLinks} links ignored, ` +
      `${report.requests} requests of which ${report.retries} retries`,
  );
  return lines;
}

// FNV-1a over the code points of the lines, as eight hex digits.
export function digest(lines: readonly string[]): string {
  let hash = 0x811c9dc5;
  for (const line of lines) {
    for (const character of `${line}\n`) {
      hash = Math.imul(hash ^ (character.codePointAt(0) ?? 0), 0x01000193) >>> 0;
    }
  }
  return hash.toString(16).padStart(8, "0");
}
