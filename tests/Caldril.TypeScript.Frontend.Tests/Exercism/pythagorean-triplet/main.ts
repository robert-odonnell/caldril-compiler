import { triplets } from './pythagorean-triplet.ts'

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

function tripletsWithSum(sum: number, minFactor?: number, maxFactor?: number): number[][] {
  const rows: number[][] = []
  for (const triplet of triplets({ sum, minFactor, maxFactor })) {
    const pair = triplet.toArray()
    const row: number[] = [pair[0], pair[1], pair[2]]
    rows.push(row.sort((a, b) => a - b))
  }
  return rows
}

runCase("Triplet > triplets whose sum is 12", () => {
  equalNumberRows(tripletsWithSum(12), [[3, 4, 5]])
})

runCase("Triplet > triplets whose sum is 108", () => {
  equalNumberRows(tripletsWithSum(108), [[27, 36, 45]])
})

runCase("Triplet > triplets whose sum is 1000", () => {
  equalNumberRows(tripletsWithSum(1000), [[200, 375, 425]])
})

runCase("Triplet > no matching triplets for 1001", () => {
  equalNumberRows(tripletsWithSum(1001), [])
})

runCase("Triplet > returns all matching triplets", () => {
  equalNumberRows(tripletsWithSum(90), [
    [9, 40, 41],
    [15, 36, 39],
  ])
})

runCase("Triplet > several matching triplets", () => {
  equalNumberRows(tripletsWithSum(840), [
    [40, 399, 401],
    [56, 390, 394],
    [105, 360, 375],
    [120, 350, 370],
    [140, 336, 364],
    [168, 315, 357],
    [210, 280, 350],
    [240, 252, 348],
  ])
})

runCase("Triplet > returns triplets with no factor smaller than minimum factor", () => {
  equalNumberRows(tripletsWithSum(90, 10), [[15, 36, 39]])
})

runCase("Triplet > returns triplets with no factor larger than maximum factor", () => {
  equalNumberRows(tripletsWithSum(840, undefined, 349), [[240, 252, 348]])
})

runCase("Triplet > returns triplets with factors in range", () => {
  equalNumberRows(tripletsWithSum(840, 150, 352), [
    [210, 280, 350],
    [240, 252, 348],
  ])
})

runCase("Triplet > triplets for large number", () => {
  equalNumberRows(tripletsWithSum(30000), [
    [1200, 14375, 14425],
    [1875, 14000, 14125],
    [5000, 12000, 13000],
    [6000, 11250, 12750],
    [7500, 10000, 12500],
  ])
})

console.log(`${passed} passed, ${failed} failed`)
