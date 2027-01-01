import { command, UsageError } from "./options";

interface Resize {
  width: number;
  quality: number;
  format: "png" | "jpeg" | "webp";
  outDir: string | undefined;
  tag: string[];
  verbose: boolean;
  metadata: boolean;
}

const formats = ["png", "jpeg", "webp"] as const;

const cli = command<Resize>({
  name: "resize",
  usage: "[options] <file>...",
  summary: "Makes pictures smaller, and writes each beside the one it was made from, with the width in its name.",
  options: {
    width: { type: "number", short: "w", required: true, description: "The width of the new picture in pixels" },
    quality: { type: "number", short: "q", default: 80, description: "From 1 to 100" },
    format: { type: "string", short: "f", choices: ["png", "jpeg", "webp"], default: "jpeg", description: "What the pictures are written as, whatever they were before" },
    outDir: { type: "string", short: "o", description: "Where they go" },
    tag: { type: "list", short: "t", description: "Added to the file; may be given again" },
    verbose: { type: "boolean", short: "v" },
    metadata: { type: "boolean", default: true, description: "Keep the metadata" },
  },
  read: (given) => ({
    width: given.number("width") ?? 0,
    quality: given.number("quality") ?? 0,
    format: formats.find((format) => format === given.text("format")) ?? "jpeg",
    outDir: given.text("outDir"),
    tag: given.list("tag"),
    verbose: given.flag("verbose"),
    metadata: given.flag("metadata"),
  }),
});

function show(line: string): void {
  try {
    const { options, positionals } = cli.parse(line.split(" ").filter((word) => word !== ""));
    const { width, quality, format, outDir, tag, verbose, metadata } = options;
    const height: number = width * 0.75;
    console.log(`${width}x${height} q${quality} ${format.toUpperCase()} -> ${outDir ?? "."} [${tag.join("|")}]`, verbose, metadata, positionals.join(" "));
  } catch (error) {
    if (!(error instanceof UsageError)) throw error;
    console.log(`${error.name}: ${error.message}`);
  }
}

show("-w 640 a.png");
show("--width=320 --quality 95 -vf webp --out-dir=out/small a.png b.png");
show("-w100 -t red -tblue --tag=a=b --no-metadata -- -c.png --d.png");
show("a.png");
show("-w wide");
show("-w 1 --format gif");
show("-w 1 --qual 3");
show("-w 1 --bogus");
show("-w 1 -vq");
show("-w 1 --verbose=maybe");
console.log(cli.help(64));

const greet = command({
  name: "greet",
  options: { name: { type: "string" }, times: { type: "number", default: 1 } },
  read: (given) => ({ name: given.text("name") ?? "world", times: given.number("times") ?? 1 }),
});
const say = ({ name, times }: { name: string; times: number }): string => `hello ${name}`.repeat(times);
console.log(say(greet.parse([]).options), say(greet.parse(["--name", "ann", "--times=2"]).options));
console.log(greet.help());
