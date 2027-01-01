interface Phrase {
  key: string;
  text: string;
}

interface Bundle {
  language: string;
  phrases: Map<string, string>;
}

type Loaded =
  | { ok: true; bundle: Bundle }
  | { ok: false; language: string; reason: string };

const catalogues = new Map<string, Phrase[]>();
catalogues.set("en", [
  { key: "start", text: "Start" },
  { key: "save", text: "Save" },
  { key: "close", text: "Close" },
]);
catalogues.set("nl", [
  { key: "start", text: "Starten" },
  { key: "save", text: "Opslaan" },
]);
catalogues.set("de", [
  { key: "close", text: "Schliessen" },
  { key: "close", text: "Zu" },
]);

async function readCatalogue(language: string): Promise<Phrase[]> {
  const rows = catalogues.get(language);
  if (rows === undefined) throw new Error("catalogue unavailable");
  return rows;
}

async function load(language: string): Promise<Loaded> {
  try {
    const rows = await readCatalogue(language);
    const phrases = new Map<string, string>();
    for (const { key, text } of rows) {
      if (phrases.has(key)) throw new Error(`duplicate key ${key}`);
      phrases.set(key, text);
    }
    return { ok: true, bundle: { language, phrases } };
  } catch (error) {
    if (!(error instanceof Error)) throw error;
    return { ok: false, language, reason: error.message };
  }
}

function preview(bundle: Bundle, fallback: Bundle, keys: string[]): void {
  let borrowed = 0;
  console.log(`bundle ${bundle.language}`);
  for (const key of keys) {
    const local = bundle.phrases.get(key);
    if (local !== undefined) {
      console.log(`  ${key}: ${local}`);
      continue;
    }
    const base = fallback.phrases.get(key);
    if (base !== undefined) borrowed++;
    console.log(`  ${key}: ${base ?? "[missing]"}`);
  }
  console.log(`  fallback phrases: ${borrowed}`);
}

async function buildPreview(languages: string[]): Promise<void> {
  const fallback = await load("en");
  if (!fallback.ok) throw new Error(fallback.reason);
  const results = await Promise.all(languages.map(load));
  let ready = 0;
  for (const result of results) {
    if (result.ok) {
      preview(result.bundle, fallback.bundle, ["start", "save", "close", "help"]);
      ready++;
    } else {
      console.log(`skip ${result.language}: ${result.reason}`);
    }
  }
  console.log(`ready ${ready} of ${languages.length}`);
}

await buildPreview(["nl", "de", "en", "cy"]);
