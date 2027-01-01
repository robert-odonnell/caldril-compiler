const W = 8
const H = 8
const STARTING: Positions = { black: [0, 3], white: [7, 3] }

type Position = readonly [number, number]
type Board = string[]

type Positions = {
  white: Position
  black: Position
}

function invalidPosition({ white, black }: Positions): boolean {
  if (white[0] < 0 || white[0] >= H || white[1] < 0 || white[1] >= W) {
    return true
  }

  if (black[0] < 0 || black[0] >= H || black[1] < 0 || black[1] >= W) {
    return true
  }

  return false
}

function samePosition({ white, black }: Positions): boolean {
  return white[0] === black[0] && white[1] === black[1]
}

function constructBoard({ black, white }: Positions): Board {
  const board: Board = []
  for (let row = 0; row < H; row++) {
    for (let col = 0; col < W; col++) {
      if (black[0] === row && black[1] === col) board.push('B')
      else if (white[0] === row && white[1] === col) board.push('W')
      else board.push('_')
    }
  }
  return board
}

export class QueenAttack {
  public readonly black: Position
  public readonly white: Position
  public readonly board: string[]

  constructor(params: Partial<Positions> = {}) {
    const fullParams: Positions = { black: params.black ?? STARTING.black, white: params.white ?? STARTING.white }
    if (invalidPosition(fullParams)) {
      throw new Error('Queen must be placed on the board')
    }

    if (samePosition(fullParams)) {
      throw new Error('Queens cannot share the same space')
    }

    this.black = fullParams.black
    this.white = fullParams.white
    this.board = constructBoard(fullParams)
  }

  public get canAttack(): boolean {
    // Same row or column
    if (this.black[0] === this.white[0] || this.black[1] === this.white[1]) {
      return true
    }

    // Diagonally
    return (
      Math.abs(this.black[0] - this.white[0]) ===
      Math.abs(this.black[1] - this.white[1])
    )
  }

  public toString(): string {
    return Array.from({ length: H }, (_, row) =>
      this.board.slice(row * H, row * H + W).join(' ')
    ).join('\n')
  }
}
