import { count } from './rectangles.ts'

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

function equalNumber(actual: number | null | undefined, expected: number | null | undefined): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

runCase("Rectangles > no rows", () => {
  const expected = 0
  const actual = count([])
  equalNumber(actual, expected)
})

runCase("Rectangles > no columns", () => {
  const expected = 0
  const actual = count([''])
  equalNumber(actual, expected)
})

runCase("Rectangles > no rectangles", () => {
  const expected = 0
  const actual = count([' '])
  equalNumber(actual, expected)
})

runCase("Rectangles > one rectangle", () => {
  const expected = 1
  const actual = count(['+-+', '| |', '+-+'])
  equalNumber(actual, expected)
})

runCase("Rectangles > two rectangles without shared parts", () => {
  const expected = 2
  const actual = count(['  +-+', '  | |', '+-+-+', '| |  ', '+-+  '])
  equalNumber(actual, expected)
})

runCase("Rectangles > five rectangles with shared parts", () => {
  const expected = 5
  const actual = count(['  +-+', '  | |', '+-+-+', '| | |', '+-+-+'])
  equalNumber(actual, expected)
})

runCase("Rectangles > rectangle of height 1 is counted", () => {
  const expected = 1
  const actual = count(['+--+', '+--+'])
  equalNumber(actual, expected)
})

runCase("Rectangles > rectangle of width 1 is counted", () => {
  const expected = 1
  const actual = count(['++', '||', '++'])
  equalNumber(actual, expected)
})

runCase("Rectangles > 1x1 square is counted", () => {
  const expected = 1
  const actual = count(['++', '++'])
  equalNumber(actual, expected)
})

runCase("Rectangles > only complete rectangles are counted", () => {
  const expected = 1
  const actual = count(['  +-+', '    |', '+-+-+', '| | -', '+-+-+'])
  equalNumber(actual, expected)
})

runCase("Rectangles > rectangles can be of different sizes", () => {
  const expected = 3
  const actual = count([
    '+------+----+',
    '|      |    |',
    '+---+--+    |',
    '|   |       |',
    '+---+-------+',
  ])
  equalNumber(actual, expected)
})

runCase("Rectangles > corner is required for a rectangle to be complete", () => {
  const expected = 2
  const actual = count([
    '+------+----+',
    '|      |    |',
    '+------+    |',
    '|   |       |',
    '+---+-------+',
  ])
  equalNumber(actual, expected)
})

runCase("Rectangles > large input with many rectangles", () => {
  const expected = 60
  const actual = count([
    '+---+--+----+',
    '|   +--+----+',
    '+---+--+    |',
    '|   +--+----+',
    '+---+--+--+-+',
    '+---+--+--+-+',
    '+------+  | |',
    '          +-+',
  ])
  equalNumber(actual, expected)
})

runCase("Rectangles > rectangles must have four sides", () => {
  const expected = 5
  const actual = count([
    '+-+ +-+',
    '| | | |',
    '+-+-+-+',
    '  | |  ',
    '+-+-+-+',
    '| | | |',
    '+-+ +-+',
  ])
  equalNumber(actual, expected)
})

console.log(`${passed} passed, ${failed} failed`)
