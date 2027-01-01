import { QueenAttack } from './queen-attack.ts'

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
    const got = actual.at(i)
    const want = expected.at(i)
    if (got !== want) throw new Error(`at index ${i}, expected ${want}, got ${got}`)
  }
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

function equalBoolean(actual: boolean, expected: boolean): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

function equalString(actual: string | undefined, expected: string | undefined): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

runCase("Queens > Test creation of Queens with valid and invalid positions > queen with a valid position", () => {
  const queens = new QueenAttack({ white: [2, 2] })
  equalNumbers(queens.white, [2, 2])
})

runCase("Queens > Test creation of Queens with valid and invalid positions > queen must have positive row", () => {
  const positioning: { white?: readonly [number, number]; black?: readonly [number, number] } = { white: [-2, 2] }
  const expectedError = 'Queen must be placed on the board'
  throwsMessage(() => { new QueenAttack(positioning) }, expectedError, false)
})

runCase("Queens > Test creation of Queens with valid and invalid positions > queen must have row on board", () => {
  const positioning: { white?: readonly [number, number]; black?: readonly [number, number] } = { white: [8, 4] }
  const expectedError = 'Queen must be placed on the board'
  throwsMessage(() => { new QueenAttack(positioning) }, expectedError, false)
})

runCase("Queens > Test creation of Queens with valid and invalid positions > queen must have positive column", () => {
  const positioning: { white?: readonly [number, number]; black?: readonly [number, number] } = { white: [2, -2] }
  const expectedError = 'Queen must be placed on the board'
  throwsMessage(() => { new QueenAttack(positioning) }, expectedError, false)
})

runCase("Queens > Test creation of Queens with valid and invalid positions > queen must have column on board", () => {
  const positioning: { white?: readonly [number, number]; black?: readonly [number, number] } = { white: [4, 8] }
  const expectedError = 'Queen must be placed on the board'
  throwsMessage(() => { new QueenAttack(positioning) }, expectedError, false)
})

runCase("Queens > Test creation of Queens with valid and invalid positions > two queens cannot occupy the same space", () => {
  const positioning: { white?: readonly [number, number]; black?: readonly [number, number] } = { white: [2, 4], black: [2, 4] }
  const expectedError = 'Queens cannot share the same space'
  throwsMessage(() => { new QueenAttack(positioning) }, expectedError, false)
})

runCase("Queens > Test the ability of one queen to attack another > queens cannot attack", () => {
  const queens = new QueenAttack({ white: [2, 4], black: [6, 6] })
  equalBoolean(queens.canAttack, false)
})

runCase("Queens > Test the ability of one queen to attack another > queens can attack when they are on the same row", () => {
  const queens = new QueenAttack({ white: [2, 4], black: [2, 6] })
  equalBoolean(queens.canAttack, true)
})

runCase("Queens > Test the ability of one queen to attack another > queens can attack when they are on the same column", () => {
  const queens = new QueenAttack({ white: [4, 5], black: [2, 5] })
  equalBoolean(queens.canAttack, true)
})

runCase("Queens > Test the ability of one queen to attack another > queens can attack diagonally", () => {
  const queens = new QueenAttack({ white: [2, 2], black: [0, 4] })
  equalBoolean(queens.canAttack, true)
})

runCase("Queens > Test the ability of one queen to attack another > queens can attack another diagonally", () => {
  const queens = new QueenAttack({ white: [2, 2], black: [3, 1] })
  equalBoolean(queens.canAttack, true)
})

runCase("Queens > Test the ability of one queen to attack another > queens can attack yet another diagonally", () => {
  const queens = new QueenAttack({ white: [2, 2], black: [1, 1] })
  equalBoolean(queens.canAttack, true)
})

runCase("Queens > Test the ability of one queen to attack another > queens can attack diagonally, really", () => {
  const queens = new QueenAttack({ white: [1, 7], black: [0, 6] })
  equalBoolean(queens.canAttack, true)
})

runCase("Queens > Test the ability of one queen to attack another > queens can attack on a north-east/south-west diagonal", () => {
  const queens = new QueenAttack({ white: [7, 0], black: [0, 7] })
  equalBoolean(queens.canAttack, true)
})

runCase("Queens > Test the ability of one queen to attack another > queens can attack on another ne/sw diagonal", () => {
  const queens = new QueenAttack({ white: [2, 6], black: [5, 3] })
  equalBoolean(queens.canAttack, true)
})

runCase("Queens > Test the ability of one queen to attack another > queens cannot attack if falling diagonals are only the same when reflected across the longest falling diagonal", () => {
  const queens = new QueenAttack({ white: [4, 1], black: [2, 5] })
  equalBoolean(queens.canAttack, false)
})

runCase("Queens > Test the board visualisation > board", () => {
  const positioning: { white?: readonly [number, number]; black?: readonly [number, number] } = { white: [3, 2], black: [6, 5] }
  const queens = new QueenAttack(positioning)
  const board = [
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ W _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ B _ _',
    '_ _ _ _ _ _ _ _',
  ].join('\n')
  equalString(queens.toString(), board)
})

runCase("Queens > Test the board visualisation > board with queens at their starting positions", () => {
  const queens = new QueenAttack()
  const board = [
    '_ _ _ B _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ W _ _ _ _',
  ].join('\n')
  equalString(queens.toString(), board)
})

runCase("Queens > Test the board visualisation > board with the black queen at her starting positions", () => {
  const queens = new QueenAttack({ white: [1, 6] })
  const board = [
    '_ _ _ B _ _ _ _',
    '_ _ _ _ _ _ W _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
  ].join('\n')
  equalString(queens.toString(), board)
})

runCase("Queens > Test the board visualisation > board with queens at the edges", () => {
  const positioning: { white?: readonly [number, number]; black?: readonly [number, number] } = { white: [0, 0], black: [7, 7] }
  const queens = new QueenAttack(positioning)
  const board = [
    'W _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ _',
    '_ _ _ _ _ _ _ B',
  ].join('\n')
  equalString(queens.toString(), board)
})

console.log(`${passed} passed, ${failed} failed`)
