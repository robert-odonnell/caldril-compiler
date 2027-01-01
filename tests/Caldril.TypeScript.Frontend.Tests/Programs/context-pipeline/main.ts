import { Pipeline, type Outcome, type Tracer } from "./pipeline.ts";
import { locale, rateLimit, requestId, session, type Incoming } from "./layers.ts";

const events: string[] = [];
const tracer: Tracer = {
  enter: name => void events.push(`+${name}`),
  leave: (name, result) => void events.push(`-${name}:${result}`),
};

const publicPages = Pipeline.start<Incoming>()
  .use(requestId, ({ path, headers }, { id }) => ({ path, headers, id }))
  .use(locale(["en", "fr"]), ({ path, headers, id }, { locale }) => ({ path, headers, id, locale }));
const accountPages = publicPages
  .use(session, ({ path, headers, id, locale }, { session }) => ({ path, headers, id, locale, session }))
  .use({ name: "rateLimit", run: rateLimit(1) }, ({ path, headers, id, locale, session }, { remaining }) =>
    ({ path, headers, id, locale, session, remaining }));

const greetings: Record<string, string> = { en: "Hello", fr: "Bonjour" };

function greeting(locale: string): string {
  if (!(locale in greetings)) throw new Error("Unsupported locale");
  return greetings[locale];
}

const home = publicPages.handle(({ id, locale, path }) => `${id} ${path} ${greeting(locale)}`);
const account = accountPages.handle(
  async ({ id, locale, session: { user, plan }, remaining }) => ({ id, text: `${greeting(locale)} ${user}`, plan, remaining }),
  tracer,
);
const broken = accountPages
  .use<{ orders: number[] }>({
    name: "load",
    run: ({ session }) => {
      if (session.user === "ann") throw new Error("database offline");
      return { orders: [1, 2, 3] };
    },
  }, ({ path, headers, id, locale, session, remaining }, { orders }) =>
    ({ path, headers, id, locale, session, remaining, orders }))
  .handle(({ orders, session }) => `${session.user} ${orders.length}`, tracer);

type Account = { readonly id: string; readonly text: string; readonly plan: "free" | "pro"; readonly remaining: number };

function report(label: string, outcome: Outcome<string | Account>): void {
  console.log(label, outcome.ok ? (JSON.stringify(outcome.value) ?? "undefined") : `${outcome.status} ${outcome.reason}`);
  if (events.length) console.log("  ", events.splice(0).join(" "));
}

console.log(publicPages.toString());
console.log(accountPages.toString());
console.log(Pipeline.start<Incoming>().toString());

const request = (path: string, cookie?: string, language?: string): Incoming => ({ path, headers: { cookie, "accept-language": language } });

report("home", await home(request("/", undefined, "fr-CA")));
report("home", await home(request("/about")));
report("account", await account(request("/me")));
report("account", await account(request("/me", "abc", "fr")));
report("account", await account(request("/me", "def")));
report("account", await account(request("/me", "def")));
report("broken", await broken(request("/orders", "abc")));
const all = await Promise.all(["abc", "abc", "xyz"].map(cookie => account(request("/me", cookie))));
for (const [i, outcome] of all.entries()) report(`#${i}`, outcome);
