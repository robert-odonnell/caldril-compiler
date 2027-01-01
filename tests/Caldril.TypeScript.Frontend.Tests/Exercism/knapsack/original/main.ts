import { maximumValue } from './knapsack.ts'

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

runCase("Check if max carriable value is returned > No items", () => {
  const input: Parameters<typeof maximumValue>[0] = {
    maximumWeight: 100,
    items: [],
  }
  const expected = 0
  equalNumber(maximumValue(input), expected)
})

runCase("Check if max carriable value is returned > One item, but too heavy", () => {
  const input: Parameters<typeof maximumValue>[0] = {
    maximumWeight: 10,
    items: [{ weight: 100, value: 1 }],
  }
  const expected = 0
  equalNumber(maximumValue(input), expected)
})

runCase("Check if max carriable value is returned > Five items. Can't be greedy by weight", () => {
  const input: Parameters<typeof maximumValue>[0] = {
    maximumWeight: 10,
    items: [
      { weight: 2, value: 5 },
      { weight: 2, value: 5 },
      { weight: 2, value: 5 },
      { weight: 2, value: 5 },
      { weight: 10, value: 21 },
    ],
  }
  const expected = 21
  equalNumber(maximumValue(input), expected)
})

runCase("Check if max carriable value is returned > Five items. Can't be greedy by value", () => {
  const input: Parameters<typeof maximumValue>[0] = {
    maximumWeight: 10,
    items: [
      { weight: 2, value: 20 },
      { weight: 2, value: 20 },
      { weight: 2, value: 20 },
      { weight: 2, value: 20 },
      { weight: 10, value: 50 },
    ],
  }
  const expected = 80
  equalNumber(maximumValue(input), expected)
})

runCase("Check if max carriable value is returned > Example knapsack", () => {
  const input: Parameters<typeof maximumValue>[0] = {
    maximumWeight: 10,
    items: [
      { weight: 5, value: 10 },
      { weight: 4, value: 40 },
      { weight: 6, value: 30 },
      { weight: 4, value: 50 },
    ],
  }
  const expected = 90
  equalNumber(maximumValue(input), expected)
})

runCase("Check if max carriable value is returned > 8 items", () => {
  const input: Parameters<typeof maximumValue>[0] = {
    maximumWeight: 104,
    items: [
      { weight: 25, value: 350 },
      { weight: 35, value: 400 },
      { weight: 45, value: 450 },
      { weight: 5, value: 20 },
      { weight: 25, value: 70 },
      { weight: 3, value: 8 },
      { weight: 2, value: 5 },
      { weight: 2, value: 5 },
    ],
  }
  const expected = 900
  equalNumber(maximumValue(input), expected)
})

runCase("Check if max carriable value is returned > 15 items", () => {
  const input: Parameters<typeof maximumValue>[0] = {
    maximumWeight: 750,
    items: [
      { weight: 70, value: 135 },
      { weight: 73, value: 139 },
      { weight: 77, value: 149 },
      { weight: 80, value: 150 },
      { weight: 82, value: 156 },
      { weight: 87, value: 163 },
      { weight: 90, value: 173 },
      { weight: 94, value: 184 },
      { weight: 98, value: 192 },
      { weight: 106, value: 201 },
      { weight: 110, value: 210 },
      { weight: 113, value: 214 },
      { weight: 115, value: 221 },
      { weight: 118, value: 229 },
      { weight: 120, value: 240 },
    ],
  }
  const expected = 1458
  equalNumber(maximumValue(input), expected)
})

console.log(`${passed} passed, ${failed} failed`)
