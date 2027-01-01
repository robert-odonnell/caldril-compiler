import { renderInline, escapeHtml } from "./inline.ts";
import { compile, type Render } from "./template.ts";

interface Exhibit {
  code: string;
  title: string;
  description: string;
  credit?: string;
}

interface Panel {
  title: string;
  body: string;
  notes: string[];
}

interface Plugin {
  readonly name: string;
  readonly after: readonly string[];
  apply(exhibit: Exhibit, panel: Panel): Panel;
}

class Registry {
  private entries = new Map<string, Plugin>();
  add(plugin: Plugin): void {
    if (this.entries.has(plugin.name))
      throw new Error("duplicate " + plugin.name);
    this.entries.set(plugin.name, plugin);
  }
  compile(target: string): (exhibit: Exhibit) => Panel {
    const order: Plugin[] = [];
    const done = new Set<string>();
    const visiting = new Set<string>();
    const collect = (name: string): void => {
      if (done.has(name)) return;
      if (visiting.has(name)) throw new Error("plugin cycle: " + name);
      const plugin = this.entries.get(name);
      if (plugin === undefined) throw new Error("unknown plugin " + name);
      visiting.add(name);
      for (const dep of plugin.after) collect(dep);
      visiting.delete(name);
      done.add(name);
      order.push(plugin);
    };
    collect(target);
    return (exhibit) => {
      let panel: Panel = { title: "", body: "", notes: [] };
      for (const p of order) panel = p.apply(exhibit, panel);
      return panel;
    };
  }
}

abstract class PanelPlugin implements Plugin {
  abstract readonly name: string;
  readonly after: readonly string[] = ["content"];
  abstract apply(exhibit: Exhibit, panel: Panel): Panel;
}

class Credit extends PanelPlugin {
  readonly name = "credit";
  private label: Render = compile("Courtesy: {{name|museum collection}}");
  apply(e: Exhibit, p: Panel): Panel {
    const fields = new Map<string, string>();
    if (e.credit !== undefined) fields.set("name", e.credit);
    return { ...p, notes: [...p.notes, this.label(fields)] };
  }
}

class RegistryNumber extends PanelPlugin {
  readonly name = "accession";
  apply(e: Exhibit, p: Panel): Panel {
    return { ...p, notes: [...p.notes, "Accession " + e.code] };
  }
}

const registry = new Registry();

registry.add({
  name: "content",
  after: [],
  apply(e, p) {
    return {
      ...p,
      title: escapeHtml(e.title),
      body: renderInline(e.description),
    };
  },
});
registry.add(new Credit());
registry.add(new RegistryNumber());
registry.add({
  name: "display",
  after: ["credit", "accession"],
  apply(e, p) {
    return { ...p, title: `[${e.code}] ${p.title}` };
  },
});

const exhibits: Exhibit[] = [
  {
    code: "M-01",
    title: "Étoile & Cie",
    description: "A *brass* compass.",
    credit: "Léa Martin",
  },
  {
    code: "M-02",
    title: "Quay chart",
    description: "Shows the **old** channel.",
  },
  {
    code: "M-03",
    title: "Letter <draft>",
    description: "See [transcript](/letters/3).",
    credit: "Port archive",
  },
];
const render = registry.compile("display");

for (const exhibit of exhibits) {
  const panel = render(exhibit);
  console.log(panel.title);
  console.log(panel.body);
  for (const note of panel.notes) console.log(note);
}
for (const name of ["missing", "cycle"]) {
  if (name === "cycle")
    registry.add({
      name,
      after: [name],
      apply(e, p) {
        return p;
      },
    });
  try {
    registry.compile(name);
  } catch (error) {
    if (!(error instanceof Error)) throw error;
    console.log(error.message);
  }
}

try {
  registry.add(new Credit());
} catch (error) {
  if (!(error instanceof Error)) throw error;
  console.log("registration: " + error.message);
}
