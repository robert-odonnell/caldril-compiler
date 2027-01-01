import { rotate } from './rotational-cipher.ts'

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

runCase("RotationalCipher > rotate a by 1", () => {
  const result = rotate('a', 1)
  equalString(result, 'b')
})

runCase("RotationalCipher > rotate a by 26, same output as input", () => {
  const result = rotate('a', 26)
  equalString(result, 'a')
})

runCase("RotationalCipher > rotate a by 0, same output as input", () => {
  const result = rotate('a', 0)
  equalString(result, 'a')
})

runCase("RotationalCipher > rotate m by 13", () => {
  const result = rotate('m', 13)
  equalString(result, 'z')
})

runCase("RotationalCipher > rotate n by 13 with wrap around alphabet", () => {
  const result = rotate('n', 13)
  equalString(result, 'a')
})

runCase("RotationalCipher > rotate capital letters", () => {
  const result = rotate('OMG', 5)
  equalString(result, 'TRL')
})

runCase("RotationalCipher > rotate spaces", () => {
  const result = rotate('O M G', 5)
  equalString(result, 'T R L')
})

runCase("RotationalCipher > rotate numbers", () => {
  const result = rotate('Testing 1 2 3 testing', 4)
  equalString(result, 'Xiwxmrk 1 2 3 xiwxmrk')
})

runCase("RotationalCipher > rotate punctuation", () => {
  const result = rotate("Let's eat, Grandma!", 21)
  equalString(result, "Gzo'n zvo, Bmviyhv!")
})

runCase("RotationalCipher > rotate all letters", () => {
  const result = rotate('The quick brown fox jumps over the lazy dog.', 13)
  equalString(result, 'Gur dhvpx oebja sbk whzcf bire gur ynml qbt.')
})

console.log(`${passed} passed, ${failed} failed`)
