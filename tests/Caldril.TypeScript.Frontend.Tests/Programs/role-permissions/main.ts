import { guardFor, type Guard } from "./guard.ts";
import { ForbiddenError } from "./policy.ts";
import { policy, type Article, type Blog, type User } from "./blog.ts";

const rita: User = { name: "rita", roles: ["reader"] };
const sam: User = { name: "sam", roles: ["reader"], suspended: true };
const ann: User = { name: "ann", roles: ["author"] };
const ed: User = { name: "ed", roles: ["editor"] };
const root: User = { name: "root", roles: ["admin", "reader"] };
const guest: User = { name: "guest", roles: [] };

const articles: Article[] = [
  { title: "Hello", author: "ann", state: "published" },
  { title: "Ideas", author: "ann", state: "draft" },
  { title: "Secrets", author: "ed", state: "draft" },
];

const actions = ["read", "write", "publish", "delete"] as const;
function row(guard: Guard<User, Blog>, article: Article): string {
  let text = "";
  for (const action of actions) {
    text += guard.can(action, "article", article) ? action.charAt(0) : "-";
  }
  return text;
}

console.log(["user".padEnd(6), ...articles.map(a => a.title.padEnd(8))].join(""));
for (const user of [rita, sam, ann, ed, root, guest]) {
  const guard = guardFor(policy, user);
  console.log([user.name.padEnd(6), ...articles.map(a => row(guard, a).padEnd(8))].join("").trimEnd());
}

class BlogService {
  readonly #guard: Guard<User, Blog>;

  constructor(private readonly user: User, private readonly log: (line: string) => void) {
    this.#guard = guardFor(policy, user);
  }

  visible(): string {
    const titles = this.#guard.filter("read", "article", articles).map(a => a.title).join(",");
    return titles !== "" ? titles : "nothing";
  }

  publish(article: Article): Article {
    this.#guard.require("publish", "article", article);
    this.log(`${this.user.name} published ${article.title}`);
    return { title: article.title, author: article.author, state: "published" };
  }

  comment(text: string): void {
    this.#guard.require("write", "comment", { by: this.user.name, text });
    this.log(`${this.user.name}: ${text}`);
  }
}

const attempt = (run: () => void) => {
  try {
    run();
  } catch (error) {
    if (!(error instanceof ForbiddenError)) throw error;
    console.log(error.name, "-", error.message);
  }
};

const draft = articles.at(1);
const first = articles.at(0);
if (!draft || !first) throw new Error("Missing sample articles");
for (const user of [rita, sam, ann, ed, guest]) {
  const service = new BlogService(user, line => console.log(">", line));
  console.log(user.name, "sees", service.visible());
  attempt(() => service.comment("Nice!"));
  attempt(() => console.log(service.publish(draft).state));
}

const decision = policy.check(root, "delete", "article", first);
console.log(decision.allowed ? `by ${decision.by}` : decision.reason);
console.log(JSON.stringify(policy.check(root, "hide", "comment", { by: "sam", text: "x" })));
console.log(draft.state);
