import { recite } from './bottle-song.ts'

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

function equalStrings(actual: readonly string[], expected: readonly string[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} strings, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    const value = actual.at(i)
    if (value !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${value}`)
  }
}

runCase("Bottle Song > verse > single verse > first generic verse", () => {
  const expected = [
    `Ten green bottles hanging on the wall,`,
    `Ten green bottles hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be nine green bottles hanging on the wall.`,
  ]
  equalStrings(recite(10, 1), expected)
})

runCase("Bottle Song > verse > single verse > last generic verse", () => {
  const expected = [
    `Three green bottles hanging on the wall,`,
    `Three green bottles hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be two green bottles hanging on the wall.`,
  ]
  equalStrings(recite(3, 1), expected)
})

runCase("Bottle Song > verse > single verse > verse with 2 bottles", () => {
  const expected = [
    `Two green bottles hanging on the wall,`,
    `Two green bottles hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be one green bottle hanging on the wall.`,
  ]
  equalStrings(recite(2, 1), expected)
})

runCase("Bottle Song > verse > single verse > verse with 1 bottle", () => {
  const expected = [
    `One green bottle hanging on the wall,`,
    `One green bottle hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be no green bottles hanging on the wall.`,
  ]
  equalStrings(recite(1, 1), expected)
})

runCase("Bottle Song > lyrics > multiple verses > first two verses", () => {
  const expected = [
    `Ten green bottles hanging on the wall,`,
    `Ten green bottles hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be nine green bottles hanging on the wall.`,
    ``,
    `Nine green bottles hanging on the wall,`,
    `Nine green bottles hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be eight green bottles hanging on the wall.`,
  ]
  equalStrings(recite(10, 2), expected)
})

runCase("Bottle Song > lyrics > multiple verses > last three verses", () => {
  const expected = [
    `Three green bottles hanging on the wall,`,
    `Three green bottles hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be two green bottles hanging on the wall.`,
    ``,
    `Two green bottles hanging on the wall,`,
    `Two green bottles hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be one green bottle hanging on the wall.`,
    ``,
    `One green bottle hanging on the wall,`,
    `One green bottle hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be no green bottles hanging on the wall.`,
  ]
  equalStrings(recite(3, 3), expected)
})

runCase("Bottle Song > lyrics > multiple verses > all verses", () => {
  const expected = [
    `Ten green bottles hanging on the wall,`,
    `Ten green bottles hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be nine green bottles hanging on the wall.`,
    ``,
    `Nine green bottles hanging on the wall,`,
    `Nine green bottles hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be eight green bottles hanging on the wall.`,
    ``,
    `Eight green bottles hanging on the wall,`,
    `Eight green bottles hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be seven green bottles hanging on the wall.`,
    ``,
    `Seven green bottles hanging on the wall,`,
    `Seven green bottles hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be six green bottles hanging on the wall.`,
    ``,
    `Six green bottles hanging on the wall,`,
    `Six green bottles hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be five green bottles hanging on the wall.`,
    ``,
    `Five green bottles hanging on the wall,`,
    `Five green bottles hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be four green bottles hanging on the wall.`,
    ``,
    `Four green bottles hanging on the wall,`,
    `Four green bottles hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be three green bottles hanging on the wall.`,
    ``,
    `Three green bottles hanging on the wall,`,
    `Three green bottles hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be two green bottles hanging on the wall.`,
    ``,
    `Two green bottles hanging on the wall,`,
    `Two green bottles hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be one green bottle hanging on the wall.`,
    ``,
    `One green bottle hanging on the wall,`,
    `One green bottle hanging on the wall,`,
    `And if one green bottle should accidentally fall,`,
    `There'll be no green bottles hanging on the wall.`,
  ]
  equalStrings(recite(10, 10), expected)
})

console.log(`${passed} passed, ${failed} failed`)
