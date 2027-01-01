import { Trie } from "./trie.ts";
import { correct } from "./edits.ts";

class Glossary {
  private words = new Trie();
  private sources = new Map<string, Map<string, number>>();
  private tokens(text: string): string[] {
    let word = "";
    const result: string[] = [];
    for (const ch of text.toLowerCase()) {
      if ((ch >= "a" && ch <= "z") || "åäöéèêôïø".includes(ch)) word += ch;
      else if (word !== "") {
        result.push(word);
        word = "";
      }
    }
    if (word !== "") result.push(word);
    return result;
  }
  replace(page: string, text: string): void {
    for (const [word, pages] of this.sources) {
      pages.delete(page);
      if (pages.size === 0) {
        this.sources.delete(word);
        this.words.remove(word);
      }
    }
    for (const word of this.tokens(text)) {
      const pages = this.sources.get(word) ?? new Map<string, number>();
      pages.set(page, (pages.get(page) ?? 0) + 1);
      this.sources.set(word, pages);
      this.words.insert(word);
    }
  }
  prefix(prefix: string): void {
    const hits = this.words
      .complete(prefix, this.words.size)
      .map((word) => {
        const pages = this.sources.get(word)!;
        const uses = [...pages.values()].reduce((a, b) => a + b, 0);
        return { word, uses, pages: [...pages.keys()] };
      })
      .sort((a, b) => b.uses - a.uses);
    console.log(`${prefix}*: ${this.words.countWithPrefix(prefix)} entries`);
    for (const hit of hits)
      console.log(`  ${hit.word} x${hit.uses} [${hit.pages.join(",")}]`);
  }
  shared(a: string, b: string): string[] {
    const words: string[] = [];
    for (const [word, sources] of this.sources) {
      if (sources.has(a) && sources.has(b)) words.push(word);
    }
    return words.sort();
  }
  suggest(input: string): void {
    const candidates = this.words
      .complete("", this.words.size)
      .map((word) => ({ word, edit: correct(input, word) }));
    candidates.sort((a, b) => a.edit.cost - b.edit.cost);
    const best = candidates.at(0);
    if (best !== undefined)
      console.log(`${input} -> ${best.word}: ${best.edit.steps.join("; ")}`);
  }
}

const glossary = new Glossary();

glossary.replace("menu", "Café crème, café noir. Citron et cacao.");
glossary.replace("map", "Café du port. Canal, canaux, côte.");
glossary.replace("notes", "Citron, citronné et caféiné.");
console.log("menu + map: [" + glossary.shared("menu", "map").join(", ") + "]");
glossary.prefix("ca");
glossary.prefix("ci");
glossary.suggest("caffé");
glossary.replace("menu", "Thé noir et citron.");
glossary.replace("map", "Port du canal.");
console.log("menu + map: [" + glossary.shared("menu", "map").join(", ") + "]");
glossary.prefix("ca");
glossary.prefix("ci");
glossary.suggest("canl");

glossary.replace("notes", "");
glossary.prefix("ci");
glossary.suggest("canaux");
