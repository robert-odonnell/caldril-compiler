// Project selection (maximum-weight closure): choose a set of items closed under "requires"
// with the largest total value. The best value is the sum of the gains minus a minimum cut.
import { FlowNetwork } from "./network.ts";

export interface Item {
  readonly name: string;
  readonly value: number; // revenue when positive, a cost when negative
  readonly requires: readonly string[];
}

export interface Selection {
  readonly chosen: string[];
  readonly value: number;
  readonly gains: number;
  readonly cut: number;
}

export function selectProjects(items: readonly Item[]): Selection {
  const network = new FlowNetwork<string>((label) => label);
  network.addNodes(["(source)", "(sink)"]);
  network.addNodes(items.map((item) => item.name));
  let gains = 0;
  for (const item of items) {
    if (item.value > 0) {
      network.addEdge("(source)", item.name, item.value);
      gains += item.value;
    } else if (item.value < 0) {
      network.addEdge(item.name, "(sink)", -item.value);
    }
  }
  // A dependency may never be cut: give it more capacity than all the gains together.
  for (const item of items) {
    for (const needed of item.requires) {
      network.addEdge(item.name, needed, gains + 1);
    }
  }
  const cut = network.maxFlow("(source)", "(sink)");
  const chosen = network.minCut("(source)").sourceSide.filter((name) => name !== "(source)");
  return { chosen, value: gains - cut, gains, cut };
}
