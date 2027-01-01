import { CardError, Deck, DeckError, Lcg, formatCard, formatCards, parseCards } from "./cards.ts";
import { countHands, expectedHands, grouped, totalOf } from "./census.ts";
import { choose } from "./combinatorics.ts";
import { CATEGORIES, bestHand, compareHands, describe, evaluateFive, strength } from "./evaluate.ts";
import type { HandValue } from "./evaluate.ts";
import { Table, showdown } from "./showdown.ts";
import type { Seat, Standing } from "./showdown.ts";

function hand(text: string): HandValue {
  return evaluateFive(parseCards(text, 5));
}

function attempt(label: string, action: () => string): void {
  try {
    console.log(`${label}: ${action()}`);
  } catch (error) {
    if (error instanceof CardError) {
      console.log(`${label}: ${error.name} [${error.kind}] ${error.message}`);
    } else if (error instanceof DeckError) {
      console.log(`${label}: ${error.name}: ${error.message} (asked ${error.requested}, left ${error.remaining})`);
    } else {
      throw error;
    }
  }
}

// Reading cards.
attempt("parse 'as KH 10d 7c 2S'", () => formatCards(parseCards("as KH 10d 7c 2S")));
attempt("parse 'Ah Kh 1h'", () => formatCards(parseCards("Ah Kh 1h")));
attempt("parse 'Qs Qx'", () => formatCards(parseCards("Qs Qx")));
attempt("parse 'Td 9d Td 2c 3c'", () => formatCards(parseCards("Td 9d Td 2c 3c")));
attempt("a hand of 'Ah Kh Qh Jh'", () => describe(hand("Ah Kh Qh Jh")));
attempt("the best five of four cards", () => describe(bestHand(parseCards("Ah Kh Qh Jh"))));

// One hand of every category, weakest first.
const examples = [
  "Ah Jd 8c 5s 3h",
  "Ks Kd 9h 6c 2s",
  "As Ad 8s 8c Qh",
  "7s 7h 7d Kc 2d",
  "9c 8d 7h 6s 5s",
  "Kh Jh 9h 4h 2h",
  "Ts Td Th 4c 4s",
  "9s 9h 9d 9c Ad",
  "Jc Tc 9c 8c 7c",
].map(hand);
for (const value of examples) {
  const name = value.category.padEnd(15);
  console.log(`${formatCards(value.cards)}  ${name} ${describe(value).padEnd(26)} ranks ${value.tiebreak.join(" ")}`);
}
const scrambled = [4, 8, 1, 6, 0, 3, 7, 2, 5].map((index) => examples[index]).sort(compareHands);
const ordered = scrambled.every((value, index) => value === examples[index] && value.category === CATEGORIES[index]);
console.log(`sorting a scrambled copy restores this order: ${ordered}; strengths ${examples.map((v) => strength(v.category)).join("")}`);

// Kickers.
function duel(first: string, second: string): void {
  const a = hand(first);
  const b = hand(second);
  const result = compareHands(a, b);
  const mirrored = compareHands(b, a);
  const symmetric = (result > 0 && mirrored < 0) || (result < 0 && mirrored > 0) || (result === 0 && mirrored === 0);
  let verdict = "tie";
  if (result !== 0) {
    const at = a.category !== b.category ? -1 : a.tiebreak.findIndex((rank, index) => rank !== b.tiebreak[index]);
    const reason = at < 0 ? "category" : `rank ${at + 1} of ${a.tiebreak.length}, ${a.tiebreak[at]} v ${b.tiebreak[at]}`;
    verdict = `${result > 0 ? "first" : "second"} on ${reason}`;
  }
  const names = a.category === b.category && result !== 0 ? a.category : `${describe(a)} v ${describe(b)}`;
  console.log(`${first} v ${second}: ${names}: ${verdict}${symmetric ? "" : " (ASYMMETRIC)"}`);
}
duel("Ah Ad Kc 7s 3d", "As Ac Kd 7h 2c");
duel("Kh Kd 7c 7s Ad", "Ks Kc 8d 8h 2c");
duel("Qh Qd Qc 5s 5d", "Js Jh Jd As Ac");
duel("Ah Qh 9h 6h 3h", "As Qs 9s 6s 4s");
duel("9s 8s 7d 6c 5h", "9h 8d 7c 6s 5d");
// The wheel and its neighbours.
duel("Ad 2c 3h 4s 5d", "2d 3s 4h 5c 6d");
duel("Ad 2c 3h 4s 5d", "Ah Kd Qc Js 9h");
duel("As 2s 3s 4s 5s", "9h 9d 9c 9s Kd");
duel("Ts Jd Qh Kc As", "Qs Kd Ah 2c 3s");

