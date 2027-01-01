import { convert } from './raindrops.ts'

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

runCase("Raindrops > converts 1", () => {
  equalString(convert(1), '1')
})

runCase("Raindrops > converts 3", () => {
  equalString(convert(3), 'Pling')
})

runCase("Raindrops > converts 5", () => {
  equalString(convert(5), 'Plang')
})

runCase("Raindrops > converts 7", () => {
  equalString(convert(7), 'Plong')
})

runCase("Raindrops > converts 6", () => {
  equalString(convert(6), 'Pling')
})

runCase("Raindrops > converts 9", () => {
  equalString(convert(9), 'Pling')
})

runCase("Raindrops > converts 10", () => {
  equalString(convert(10), 'Plang')
})

runCase("Raindrops > converts 14", () => {
  equalString(convert(14), 'Plong')
})

runCase("Raindrops > converts 15", () => {
  equalString(convert(15), 'PlingPlang')
})

runCase("Raindrops > converts 21", () => {
  equalString(convert(21), 'PlingPlong')
})

runCase("Raindrops > converts 25", () => {
  equalString(convert(25), 'Plang')
})

runCase("Raindrops > converts 35", () => {
  equalString(convert(35), 'PlangPlong')
})

runCase("Raindrops > converts 49", () => {
  equalString(convert(49), 'Plong')
})

runCase("Raindrops > converts 52", () => {
  equalString(convert(52), '52')
})

runCase("Raindrops > converts 105", () => {
  equalString(convert(105), 'PlingPlangPlong')
})

runCase("Raindrops > converts 12121", () => {
  equalString(convert(12121), '12121')
})

console.log(`${passed} passed, ${failed} failed`)
