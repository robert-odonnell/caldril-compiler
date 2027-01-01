import { square, total } from './grains.ts'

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

function equalBigInt(actual: bigint, expected: bigint): void {
  if (actual !== expected) throw new Error('expected ' + String(expected) + ', got ' + String(actual))
}

function throwing(action: () => void): void {
  try {
    action()
  } catch {
    return
  }
  throw new Error('expected an exception')
}

runCase("returns the number of grains on the square > 1", () => {
  const expected = 1n
  equalBigInt(square(1), expected)
})

runCase("returns the number of grains on the square > 2", () => {
  const expected = 2n
  equalBigInt(square(2), expected)
})

runCase("returns the number of grains on the square > 3", () => {
  const expected = 4n
  equalBigInt(square(3), expected)
})

runCase("returns the number of grains on the square > 4", () => {
  const expected = 8n
  equalBigInt(square(4), expected)
})

runCase("returns the number of grains on the square > 16", () => {
  const expected = 32768n
  equalBigInt(square(16), expected)
})

runCase("returns the number of grains on the square > 32", () => {
  const expected = 2147483648n
  equalBigInt(square(32), expected)
})

runCase("returns the number of grains on the square > 64", () => {
  const expected = 9223372036854775808n
  equalBigInt(square(64), expected)
})

runCase("returns the number of grains on the square > square 0 raises an exception", () => {
  throwing(() => { square(0) })
})

runCase("returns the number of grains on the square > negative square raises an exception", () => {
  throwing(() => { square(-1) })
})

runCase("returns the number of grains on the square > square greater than 64 raises an exception", () => {
  throwing(() => { square(65) })
})

runCase("returns the total number of grains on the board > total", () => {
  const expected = 18446744073709551615n
  equalBigInt(total(), expected)
})

console.log(`${passed} passed, ${failed} failed`)
