import { GameOfLife } from './game-of-life.ts'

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

function equalNumbers(actual: readonly number[], expected: readonly number[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} numbers, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    const value = actual.at(i)
    if (value !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${value}`)
  }
}

function equalNumberRows(actual: readonly (readonly number[])[], expected: readonly (readonly number[])[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} rows, got ${actual.length}`)
  }
  for (let row = 0; row < expected.length; row++) {
    const values = actual.at(row)
    if (values === undefined) throw new Error(`missing row ${row}`)
    equalNumbers(values, expected[row])
  }
}

runCase("Game of Life > empty matrix", () => {
  const matrix: number[][] = []
  const game = new GameOfLife(matrix)
  game.tick()
  const expected: number[][] = []
  equalNumberRows(game.state(), expected)
})

runCase("Game of Life > live cells with zero live neighbors die", () => {
  const matrix = [
    [0, 0, 0],
    [0, 1, 0],
    [0, 0, 0],
  ]
  const game = new GameOfLife(matrix)
  game.tick()
  const expected = [
    [0, 0, 0],
    [0, 0, 0],
    [0, 0, 0],
  ]
  equalNumberRows(game.state(), expected)
})

runCase("Game of Life > live cells with only one live neighbor die", () => {
  const matrix = [
    [0, 0, 0],
    [0, 1, 0],
    [0, 1, 0],
  ]
  const game = new GameOfLife(matrix)
  game.tick()
  const expected = [
    [0, 0, 0],
    [0, 0, 0],
    [0, 0, 0],
  ]
  equalNumberRows(game.state(), expected)
})

runCase("Game of Life > live cells with two live neighbors stay alive", () => {
  const matrix = [
    [1, 0, 1],
    [1, 0, 1],
    [1, 0, 1],
  ]
  const game = new GameOfLife(matrix)
  game.tick()
  const expected = [
    [0, 0, 0],
    [1, 0, 1],
    [0, 0, 0],
  ]
  equalNumberRows(game.state(), expected)
})

runCase("Game of Life > live cells with three live neighbors stay alive", () => {
  const matrix = [
    [0, 1, 0],
    [1, 0, 0],
    [1, 1, 0],
  ]
  const game = new GameOfLife(matrix)
  game.tick()
  const expected = [
    [0, 0, 0],
    [1, 0, 0],
    [1, 1, 0],
  ]
  equalNumberRows(game.state(), expected)
})

runCase("Game of Life > dead cells with three live neighbors become alive", () => {
  const matrix = [
    [1, 1, 0],
    [0, 0, 0],
    [1, 0, 0],
  ]
  const game = new GameOfLife(matrix)
  game.tick()
  const expected = [
    [0, 0, 0],
    [1, 1, 0],
    [0, 0, 0],
  ]
  equalNumberRows(game.state(), expected)
})

runCase("Game of Life > live cells with four or more neighbors die", () => {
  const matrix = [
    [1, 1, 1],
    [1, 1, 1],
    [1, 1, 1],
  ]
  const game = new GameOfLife(matrix)
  game.tick()
  const expected = [
    [1, 0, 1],
    [0, 0, 0],
    [1, 0, 1],
  ]
  equalNumberRows(game.state(), expected)
})

runCase("Game of Life > bigger matrix", () => {
  const matrix = [
    [1, 1, 0, 1, 1, 0, 0, 0],
    [1, 0, 1, 1, 0, 0, 0, 0],
    [1, 1, 1, 0, 0, 1, 1, 1],
    [0, 0, 0, 0, 0, 1, 1, 0],
    [1, 0, 0, 0, 1, 1, 0, 0],
    [1, 1, 0, 0, 0, 1, 1, 1],
    [0, 0, 1, 0, 1, 0, 0, 1],
    [1, 0, 0, 0, 0, 0, 1, 1],
  ]
  const game = new GameOfLife(matrix)
  game.tick()
  const expected = [
    [1, 1, 0, 1, 1, 0, 0, 0],
    [0, 0, 0, 0, 0, 1, 1, 0],
    [1, 0, 1, 1, 1, 1, 0, 1],
    [1, 0, 0, 0, 0, 0, 0, 1],
    [1, 1, 0, 0, 1, 0, 0, 1],
    [1, 1, 0, 1, 0, 0, 0, 1],
    [1, 0, 0, 0, 0, 0, 0, 0],
    [0, 0, 0, 0, 0, 0, 1, 1],
  ]
  equalNumberRows(game.state(), expected)
})

console.log(`${passed} passed, ${failed} failed`)
