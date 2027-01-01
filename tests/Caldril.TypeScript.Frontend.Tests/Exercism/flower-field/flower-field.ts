const FLOWER = '*'

const DELTAS: [number, number][] = [
  [-1, -1],
  [-1, 0],
  [-1, 1],
  [1, 1],
  [1, 0],
  [1, -1],
  [0, 1],
  [0, -1],
]

export function annotate(rows: string[]): string[] {
  if (noDataPresent(rows)) {
    return rows
  }

  const inputBoard = rows.map((row) => [...row])

  const result = inputBoard.map((row, x) =>
    [...row].map((cell, y) => cellToFlowerOrCount(cell, inputBoard, x, y))
  )

  return stringify(result)
}

function cellToFlowerOrCount(
  cell: string,
  inputBoard: string[][],
  x: number,
  y: number
): string {
  if (cell === FLOWER) {
    return FLOWER
  }
  const neighbors = countAdjacentFlowers(inputBoard, x, y)
  return neighbors === 0 ? ' ' : String(neighbors)
}

function countAdjacentFlowers(board: string[][], x: number, y: number): number {
  return DELTAS.filter((d) => adjacentSquareIsOnBoard(board, x, y, d)).filter(
    (d) => adjacentSquareHasFlower(board, x, y, d)
  ).length
}

function stringify(board: string[][]): string[] {
  return board.map((row) => row.join(''))
}

function noDataPresent(rows: string[]): boolean {
  return rows.length === 0 || rows[0].length === 0
}

function adjacentSquareIsOnBoard(
  board: string[][],
  x: number,
  y: number,
  d: [number, number]
): boolean {
  const row = x + d[0]
  const column = y + d[1]
  return row >= 0 && row < board.length && column >= 0 && column < (board.at(row)?.length ?? 0)
}

function adjacentSquareHasFlower(
  board: string[][],
  x: number,
  y: number,
  d: [number, number]
): boolean {
  return board.at(x + d[0])?.at(y + d[1]) === FLOWER
}
