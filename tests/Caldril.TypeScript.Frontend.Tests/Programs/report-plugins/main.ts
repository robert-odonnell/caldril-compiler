interface Plugin {
  name: string;
  needs: string[];
  run(lines: string[]): string[];
}

class Pipeline {
  private plugins = new Map<string, Plugin>();

  register(plugin: Plugin): void {
    if (this.plugins.has(plugin.name)) {
      throw new Error(`duplicate plugin ${plugin.name}`);
    }
    this.plugins.set(plugin.name, plugin);
  }

  run(name: string, input: string[]): string[] {
    const done = new Set<string>();
    const visiting = new Set<string>();
    let lines = [...input];
    const visit = (id: string): void => {
      if (done.has(id)) return;
      if (visiting.has(id)) throw new Error(`cycle at ${id}`);
      const plugin = this.plugins.get(id);
      if (plugin === undefined) throw new Error(`missing ${id}`);
      visiting.add(id);
      for (const dep of plugin.needs) {
        visit(dep);
      }
      lines = plugin.run(lines);
      visiting.delete(id);
      done.add(id);
    };
    visit(name);
    return lines;
  }
}

const pipeline = new Pipeline();
pipeline.register({
  name: "trim",
  needs: [],
  run(lines) {
    return lines.map(line => line.trim());
  },
});
pipeline.register({
  name: "visible",
  needs: ["trim"],
  run(lines) {
    return lines.filter(line => line.length > 0);
  },
});
pipeline.register({
  name: "number",
  needs: ["trim", "visible"],
  run(lines) {
    return lines.map((line, index) => `${index + 1}. ${line}`);
  },
});
pipeline.register({
  name: "loop",
  needs: ["loop"],
  run(lines) {
    return lines;
  },
});

const raw = [" North ", "", " West", "East "];
for (const target of ["visible", "number", "loop", "unknown"]) {
  try {
    const lines = pipeline.run(target, raw);
    console.log(`${target} (${lines.length})`);
    for (const line of lines) {
      console.log(`  [${line}]`);
    }
  } catch (error) {
    if (!(error instanceof Error)) throw error;
    console.log(`failed ${target}: ${error.message}`);
  }
}
