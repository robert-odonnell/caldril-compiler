import { Board } from "./board.ts";
import type { Player } from "./board.ts";
import type { SearchResult, Searcher } from "./search.ts";

export interface Contestant {
  readonly name: string;
  readonly searcher: Searcher;
}

export interface GameRecord {
  readonly opening: string;
  readonly moves: string;
  readonly winner: Player | undefined;
  readonly board: Board;
  // Positions each side's searches visited over the whole game.
  readonly nodes: Record<Player, number>;
  // The largest single search of the game.
  readonly peak: number;
}

// Plays a game to its end from the position reached by the opening moves.
export function playGame(x: Contestant, o: Contestant, opening: string = ""): GameRecord {
  const board = Board.parse(opening);
  const nodes: Record<Player, number> = { X: 0, O: 0 };
  let peak = 0;
  while (!board.isOver) {
    const player = board.toMove;
    const contestant = player === "X" ? x : o;
    const result = contestant.searcher.bestMove(board);
    nodes[player] += result.nodes;
    peak = Math.max(peak, result.nodes);
    board.drop(result.column);
  }
  return { opening, moves: board.moves, winner: board.winner, board, nodes, peak };
}

export function outcome(record: GameRecord, x: Contestant, o: Contestant): string {
  if (record.winner === undefined) {
    return `a draw after ${record.board.moveCount} discs`;
  }
  const name = record.winner === "X" ? x.name : o.name;
  return `${record.winner} (${name}) wins with disc ${record.board.moveCount}`;
}

export interface Analysis {
  readonly label: string;
  readonly result: SearchResult;
}

// Runs several searchers on one position, for comparing what each one visits.
export function analyse(board: Board, searchers: ReadonlyArray<[string, Searcher]>): Analysis[] {
  return searchers.map(([label, searcher]) => ({ label, result: searcher.bestMove(board) }));
}
