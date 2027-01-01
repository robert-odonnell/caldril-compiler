import { Pipeline, retry } from "./pipeline.ts";
import { parseCsv } from "./csv.ts";
import type { Request, Manuscript, Article, Edition, Result } from "./model.ts";

class Busy extends Error {}

const archive = new Map<string, string>([
  [
    "harbour/en",
    "slug,headline,words\nquay,New quay,350\nboat,First ferry,220",
  ],
  [
    "harbour/fr",
    "slug,headline,words\nquay,Nouveau quai,380\nboat,Premier départ,240",
  ],
  [
    "forest/en",
    "slug,headline,words\ntrail,Long trail,305\ntrail,Short trail,130",
  ],
  [
    "lights/en",
    "slug,headline,words\nlamp,North lantern,100\nbuoy,West buoy,95",
  ],
  [
    "lights/sv",
    "slug,headline,words\nlamp,Norra lyktan,120\nbuoy,Västra bojen,-1",
  ],
]);

async function read(request: Request): Promise<Manuscript> {
  const key = request.edition + "/" + request.language;
  const body = archive.get(key);
  if (body === undefined) throw new Error("no edition " + key);
  return await retry(3, async (attempt) => {
    if (key === "lights/en" && attempt < 3) throw new Busy(key);
    return { body, request, attempt };
  });
}

async function index(m: Manuscript): Promise<Edition> {
  const seen = new Set<string>();
  const articles: Article[] = [];
  for (const row of parseCsv(m.body)) {
    const slug = row.slug ?? "",
      headline = row.headline ?? "";
    const text = row.words?.trim();
    if (text === undefined || text === "")
      throw new Error("missing word count for " + slug);
    const words = Number(text);
    if (slug === "" || headline === "") throw new Error("empty article");
    if (seen.has(slug)) throw new Error("duplicate " + slug);
    if (!Number.isSafeInteger(words) || words <= 0)
      throw new Error("invalid length for " + slug);
    seen.add(slug);
    articles.push({ slug, headline, words });
  }
  if (articles.length === 0) {
    throw new Error("no articles in " + m.request.edition);
  }
  return { request: m.request, attempt: m.attempt, articles };
}

archive.set("annex/en", "slug,headline,words");

const ingest = Pipeline.start<Request>()
  .then("fetch", read)
  .then("index", index);

async function process(request: Request): Promise<Result> {
  try {
    return { ok: true, edition: await ingest.execute(request) };
  } catch (error) {
    if (!(error instanceof Error)) throw error;
    return { ok: false, request, reason: error.message };
  }
}

async function publish(requests: Request[]): Promise<void> {
  const results = await Promise.all(requests.map(process));
  const inventory = new Map<string, Map<string, string>>();
  let total = 0,
    rejected = 0;
  for (const result of results) {
    if (!result.ok) {
      rejected++;
      console.log(
        `skip ${result.request.edition}/${result.request.language}: ${result.reason}`,
      );
      continue;
    }
    const { articles, attempt, request } = result.edition;
    console.log(`${request.edition}/${request.language}: attempt ${attempt}`);
    for (const article of articles) {
      const key = request.edition + "/" + article.slug;
      const titles = inventory.get(key) ?? new Map<string, string>();
      titles.set(request.language, article.headline);
      inventory.set(key, titles);
      total += article.words;
      console.log(`  ${article.slug}: ${article.words} words`);
    }
  }
  for (const [slug, titles] of inventory)
    console.log(
      slug +
        " " +
        [...titles].map(([lang, title]) => lang + "=" + title).join(" | "),
    );
  console.log(
    `${inventory.size} articles, ${total} words, ${rejected} editions withheld`,
  );
}

await publish([
  { edition: "annex", language: "en" },
  { edition: "harbour", language: "fr" },
  { edition: "forest", language: "en" },
  { edition: "lights", language: "en" },
  { edition: "harbour", language: "en" },
  { edition: "lights", language: "sv" },
  { edition: "forest", language: "fr" },
]);
