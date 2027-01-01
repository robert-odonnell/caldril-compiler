import { PriorityQueue } from "./heap.ts";

type Node =
  { kind: "symbol"; ch: string } | { kind: "branch"; left: Node; right: Node };

interface Weighted {
  weight: number;
  order: number;
  node: Node;
}

interface Packet {
  bytes: number[];
  bits: number;
}

class Codebook {
  private root: Node;
  private words = new Map<string, string>();
  constructor(training: string) {
    const counts = new Map<string, number>();
    for (const ch of training) counts.set(ch, (counts.get(ch) ?? 0) + 1);
    const heap = new PriorityQueue<Weighted>((a, b) =>
      a.weight === b.weight ? a.order - b.order : a.weight - b.weight,
    );
    let order = 0;
    for (const ch of [...counts.keys()].sort())
      heap.push({
        weight: counts.get(ch)!,
        order: order++,
        node: { kind: "symbol", ch },
      });
    if (heap.size === 0) throw new Error("empty alphabet");
    while (heap.size > 1) {
      const a = heap.pop()!,
        b = heap.pop()!;
      heap.push({
        weight: a.weight + b.weight,
        order: order++,
        node: { kind: "branch", left: a.node, right: b.node },
      });
    }
    this.root = heap.pop()!.node;
    const visit = (node: Node, prefix: string): void => {
      if (node.kind === "symbol") {
        this.words.set(node.ch, prefix === "" ? "0" : prefix);
        return;
      }
      visit(node.left, prefix + "0");
      visit(node.right, prefix + "1");
    };
    visit(this.root, "");
  }
  describe(): string {
    return [...this.words]
      .map(([ch, value]) => `${ch === " " ? "space" : ch}=${value}`)
      .join(" ");
  }
  encode(message: string): Packet {
    const bytes: number[] = [];
    let byte = 0,
      bits = 0;
    for (const ch of message) {
      const word = this.words.get(ch);
      if (word === undefined) throw new Error("unknown symbol " + ch);
      for (const digit of word) {
        byte = (byte << 1) | (digit === "1" ? 1 : 0);
        bits++;
        if (bits % 8 === 0) {
          bytes.push(byte);
          byte = 0;
        }
      }
    }
    if (bits % 8 !== 0) bytes.push(byte << (8 - (bits % 8)));
    return { bits, bytes };
  }
  decode(packet: Packet): string {
    if (packet.bits < 0 || packet.bytes.length !== Math.ceil(packet.bits / 8))
      throw new Error("invalid bit count");
    let out = "",
      node = this.root;
    for (let i = 0; i < packet.bits; i++) {
      const bit = (packet.bytes[Math.floor(i / 8)] >> (7 - (i % 8))) & 1;
      if (node.kind === "symbol") {
        if (bit !== 0) throw new Error("invalid singleton code");
        out += node.ch;
        continue;
      }
      node = bit === 0 ? node.left : node.right;
      if (node.kind === "symbol") {
        out += node.ch;
        node = this.root;
      }
    }
    if (node !== this.root) throw new Error("truncated codeword");
    return out;
  }
}

function transmit(training: string, messages: string[]): void {
  const codes = new Codebook(training);
  console.log("codes " + codes.describe());
  let bits = 0,
    bytes = 0;
  for (const message of messages) {
    try {
      const packet = codes.encode(message);
      const copy = codes.decode(packet);
      if (copy !== message) throw new Error("payload changed");
      bits += packet.bits;
      bytes += packet.bytes.length;
      console.log(`[${copy}] ${packet.bits} bits [${packet.bytes.join(",")}]`);
    } catch (error) {
      if (!(error instanceof Error)) throw error;
      console.log(error.message);
    }
  }
  console.log(
    `${bits} bits in ${bytes} bytes, ${bytes * 8 - bits} padding bits`,
  );
}

transmit("les marées et les îles", [
  "les",
  "marées",
  "îles",
  "les îles",
  "été",
  "",
  "mer!",
]);
transmit("xxxxxxxx", ["x", "xxxx", "xxxxxxxxx", "y"]);
transmit("ABCD", ["ABCD", "DCBA", "AAABB", ""]);

function damagedPackets(training: string, message: string): void {
  const book = new Codebook(training);
  const original = book.encode(message);
  const short = { bytes: original.bytes.slice(1), bits: original.bits };
  const trailing = { bytes: [...original.bytes, 0], bits: original.bits };
  const reversed = {
    bytes: original.bytes.slice().reverse(),
    bits: original.bits,
  };
  for (const [label, packet] of new Map<string, Packet>([
    ["missing first byte", short],
    ["stray byte", trailing],
    ["reversed payload", reversed],
  ])) {
    try {
      console.log(`${label}: [${book.decode(packet)}]`);
    } catch (error) {
      if (!(error instanceof Error)) throw error;
      console.log(label + ": " + error.message);
    }
  }
}

damagedPackets("marée basse", "marée");
damagedPackets("xxxxx", "xxx");

try {
  new Codebook("");
} catch (error) {
  if (!(error instanceof Error)) throw error;
  console.log("training: " + error.message);
}
