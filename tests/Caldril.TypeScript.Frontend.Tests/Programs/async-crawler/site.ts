// A simulated web: every URL has a latency in ticks and answers by a fixed rule.

export class HttpError extends Error {
  readonly status: number;
  readonly url: string;
  readonly ticks: number; // how long the request took to fail

  constructor(status: number, url: string, ticks: number) {
    super(`HTTP ${status} for ${url}`);
    this.name = "HttpError";
    this.status = status;
    this.url = url;
    this.ticks = ticks;
  }
}

export type Resource =
  | { readonly kind: "page"; readonly ticks: number; readonly body: string; readonly failures: number }
  | { readonly kind: "redirect"; readonly ticks: number; readonly location: string }
  | { readonly kind: "down"; readonly ticks: number };

export type Response =
  | { readonly kind: "ok"; readonly ticks: number; readonly body: string }
  | { readonly kind: "redirect"; readonly ticks: number; readonly location: string };

// Lets `ticks` turns of the scheduler pass, as a request in flight does.
async function elapse(ticks: number): Promise<void> {
  for (let i = 0; i < ticks; i++) {
    await Promise.resolve();
  }
}

export class Site {
  private readonly resources = new Map<string, Resource>();

  // A page with the given links. Its first `failures` requests are answered 503.
  page(url: string, ticks: number, links: readonly string[], failures: number = 0): void {
    const body = links.map((href, index) => `<a href="${href}">link ${index + 1}</a>`).join("\n");
    this.resources.set(url, { kind: "page", ticks, body: `<h1>${url}</h1>\n${body}`, failures });
  }

  text(url: string, ticks: number, body: string): void {
    this.resources.set(url, { kind: "page", ticks, body, failures: 0 });
  }

  redirect(url: string, ticks: number, location: string): void {
    this.resources.set(url, { kind: "redirect", ticks, location });
  }

  down(url: string, ticks: number): void {
    this.resources.set(url, { kind: "down", ticks });
  }

  // One request. `attempt` is the caller's count of its tries of this URL, from 1: the site keeps
  // no state of its own, so requests in flight together cannot disturb one another.
  async request(url: string, attempt: number): Promise<Response> {
    const resource = this.resources.get(url);
    if (resource === undefined) {
      await elapse(1);
      throw new HttpError(404, url, 1);
    }
    await elapse(resource.ticks);
    switch (resource.kind) {
      case "page":
        if (attempt <= resource.failures) throw new HttpError(503, url, resource.ticks);
        return { kind: "ok", ticks: resource.ticks, body: resource.body };
      case "redirect":
        return { kind: "redirect", ticks: resource.ticks, location: resource.location };
      case "down":
        throw new HttpError(500, url, resource.ticks);
      default: {
        const unreachable: never = resource;
        return unreachable;
      }
    }
  }
}

export function demoSite(): Site {
  const site = new Site();
  const a = "http://a.test";
  const b = "http://b.test";
  site.text(`${a}/robots.txt`, 1, "# crawlers\nUser-agent: otherbot\nDisallow: /\n\nUser-agent: *\nDisallow: /private/\nDisallow: /tmp\n");
  site.page(`${a}/`, 2, ["/about", "docs/", "/blog", "/old-home", "/private/admin", `${b}/`, "mailto:web@a.test", "#top", "/missing"]);
  site.page(`${a}/about`, 1, ["/", "team", "../about", "/docs/intro?ref=about#start"]);
  site.page(`${a}/team`, 3, ["/about", "/jobs", "javascript:void(0)"], 1);
  site.down(`${a}/jobs`, 2);
  site.page(`${a}/docs/`, 2, ["intro", "guide/", "./intro", "../blog"]);
  site.page(`${a}/docs/intro`, 1, ["guide/setup", "/docs/", "/tmp/cache"]);
  site.page(`${a}/docs/guide/`, 2, ["setup", "../intro", "/private/keys"]);
  site.page(`${a}/docs/guide/setup`, 4, ["/docs/guide/", "/moved", "/docs//guide/./setup"], 1);
  site.page(`${a}/blog`, 2, ["/blog/1", "/blog/2", "/blog/3"]);
  site.page(`${a}/blog/1`, 1, ["/blog/2", `${b}/feed`]);
  site.page(`${a}/blog/2`, 2, ["/blog/3", "/loop-a"]);
  site.redirect(`${a}/blog/3`, 1, "/blog/2");
  site.redirect(`${a}/old-home`, 1, "/");
  site.redirect(`${a}/moved`, 1, "/moved-again");
  site.redirect(`${a}/moved-again`, 2, "docs/intro");
  site.redirect(`${a}/loop-a`, 1, "/loop-b");
  site.redirect(`${a}/loop-b`, 1, "loop-a");
  site.text(`${b}/robots.txt`, 2, "User-agent: *\nDisallow: /internal\n");
  site.page(`${b}/`, 3, ["/feed", "/internal/stats", `${a}/about`, "/gone", "http://c.test"]);
  site.page(`${b}/feed`, 2, [`${a}/blog/1`, "/archive"], 2);
  site.redirect(`${b}/archive`, 1, `${a}/blog`);
  site.page("http://c.test/", 1, [`${a}/`, "/"]);
  return site;
}
