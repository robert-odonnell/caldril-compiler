interface ArchivePath {
  parts: string[];
  directory: boolean;
}

function resolve(base: readonly string[], input: string): ArchivePath {
  const parts = input.startsWith("/") ? [] : [...base];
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

function display(path: ArchivePath): string {
  const name = "/" + path.parts.join("/");
  if (path.directory && path.parts.length > 0) {
    return name + "/";
  }
  return name;
}

function relative(from: readonly string[], to: ArchivePath): string {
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

const working = ["docs", "guide"];
const members = [
  "./chapter/intro.txt",
  "../images//bird.png",
  "../../",
  "/docs/guide/./",
  "draft/../notes",
  "/static/style.css",
  "../assets/.",
  "part..two",
  "../../../outside",
];

for (const member of members) {
  console.log(`member [${member}]`);
  try {
    const resolved = resolve(working, member);
    console.log(`  archive ${display(resolved)}`);
    console.log(`  from guide ${relative(working, resolved)}`);
  } catch (error) {
    if (!(error instanceof Error)) {
      throw error;
    }
    console.log(`  rejected: ${error.message}`);
  }
}
