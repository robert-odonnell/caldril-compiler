import { commands } from './secret-handshake.ts'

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

runCase("Secret Handshake > Create A Handshake For A Number > wink for 1", () => {
  equalStrings(commands(1), ['wink'])
})

runCase("Secret Handshake > Create A Handshake For A Number > double blink for 10", () => {
  equalStrings(commands(2), ['double blink'])
})

runCase("Secret Handshake > Create A Handshake For A Number > close your eyes for 100", () => {
  equalStrings(commands(4), ['close your eyes'])
})

runCase("Secret Handshake > Create A Handshake For A Number > jump for 1000", () => {
  equalStrings(commands(8), ['jump'])
})

runCase("Secret Handshake > Create A Handshake For A Number > combine two actions", () => {
  equalStrings(commands(3), ['wink', 'double blink'])
})

runCase("Secret Handshake > Create A Handshake For A Number > reverse two actions", () => {
  equalStrings(commands(19), ['double blink', 'wink'])
})

runCase("Secret Handshake > Create A Handshake For A Number > reversing one action gives the same action", () => {
  equalStrings(commands(24), ['jump'])
})

runCase("Secret Handshake > Create A Handshake For A Number > reversing no actions still gives no actions", () => {
  equalStrings(commands(16), [])
})

runCase("Secret Handshake > Create A Handshake For A Number > all possible actions", () => {
  equalStrings(commands(15), [
    'wink',
    'double blink',
    'close your eyes',
    'jump',
  ])
})

runCase("Secret Handshake > Create A Handshake For A Number > reverse all possible actions", () => {
  equalStrings(commands(31), [
    'jump',
    'close your eyes',
    'double blink',
    'wink',
  ])
})

runCase("Secret Handshake > Create A Handshake For A Number > do nothing for zero", () => {
  equalStrings(commands(0), [])
})

console.log(`${passed} passed, ${failed} failed`)
