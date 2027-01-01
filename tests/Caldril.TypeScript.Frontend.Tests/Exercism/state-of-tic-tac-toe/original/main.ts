import { gamestate } from './state-of-tic-tac-toe.ts'

let passed = 0
let failed = 0

function runCase(label: string, body: () => void): void {
  try {
    body()
    passed++
    console.log(`ok ${label}`)
  } catch (error) {
    failed++
    const detail = error instanceof Error ? error.message : 'unexpected thrown object'
    console.log(`FAIL ${label}: ${detail}`)
  }
}

function equalString(actual: string | undefined, expected: string | undefined): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

function throwsMessage(action: () => void, expected: string, exact: boolean): void {
  try {
    action()
  } catch (error) {
    if (error instanceof Error) {
      const matches = exact ? error.message === expected : error.message.includes(expected)
      if (matches) return
      throw new Error(`expected error message ${expected}, got ${error.message}`)
    }
    throw new Error(`expected Error with message ${expected}, got a different exception`)
  }
  throw new Error(`expected Error with message ${expected}, but nothing was thrown`)
}

runCase("state-of-tic-tac-toe > Won games > Finished game where X won via left column victory", () => {
  const board = ['XOO', 'X  ', 'X  ']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where X won via middle column victory", () => {
  const board = ['OXO', ' X ', ' X ']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where X won via right column victory", () => {
  const board = ['OOX', '  X', '  X']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where O won via left column victory", () => {
  const board = ['OXX', 'OX ', 'O  ']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where O won via middle column victory", () => {
  const board = ['XOX', ' OX', ' O ']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where O won via right column victory", () => {
  const board = ['XXO', ' XO', '  O']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where X won via top row victory", () => {
  const board = ['XXX', 'XOO', 'O  ']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where X won via middle row victory", () => {
  const board = ['O  ', 'XXX', ' O ']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where X won via bottom row victory", () => {
  const board = [' OO', 'O X', 'XXX']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where O won via top row victory", () => {
  const board = ['OOO', 'XXO', 'XX ']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where O won via middle row victory", () => {
  const board = ['XX ', 'OOO', 'X  ']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where O won via bottom row victory", () => {
  const board = ['XOX', ' XX', 'OOO']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where X won via falling diagonal victory", () => {
  const board = ['XOO', ' X ', '  X']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where X won via rising diagonal victory", () => {
  const board = ['O X', 'OX ', 'X  ']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where O won via falling diagonal victory", () => {
  const board = ['OXX', 'OOX', 'X O']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where O won via rising diagonal victory", () => {
  const board = ['  O', ' OX', 'OXX']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where X won via a row and a column victory", () => {
  const board = ['XXX', 'XOO', 'XOO']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Won games > Finished game where X won via two diagonal victories", () => {
  const board = ['XOX', 'OXO', 'XOX']
  equalString(gamestate(board), 'win')
})

runCase("state-of-tic-tac-toe > Draw games > Draw", () => {
  const board = ['XOX', 'XXO', 'OXO']
  equalString(gamestate(board), 'draw')
})

runCase("state-of-tic-tac-toe > Draw games > Another draw", () => {
  const board = ['XXO', 'OXX', 'XOO']
  equalString(gamestate(board), 'draw')
})

runCase("state-of-tic-tac-toe > Ongoing games > Ongoing game: one move in", () => {
  const board = ['   ', 'X  ', '   ']
  equalString(gamestate(board), 'ongoing')
})

runCase("state-of-tic-tac-toe > Ongoing games > Ongoing game: two moves in", () => {
  const board = ['O  ', ' X ', '   ']
  equalString(gamestate(board), 'ongoing')
})

runCase("state-of-tic-tac-toe > Ongoing games > Ongoing game: five moves in", () => {
  const board = ['X  ', ' XO', 'OX ']
  equalString(gamestate(board), 'ongoing')
})

runCase("state-of-tic-tac-toe > Invalid boards > Invalid board: X went twice", () => {
  const board = ['XX ', '   ', '   ']
  throwsMessage(() => {
    gamestate(board)
  }, 'Wrong turn order: X went twice', false)
})

runCase("state-of-tic-tac-toe > Invalid boards > Invalid board: O started", () => {
  const board = ['OOX', '   ', '   ']
  throwsMessage(() => {
    gamestate(board)
  }, 'Wrong turn order: O started', false)
})

runCase("state-of-tic-tac-toe > Invalid boards > Invalid board: X won and O kept playing", () => {
  const board = ['XXX', 'OOO', '   ']
  throwsMessage(() => {
    gamestate(board)
  }, 'Impossible board: game should have ended after the game was won', false)
})

runCase("state-of-tic-tac-toe > Invalid boards > Invalid board: players kept playing after a win", () => {
  const board = ['XXX', 'OOO', 'XOX']
  throwsMessage(() => {
    gamestate(board)
  }, 'Impossible board: game should have ended after the game was won', false)
})

console.log(`${passed} passed, ${failed} failed`)
