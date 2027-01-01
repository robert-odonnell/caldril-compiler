interface ArchivePath {
  parts: string[];
  directory: boolean;
}

export function resolve(base: readonly string[], input: string): ArchivePath {
  const parts = [...base];
  if (input.startsWith("/")) parts.length = 0;
  const segments = input.split("/");
  for (const part of segments) {
    if (part === "" || part === ".") {
      continue;
    }
    if (part === "..") {
      if (parts.length === 0) {
        throw new Error("path leaves archive");
      }
      parts.pop();
    } else {
      parts.push(part);
    }
  }
  const tail = segments.at(-1);
  return {
    parts,
    directory: tail === "" || tail === "." || tail === "..",
  };
}

export function display(path: ArchivePath): string {
  const name = "/" + path.parts.join("/");
  if (path.directory && path.parts.length > 0) {
    return name + "/";
  }
  return name;
}

export function relative(from: readonly string[], to: ArchivePath): string {
  let common = 0;
  while (common < from.length && common < to.parts.length) {
    if (from[common] !== to.parts[common]) {
      break;
    }
    common++;
  }
  const steps: string[] = [];
  for (let index = common; index < from.length; index++) {
    steps.push("..");
  }
  steps.push(...to.parts.slice(common));
  if (steps.length === 0) {
    return ".";
  }
  const result = steps.join("/");
  return to.directory ? result + "/" : result;
}
