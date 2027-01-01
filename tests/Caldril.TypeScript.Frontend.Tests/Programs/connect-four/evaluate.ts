import { COLUMNS, LINE_VALUES, ROWS, linesOfFour } from "./board.ts";
import type { Board, Player } from "./board.ts";

// Scores a position that nobody has won from one player's side: positive is good for that player.
export type Evaluate = (board: Board, player: Player) => number;

// The board's own running count of open lines.
export const openLines: Evaluate = (board, player) => board.lineBalance(player);

// The same score counted from scratch, to check the running count against.
export function recountLines(board: Board, player: Player): number {
  let total = 0;
  for (const line of linesOfFour()) {
    let mine = 0;
    let theirs = 0;
    for (const index of line) {
      const cell = board.at(index);
      if (cell === player) {
        mine += 1;
      } else if (cell !== undefined) {
        theirs += 1;
      }
    }
    if (theirs === 0) {
      total += LINE_VALUES[mine];
    } else if (mine === 0) {
      total -= LINE_VALUES[theirs];
    }
  }
  return total;
}

// How many lines of four pass through each cell: the centre and the lower middle count most.
export function cellWorth(): number[] {
  const worth: number[] = [];
  for (let index = 0; index < COLUMNS * ROWS; index++) {
    worth.push(0);
  }
  for (const line of linesOfFour()) {
    for (const index of line) {
      worth[index] += 1;
    }
  }
  return worth;
}

// A simpler evaluator: each disc is worth the number of lines through its cell, whoever blocks them.
export function centreControl(): Evaluate {
  const worth = cellWorth();
  return (board, player) => {
    let total = 0;
    worth.forEach((value, index) => {
      const cell = board.at(index);
      if (cell === player) {
        total += value;
      } else if (cell !== undefined) {
        total -= value;
      }
    });
    return total;
  };
}
