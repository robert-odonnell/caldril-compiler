type Section = Map<string, string>;

export class Settings {
  private sections = new Map<string, Section>();

  read(source: string): string[] {
    const issues: string[] = [];
    let name = "default";
    const lines = source.split("\n");
    for (let index = 0; index < lines.length; index++) {
      const line = lines[index].trim();
      if (line === "" || line.startsWith(";") || line.startsWith("#")) {
        continue;
      }
      if (line.startsWith("[")) {
        if (!line.endsWith("]") || line.slice(1, -1).trim() === "") {
          issues.push(`line ${index + 1}: invalid heading`);
        } else {
          name = line.slice(1, -1).trim();
        }
        continue;
      }
      const equal = line.indexOf("=");
      const key = equal < 0 ? "" : line.slice(0, equal).trim();
      if (key === "") {
        issues.push(`line ${index + 1}: missing key or equals`);
        continue;
      }
      let section = this.sections.get(name);
      if (section === undefined) {
        section = new Map<string, string>();
        this.sections.set(name, section);
      }
      section.set(key, line.slice(equal + 1).trim());
    }
    return issues;
  }

  value(name: string, key: string): string | undefined {
    return this.sections.get(name)?.get(key) ?? this.sections.get("default")?.get(key);
  }
}
