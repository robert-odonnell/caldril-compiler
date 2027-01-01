import { Category, score } from './yacht.ts'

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

runCase("Yacht > Yacht", () => {
  equalNumber(score([5, 5, 5, 5, 5], Category.YACHT), 50)
})

runCase("Yacht > Not Yacht", () => {
  equalNumber(score([1, 3, 3, 2, 5], Category.YACHT), 0)
})

runCase("Yacht > Ones", () => {
  equalNumber(score([1, 1, 1, 3, 5], Category.ONES), 3)
})

runCase("Yacht > Ones, out of order", () => {
  equalNumber(score([3, 1, 1, 5, 1], Category.ONES), 3)
})

runCase("Yacht > No ones", () => {
  equalNumber(score([4, 3, 6, 5, 5], Category.ONES), 0)
})

runCase("Yacht > Twos", () => {
  equalNumber(score([2, 3, 4, 5, 6], Category.TWOS), 2)
})

runCase("Yacht > Fours", () => {
  equalNumber(score([1, 4, 1, 4, 1], Category.FOURS), 8)
})

runCase("Yacht > Yacht counted as threes", () => {
  equalNumber(score([3, 3, 3, 3, 3], Category.THREES), 15)
})

runCase("Yacht > Yacht of 3s counted as fives", () => {
  equalNumber(score([3, 3, 3, 3, 3], Category.FIVES), 0)
})

runCase("Yacht > Fives", () => {
  equalNumber(score([1, 5, 3, 5, 3], Category.FIVES), 10)
})

runCase("Yacht > Sixes", () => {
  equalNumber(score([2, 3, 4, 5, 6], Category.SIXES), 6)
})

runCase("Yacht > Full house two small, three big", () => {
  equalNumber(score([2, 2, 4, 4, 4], Category.FULL_HOUSE), 16)
})

runCase("Yacht > Full house three small, two big", () => {
  equalNumber(score([5, 3, 3, 5, 3], Category.FULL_HOUSE), 19)
})

runCase("Yacht > Two pair is not a full house", () => {
  equalNumber(score([2, 2, 4, 4, 5], Category.FULL_HOUSE), 0)
})

runCase("Yacht > Four of a kind is not a full house", () => {
  equalNumber(score([1, 4, 4, 4, 4], Category.FULL_HOUSE), 0)
})

runCase("Yacht > Yacht is not a full house", () => {
  equalNumber(score([2, 2, 2, 2, 2], Category.FULL_HOUSE), 0)
})

runCase("Yacht > Four of a Kind", () => {
  equalNumber(score([6, 6, 4, 6, 6], Category.FOUR_OF_A_KIND), 24)
})

runCase("Yacht > Yacht can be scored as Four of a Kind", () => {
  equalNumber(score([3, 3, 3, 3, 3], Category.FOUR_OF_A_KIND), 12)
})

runCase("Yacht > Full house is not Four of a Kind", () => {
  equalNumber(score([3, 3, 3, 5, 5], Category.FOUR_OF_A_KIND), 0)
})

runCase("Yacht > Little Straight", () => {
  equalNumber(score([3, 5, 4, 1, 2], Category.LITTLE_STRAIGHT), 30)
})

runCase("Yacht > Little Straight as Big Straight", () => {
  equalNumber(score([1, 2, 3, 4, 5], Category.BIG_STRAIGHT), 0)
})

runCase("Yacht > Four in order but not a little straight", () => {
  equalNumber(score([1, 1, 2, 3, 4], Category.LITTLE_STRAIGHT), 0)
})

runCase("Yacht > No pairs but not a little straight", () => {
  equalNumber(score([1, 2, 3, 4, 6], Category.LITTLE_STRAIGHT), 0)
})

runCase("Yacht > Minimum is 1, maximum is 5, but not a little straight", () => {
  equalNumber(score([1, 1, 3, 4, 5], Category.LITTLE_STRAIGHT), 0)
})

runCase("Yacht > Big Straight", () => {
  equalNumber(score([4, 6, 2, 5, 3], Category.BIG_STRAIGHT), 30)
})

runCase("Yacht > Big Straight as little straight", () => {
  equalNumber(score([6, 5, 4, 3, 2], Category.LITTLE_STRAIGHT), 0)
})

runCase("Yacht > No pairs but not a big straight", () => {
  equalNumber(score([6, 5, 4, 3, 1], Category.BIG_STRAIGHT), 0)
})

runCase("Yacht > Choice", () => {
  equalNumber(score([3, 3, 5, 6, 6], Category.CHOICE), 23)
})

runCase("Yacht > Yacht as choice", () => {
  equalNumber(score([2, 2, 2, 2, 2], Category.CHOICE), 10)
})

console.log(`${passed} passed, ${failed} failed`)
