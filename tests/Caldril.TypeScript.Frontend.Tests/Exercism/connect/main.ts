import { Board } from './connect.ts'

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

runCase("Judging a game of connect > an empty board has no winner", () => {
  const board = [
    '. . . . .',
    ' . . . . .',
    '  . . . . .',
    '   . . . . .',
    '    . . . . .',
  ]
  equalString(new Board(board).winner(), '')
})

runCase("Judging a game of connect > X can win on a 1x1 board", () => {
  const board = ['X']
  equalString(new Board(board).winner(), 'X')
})

runCase("Judging a game of connect > O can win on a 1x1 board", () => {
  const board = ['O']
  equalString(new Board(board).winner(), 'O')
})

runCase("Judging a game of connect > only edges does not make a winner", () => {
  const board = ['O O O X', ' X . . X', '  X . . X', '   X O O O']
  equalString(new Board(board).winner(), '')
})

runCase("Judging a game of connect > illegal diagonal does not make a winner", () => {
  const board = [
    'X O . .',
    ' O X X X',
    '  O X O .',
    '   . O X .',
    '    X X O O',
  ]
  equalString(new Board(board).winner(), '')
})

runCase("Judging a game of connect > nobody wins crossing adjacent angles", () => {
  const board = [
    'X . . .',
    ' . X O .',
    '  O . X O',
    '   . O . X',
    '    . . O .',
  ]
  equalString(new Board(board).winner(), '')
})

runCase("Judging a game of connect > X wins crossing from left to right", () => {
  const board = [
    '. O . .',
    ' O X X X',
    '  O X O .',
    '   X X O X',
    '    . O X .',
  ]
  equalString(new Board(board).winner(), 'X')
})

runCase("Judging a game of connect > O wins crossing from top to bottom", () => {
  const board = [
    '. O . .',
    ' O X X X',
    '  O O O .',
    '   X X O X',
    '    . O X .',
  ]
  equalString(new Board(board).winner(), 'O')
})

runCase("Judging a game of connect > X wins using a convoluted path", () => {
  const board = [
    '. X X . .',
    ' X . X . X',
    '  . X . X .',
    '   . X X . .',
    '    O O O O O',
  ]
  equalString(new Board(board).winner(), 'X')
})

runCase("Judging a game of connect > X wins using a spiral path", () => {
  const board = [
    'O X X X X X X X X',
    ' O X O O O O O O O',
    '  O X O X X X X X O',
    '   O X O X O O O X O',
    '    O X O X X X O X O',
    '     O X O O O X O X O',
    '      O X X X X X O X O',
    '       O O O O O O O X O',
    '        X X X X X X X X O',
  ]
  equalString(new Board(board).winner(), 'X')
})

console.log(`${passed} passed, ${failed} failed`)
