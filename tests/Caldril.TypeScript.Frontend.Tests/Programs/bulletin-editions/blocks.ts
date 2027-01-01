import { escapeHtml, renderInline } from "./inline.ts";

type Block =
  | { type: "heading"; level: number; text: string }
  | { type: "paragraph"; lines: string[] }
  | { type: "list"; ordered: boolean; items: string[] }
  | { type: "code"; language: string; lines: string[] }
  | { type: "quote"; lines: string[] }
  | { type: "rule" };

function headingLevel(line: string): number {
  let level = 0;
  while (level < line.length && line[level] === "#") {
    level++;
  }
  return level >= 1 && level <= 6 && line[level] === " " ? level : 0;
}

function orderedItem(line: string): string | null {
  const dot = line.indexOf(". ");
  if (dot <= 0) {
    return null;
  }
  const number = line.slice(0, dot);
  for (const ch of number) {
    if (ch < "0" || ch > "9") {
      return null;
    }
  }
  return line.slice(dot + 2);
}

export function parseBlocks(source: string): Block[] {
  const blocks: Block[] = [];
  const lines = source.split("\n");
  let i = 0;
  while (i < lines.length) {
    const line = lines[i];
    const trimmed = line.trim();
    if (trimmed === "") {
      i++;
      continue;
    }
    if (trimmed.startsWith("```")) {
      const language = trimmed.slice(3);
      const code: string[] = [];
      i++;
      while (i < lines.length && !lines[i].trim().startsWith("```")) {
        code.push(lines[i]);
        i++;
      }
      i++;
      blocks.push({ type: "code", language, lines: code });
      continue;
    }
    const level = headingLevel(trimmed);
    if (level > 0) {
      blocks.push({ type: "heading", level, text: trimmed.slice(level + 1) });
      i++;
      continue;
    }
    if (trimmed === "---" || trimmed === "***") {
      blocks.push({ type: "rule" });
      i++;
      continue;
    }
    if (trimmed.startsWith("> ")) {
      const quoted: string[] = [];
      while (i < lines.length && lines[i].trim().startsWith("> ")) {
        quoted.push(lines[i].trim().slice(2));
        i++;
      }
      blocks.push({ type: "quote", lines: quoted });
      continue;
    }
    if (trimmed.startsWith("- ") || orderedItem(trimmed) !== null) {
      const ordered = !trimmed.startsWith("- ");
      const items: string[] = [];
      while (i < lines.length) {
        const current = lines[i].trim();
        const item = ordered
          ? orderedItem(current)
          : current.startsWith("- ")
            ? current.slice(2)
            : null;
        if (item === null) {
          break;
        }
        items.push(item);
        i++;
      }
      blocks.push({ type: "list", ordered, items });
      continue;
    }
    const paragraph: string[] = [];
    while (
      i < lines.length &&
      lines[i].trim() !== "" &&
      headingLevel(lines[i].trim()) === 0 &&
      !lines[i].trim().startsWith("- ")
    ) {
      paragraph.push(lines[i].trim());
      i++;
    }
    blocks.push({ type: "paragraph", lines: paragraph });
  }
  return blocks;
}

export function renderBlocks(blocks: Block[]): string {
  const out: string[] = [];
  for (const block of blocks) {
    switch (block.type) {
      case "heading":
        out.push(
          `<h${block.level}>${renderInline(block.text)}</h${block.level}>`,
        );
        break;
      case "paragraph":
        out.push(`<p>${renderInline(block.lines.join(" "))}</p>`);
        break;
      case "list": {
        const tag = block.ordered ? "ol" : "ul";
        out.push(`<${tag}>`);
        for (const item of block.items) {
          out.push(`  <li>${renderInline(item)}</li>`);
        }
        out.push(`</${tag}>`);
        break;
      }
      case "code": {
        const attribute =
          block.language === "" ? "" : ` class="language-${block.language}"`;
        out.push(
          `<pre><code${attribute}>${block.lines.map(escapeHtml).join("\n")}</code></pre>`,
        );
        break;
      }
      case "quote":
        out.push(
          `<blockquote>${renderInline(block.lines.join(" "))}</blockquote>`,
        );
        break;
      case "rule":
        out.push("<hr>");
        break;
    }
  }
  return out.join("\n");
}

export function tableOfContents(blocks: Block[]): string[] {
  const entries: string[] = [];
  for (const block of blocks) {
    if (block.type === "heading") {
      const slug = block.text
        .toLowerCase()
        .split(" ")
        .filter((w) => w.length > 0)
        .join("-");
      entries.push(`${"  ".repeat(block.level - 1)}- ${block.text} (#${slug})`);
    }
  }
  return entries;
}