// The best five of seven.
function sevens(holeText: string, boardText: string): void {
  const hole = parseCards(holeText, 2);
  const board = parseCards(boardText, 5);
  const best = bestHand([...hole, ...board]);
  const fromHole = best.cards.filter((card) => hole.some((mine) => formatCard(mine) === formatCard(card))).length;
  console.log(`${holeText} + ${boardText}: ${describe(best)}, ${formatCards(best.cards)} (${fromHole} from the hole)`);
}
sevens("2s 3d", "Ac Kc Qc Jc Tc");
sevens("9s 9d", "9h 4c 4d Kh Ks");
sevens("Ad Ac", "Kd Kc Qh Qs Js");
sevens("7h 7d", "7c 5s 5d 5h Ad");
sevens("8h 9h", "Th Jh Qd Kh 2s");

// Showdowns.
function seat(name: string, hole: string): Seat {
  return { name, hole: parseCards(hole, 2) };
}
function standingText(standing: Standing): string {
  const won = standing.won > 0 ? ` wins ${standing.won}` : "";
  return `${standing.seat.name} ${formatCards(standing.seat.hole)} (${describe(standing.best)})${won}`;
}
function settle(boardText: string, seats: ReadonlyArray<Seat>, pot: number): void {
  const standings = showdown(parseCards(boardText, 5), seats, pot);
  const paid = standings.reduce((sum, standing) => sum + standing.won, 0);
  console.log(`board ${boardText}, pot ${pot}, paid out ${paid}:`);
  console.log(`  ${standings.map(standingText).join("; ")}`);
}
settle("Ts 9d 8h 3c 2s", [seat("Ann", "Jh 7c"), seat("Bob", "Tc Td"), seat("Cyd", "Jd 7s")], 101);
settle("As Ks Qs Js Ts", [seat("Ann", "Ah Ad"), seat("Bob", "9s 8s"), seat("Cyd", "2c 7d")], 100);
settle("Ah 9d 7c 7s 2d", [seat("Ann", "Ac Jh"), seat("Bob", "As Qd"), seat("Cyd", "Kc Qh")], 90);
attempt("the same card in two hands", () => {
  const standings = showdown(parseCards("Ah 9d 7c 7s 2d"), [seat("Ann", "Ac Qh"), seat("Bob", "Qh Jd")], 50);
  return standings.map(standingText).join("; ");
});

// Rounds dealt from a shuffled deck.
const deck = new Deck();
const random = new Lcg(2026);
deck.shuffle(random);
const distinct = new Set(deck.all.map(formatCard)).size;
console.log(`shuffled: ${distinct} distinct cards of ${deck.all.length}, top of the deck ${formatCards(deck.all.slice(0, 6))}`);
const table = new Table(["Ann", "Bob", "Cyd", "Dee"], 200);
for (let round = 1; round <= 5; round++) {
  if (round > 1) {
    deck.shuffle(random);
  }
  const played = table.play(deck, 25);
  const winners = played.standings.filter((standing) => standing.won > 0).map(standingText);
  console.log(`round ${round}: board ${formatCards(played.board)}: ${winners.join("; ")}`);
}
const stacks = table.names.map((name) => `${name} ${table.stackOf(name)}`);
console.log(`stacks: ${stacks.join(", ")}; chips on the table ${table.totalChips}; ${deck.remaining} cards left in the deck`);
attempt("dealing 40 more cards", () => formatCards(deck.deal(40)));

// Every five-card hand of the 20-card deck, ten to ace. Five different ranks there always make a
// straight, so no hand is a plain flush or a high card.
const short = new Deck(10);
const counted = countHands(short.all);
const expected = expectedHands(10);
const full = expectedHands(2);
console.log(`${"".padEnd(16)}${"counted".padStart(8)}${"formula".padStart(8)}${"52 cards".padStart(11)}`);
for (const category of [...CATEGORIES].reverse()) {
  const found = counted.get(category) ?? 0;
  const wanted = expected.get(category) ?? 0;
  const mark = found === wanted ? "" : "  MISMATCH";
  const columns = `${grouped(found).padStart(8)}${grouped(wanted).padStart(8)}${grouped(full.get(category) ?? 0).padStart(11)}`;
  console.log(`${category.padEnd(16)}${columns}${mark}`);
}
const totals = `${grouped(totalOf(counted)).padStart(8)}${grouped(totalOf(expected)).padStart(8)}${grouped(totalOf(full)).padStart(11)}`;
console.log(`${"all hands".padEnd(16)}${totals}`);
console.log(`C(20,5) = ${grouped(choose(short.all.length, 5))}, C(52,5) = ${grouped(choose(52, 5))}`);
