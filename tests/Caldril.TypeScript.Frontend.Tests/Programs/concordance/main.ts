interface Hit {
  mentions: number;
  pages: Set<number>;
}

class Concordance {
  private index = new Map<string, Hit>();

  add(page: number, text: string): void {
    let word = "";
    const finish = (): void => {
      if (word === "") return;
      let hit = this.index.get(word);
      if (hit === undefined) {
        hit = { mentions: 0, pages: new Set<number>() };
        this.index.set(word, hit);
      }
      hit.mentions++;
      hit.pages.add(page);
      word = "";
    };
    for (const ch of text.toLowerCase()) {
      if (ch >= "a" && ch <= "z") {
        word += ch;
      } else {
        finish();
      }
    }
    finish();
  }

  report(minimum: number): string[] {
    const rows = [...this.index.entries()];
    rows.sort(([left, a], [right, b]) => {
      const coverage = b.pages.size - a.pages.size;
      if (coverage !== 0) return coverage;
      const uses = b.mentions - a.mentions;
      if (uses !== 0) return uses;
      return left < right ? -1 : left > right ? 1 : 0;
    });
    const lines: string[] = [];
    for (const [word, hit] of rows) {
      if (hit.pages.size >= minimum) {
        lines.push(`${word}: ${hit.mentions} on ${pageRanges([...hit.pages])}`);
      }
    }
    return lines;
  }
}

function pageRanges(pages: number[]): string {
  pages.sort((a, b) => a - b);
  const spans: string[] = [];
  let start = 0;
  for (let end = 1; end <= pages.length; end++) {
    if (end < pages.length && pages[end] === pages[end - 1] + 1) {
      continue;
    }
    const first = pages[start];
    const last = pages[end - 1];
    spans.push(first === last ? `${first}` : `${first}-${last}`);
    start = end;
  }
  return spans.join(",");
}

const book = new Concordance();
book.add(1, "Wind: north wind. Low tide.");
book.add(2, "North quay; boats at low tide.");
book.add(4, "Wind at dusk. Boats return.");
book.add(5, "North wind, high tide.");
book.add(7, "Dusk on the north quay.");
book.add(8, "Boats return to the quay.");

for (const coverage of [2, 3, 4]) {
  console.log(`on at least ${coverage} pages`);
  for (const line of book.report(coverage)) {
    console.log(`  ${line}`);
  }
}
