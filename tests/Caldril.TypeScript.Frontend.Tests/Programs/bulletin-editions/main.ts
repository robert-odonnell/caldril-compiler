import { compile } from "./template.ts";
import { parseBlocks, renderBlocks, tableOfContents } from "./blocks.ts";

type Edition = {
  station: string;
  day: string;
  notices: string[];
  editor?: string;
};

const masthead = compile("# {{station}} bulletin");
const footer = compile("Edited by *{{editor|duty desk}}* on {{day}}.");

function publish(issue: Edition): void {
  const fields = new Map([
    ["station", issue.station],
    ["day", issue.day],
  ]);
  if (issue.editor !== undefined) fields.set("editor", issue.editor);
  const lines = [
    masthead(fields),
    "",
    "## Notices",
    ...issue.notices.map((n) => "- " + n),
    "",
    footer(fields),
  ];
  const blocks = parseBlocks(lines.join("\n"));
  console.log("Contents: " + tableOfContents(blocks).join(" / "));
  console.log(renderBlocks(blocks));
}

publish({
  station: "Malmö",
  day: "Monday",
  editor: "Inès",
  notices: [
    "**Quay 3** is open",
    "Use the [map](/quays)",
    "Code `BLUE` at reception",
  ],
});
publish({
  station: "Rīga",
  day: "Tuesday",
  notices: ["Overnight mail at *pier 1*", "Bring pass & receipt"],
});

type Notice = {
  id: string;
  station: string;
  first: number;
  last: number;
  priority: number;
  message: string;
};
class NoticeBoard {
  private notices = new Map<string, Notice>();
  update(notice: Notice): void {
    if (notice.last < notice.first)
      throw new Error("invalid day range for " + notice.id);
    const { id, station, first, last, priority, message } = notice;
    this.notices.set(id, { id, station, first, last, priority, message });
  }
  withdraw(id: string): boolean {
    return this.notices.delete(id);
  }
  edition(station: string, day: number): Edition {
    const selected = [...this.notices.values()].filter(
      (n) =>
        (n.station === "all" || n.station === station) &&
        n.first <= day &&
        day <= n.last,
    );
    selected.sort((a, b) =>
      a.priority !== b.priority
        ? b.priority - a.priority
        : a.id < b.id
          ? -1
          : a.id > b.id
            ? 1
            : 0,
    );
    return {
      station,
      day: "service day " + day,
      notices: selected.map((n) => n.message),
    };
  }
}
const board = new NoticeBoard();
board.update({
  id: "P12",
  station: "all",
  first: 1,
  last: 4,
  priority: 1,
  message: "*Office* opens at seven.",
});
board.update({
  id: "M01",
  station: "Malmö",
  first: 2,
  last: 3,
  priority: 3,
  message: "**Use pier 2** during refit.",
});
board.update({
  id: "R07",
  station: "Rīga",
  first: 2,
  last: 4,
  priority: 2,
  message: "East ramp for bicycles.",
});
publish(board.edition("Malmö", 2));
publish(board.edition("Rīga", 3));
console.log("withdraw office notice: " + board.withdraw("P12"));
board.update({
  id: "R07",
  station: "Rīga",
  first: 4,
  last: 6,
  priority: 2,
  message: "[West ramp](/ramps/west) reopened.",
});
publish(board.edition("Rīga", 4));
