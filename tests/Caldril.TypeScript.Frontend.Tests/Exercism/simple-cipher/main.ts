import { SimpleCipher } from './simple-cipher.ts'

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

function check(condition: boolean, detail: string): void {
  if (!condition) throw new Error(detail)
}

function equalString(actual: string | undefined, expected: string | undefined): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

runCase("Random key generation > generates keys at random", () => {
  // Strictly speaking, this is difficult to test with 100% certainty.
  // But, if you have a generator that generates 100-character-long
  // strings of lowercase letters at random, the odds of two consecutively
  // generated keys being identical are astronomically low.
  check(new SimpleCipher().key !== new SimpleCipher().key, "expected different strings for new SimpleCipher().key and new SimpleCipher().key")
})

{
  const simpleCipher = new SimpleCipher()

  runCase("Random key cipher > has a key made of letters", () => {
    check(/^[a-z]+$/.test(simpleCipher.key), "expected simpleCipher.key to match /^[a-z]+$/")
  })

  runCase("Random key cipher > has a key that is at least 100 characters long", () => {
    check(simpleCipher.key.length >= 100, "expected simpleCipher.key.length >= 100")
  })

  runCase("Random key cipher > can encode", () => {
    equalString(simpleCipher.encode('aaaaaaaaaa'), simpleCipher.key.substring(0, 10))
  })

  runCase("Random key cipher > can decode", () => {
    equalString(simpleCipher.decode(simpleCipher.key.substring(0, 10)), 'aaaaaaaaaa')
  })

  runCase("Random key cipher > is reversible", () => {
    const plaintext = 'abcdefghij'
    equalString(simpleCipher.decode(simpleCipher.encode(plaintext)), plaintext)
  })
}

{
  const key = 'abcdefghij'

  const simpleCipher = new SimpleCipher(key)

  runCase("Substitution cipher > keeps the submitted key", () => {
    equalString(simpleCipher.key, key)
  })

  runCase("Substitution cipher > can encode", () => {
    equalString(simpleCipher.encode('aaaaaaaaaa'), 'abcdefghij')
  })

  runCase("Substitution cipher > can decode", () => {
    equalString(simpleCipher.decode('abcdefghij'), 'aaaaaaaaaa')
  })

  runCase("Substitution cipher > is reversible", () => {
    equalString(simpleCipher.decode(simpleCipher.encode('abcdefghij')), 'abcdefghij')
  })

  runCase("Substitution cipher > : double shift encode", () => {
    equalString(new SimpleCipher('iamapandabear').encode('iamapandabear'), 'qayaeaagaciai')
  })

  runCase("Substitution cipher > can wrap on encode", () => {
    equalString(simpleCipher.encode('zzzzzzzzzz'), 'zabcdefghi')
  })

  runCase("Substitution cipher > can wrap on decode", () => {
    equalString(simpleCipher.decode('zabcdefghi'), 'zzzzzzzzzz')
  })

  runCase("Substitution cipher > can encode messages longer than the key\"", () => {
    equalString(new SimpleCipher('abc').encode('iamapandabear'), 'iboaqcnecbfcr')
  })

  runCase("Substitution cipher > can decode messages longer than the key", () => {
    equalString(new SimpleCipher('abc').decode('iboaqcnecbfcr'), 'iamapandabear')
  })
}

console.log(`${passed} passed, ${failed} failed`)
