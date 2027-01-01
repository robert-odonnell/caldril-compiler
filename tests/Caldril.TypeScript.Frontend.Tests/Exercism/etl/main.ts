import { transform } from './etl.ts'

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

type Scores = { [letter: string]: number }
function equalScores(actual: Scores, expected: Scores): void {
  if (Object.keys(actual).length !== Object.keys(expected).length) throw new Error('score key count differs')
  for (const letter of Object.keys(expected)) {
    if (actual[letter] !== expected[letter]) {
      throw new Error(`for ${letter}, expected ${expected[letter]}, got ${actual[letter] ?? 'missing'}`)
    }
  }
}

runCase("Transform > transforms one value", () => {
  const old: { [key: string]: string[] } = { '1': ['A'] }
  const expected: { [key: string]: number } = { a: 1 }

  equalScores(transform(old), expected)
})

runCase("Transform > transforms more values", () => {
  const old: { [key: string]: string[] } = { '1': ['A', 'E', 'I', 'O', 'U'] }
  const expected: Scores = { a: 1, e: 1, i: 1, o: 1, u: 1 }

  equalScores(transform(old), expected)
})

runCase("Transform > transforms more keys", () => {
  const old: { [key: string]: string[] } = { '1': ['A', 'E'], '2': ['D', 'G'] }
  const expected: Scores = { a: 1, e: 1, d: 2, g: 2 }

  equalScores(transform(old), expected)
})

runCase("Transform > transforms a full dataset", () => {
  const old: { [key: string]: string[] } = {
    '1': ['A', 'E', 'I', 'O', 'U', 'L', 'N', 'R', 'S', 'T'],
    '2': ['D', 'G'],
    '3': ['B', 'C', 'M', 'P'],
    '4': ['F', 'H', 'V', 'W', 'Y'],
    '5': ['K'],
    '8': ['J', 'X'],
    '10': ['Q', 'Z'],
  }
  const expected: Scores = {
    a: 1,
    b: 3,
    c: 3,
    d: 2,
    e: 1,
    f: 4,
    g: 2,
    h: 4,
    i: 1,
    j: 8,
    k: 5,
    l: 1,
    m: 3,
    n: 1,
    o: 1,
    p: 3,
    q: 10,
    r: 1,
    s: 1,
    t: 1,
    u: 1,
    v: 4,
    w: 4,
    x: 8,
    y: 4,
    z: 10,
  }

  equalScores(transform(old), expected)
})

console.log(`${passed} passed, ${failed} failed`)
