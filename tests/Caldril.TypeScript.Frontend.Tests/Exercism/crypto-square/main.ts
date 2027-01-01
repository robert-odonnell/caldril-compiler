import { Crypto } from './crypto-square.ts'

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

runCase("Crypto > empty plaintext results in an empty ciphertext", () => {
  const crypto = new Crypto('')
  equalString(crypto.ciphertext, '')
})

runCase("Crypto > normalization results in empty plaintext", () => {
  const crypto = new Crypto('... --- ...')
  equalString(crypto.ciphertext, '')
})

runCase("Crypto > Lowercase", () => {
  const crypto = new Crypto('A')
  equalString(crypto.ciphertext, 'a')
})

runCase("Crypto > Remove spaces", () => {
  const crypto = new Crypto('  b ')
  equalString(crypto.ciphertext, 'b')
})

runCase("Crypto > Remove punctuation", () => {
  const crypto = new Crypto('@1,%!')
  equalString(crypto.ciphertext, '1')
})

runCase("Crypto > 9 character plaintext results in 3 chunks of 3 characters", () => {
  const crypto = new Crypto('This is fun!')
  equalString(crypto.ciphertext, 'tsf hiu isn')
})

runCase("Crypto > 8 character plaintext results in 3 chunks, the last one with a trailing space", () => {
  const crypto = new Crypto('Chill out.')
  equalString(crypto.ciphertext, 'clu hlt io ')
})

runCase("Crypto > 54 character plaintext results in 8 chunks, the last two with trailing spaces", () => {
  const crypto = new Crypto(
    'If man was meant to stay on the ground, god would have given us roots.'
  )
  equalString(crypto.ciphertext, 'imtgdvs fearwer mayoogo anouuio ntnnlvt wttddes aohghn  sseoau ')
})

console.log(`${passed} passed, ${failed} failed`)
