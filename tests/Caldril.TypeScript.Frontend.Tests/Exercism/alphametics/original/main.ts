import { solve } from './alphametics.ts'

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

function check(condition: boolean, detail: string): void {
  if (!condition) throw new Error(detail)
}

type Assignment = { [letter: string]: number }
function equalAssignment(actual: Assignment | undefined, expected: Assignment): void {
  if (actual === undefined) throw new Error('expected an assignment, got undefined')
  if (Object.keys(actual).length !== Object.keys(expected).length) throw new Error('assignment key count differs')
  for (const letter of Object.keys(expected)) {
    if (actual[letter] !== expected[letter]) {
      throw new Error(`for ${letter}, expected ${expected[letter]}, got ${actual[letter]}`)
    }
  }
}

runCase("Solve the alphametics puzzle > puzzle with three letters", () => {
  const puzzle = 'I + BB == ILL'
  const expected: Assignment = {
    I: 1,
    B: 9,
    L: 0,
  }
  equalAssignment(solve(puzzle), expected)
})

runCase("Solve the alphametics puzzle > solution must have unique value for each letter", () => {
  const puzzle = 'A == B'
  check(solve(puzzle) === undefined, "expected solve(puzzle) to be undefined")
})

runCase("Solve the alphametics puzzle > leading zero solution is invalid", () => {
  const puzzle = 'ACA + DD == BD'
  check(solve(puzzle) === undefined, "expected solve(puzzle) to be undefined")
})

runCase("Solve the alphametics puzzle > puzzle with four letters", () => {
  const puzzle = 'AS + A == MOM'
  const expected: Assignment = {
    A: 9,
    S: 2,
    M: 1,
    O: 0,
  }
  equalAssignment(solve(puzzle), expected)
})

runCase("Solve the alphametics puzzle > puzzle with six letters", () => {
  const puzzle = 'NO + NO + TOO == LATE'
  const expected: Assignment = {
    N: 7,
    O: 4,
    T: 9,
    L: 1,
    A: 0,
    E: 2,
  }
  equalAssignment(solve(puzzle), expected)
})

runCase("Solve the alphametics puzzle > puzzle with seven letters", () => {
  const puzzle = 'HE + SEES + THE == LIGHT'
  const expected: Assignment = {
    E: 4,
    G: 2,
    H: 5,
    I: 0,
    L: 1,
    S: 9,
    T: 7,
  }
  equalAssignment(solve(puzzle), expected)
})

runCase("Solve the alphametics puzzle > puzzle with eight letters", () => {
  const puzzle = 'SEND + MORE == MONEY'
  const expected: Assignment = {
    S: 9,
    E: 5,
    N: 6,
    D: 7,
    M: 1,
    O: 0,
    R: 8,
    Y: 2,
  }
  equalAssignment(solve(puzzle), expected)
})

runCase("Solve the alphametics puzzle > puzzle with ten letters", () => {
  const puzzle = 'AND + A + STRONG + OFFENSE + AS + A + GOOD == DEFENSE'
  const expected: Assignment = {
    A: 5,
    D: 3,
    E: 4,
    F: 7,
    G: 8,
    N: 0,
    O: 2,
    R: 1,
    S: 6,
    T: 9,
  }
  equalAssignment(solve(puzzle), expected)
})

console.log(`${passed} passed, ${failed} failed`)
