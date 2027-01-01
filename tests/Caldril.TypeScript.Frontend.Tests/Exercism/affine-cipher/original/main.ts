import { encode, decode } from './affine-cipher.ts'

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

function throwsMessage(action: () => void, expected: string, exact: boolean): void {
  try {
    action()
  } catch (error) {
    if (error instanceof Error) {
      const matches = exact ? error.message === expected : error.message.includes(expected)
      if (matches) return
      throw new Error(`expected error message ${expected}, got ${error.message}`)
    }
    throw new Error(`expected Error with message ${expected}, got a different exception`)
  }
  throw new Error(`expected Error with message ${expected}, but nothing was thrown`)
}

runCase("Affine Cipher > encode > encode yes", () => {
  const key = { a: 5, b: 7 }
  equalString(encode('yes', key), 'xbt')
})

runCase("Affine Cipher > encode > encode no", () => {
  const key = { a: 15, b: 18 }
  equalString(encode('no', key), 'fu')
})

runCase("Affine Cipher > encode > encode OMG", () => {
  const key = { a: 21, b: 3 }
  equalString(encode('OMG', key), 'lvz')
})

runCase("Affine Cipher > encode > encode O M G", () => {
  const key = { a: 25, b: 47 }
  equalString(encode('O M G', key), 'hjp')
})

runCase("Affine Cipher > encode > encode mindblowingly", () => {
  const key = { a: 11, b: 15 }
  equalString(encode('mindblowingly', key), 'rzcwa gnxzc dgt')
})

runCase("Affine Cipher > encode > encode numbers", () => {
  const key = { a: 3, b: 4 }
  equalString(encode('Testing,1 2 3, testing.', key), 'jqgjc rw123 jqgjc rw')
})

runCase("Affine Cipher > encode > encode deep thought", () => {
  const key = { a: 5, b: 17 }
  equalString(encode('Truth is fiction.', key), 'iynia fdqfb ifje')
})

runCase("Affine Cipher > encode > encode all the letters", () => {
  const key = { a: 17, b: 33 }
  const phrase = 'The quick brown fox jumps over the lazy dog.'
  const expected = 'swxtj npvyk lruol iejdc blaxk swxmh qzglf'
  equalString(encode(phrase, key), expected)
})

runCase("Affine Cipher > encode > encode with a not coprime to m", () => {
  const key = { a: 6, b: 17 }
  throwsMessage(() => { encode('This is a test.', key) }, 'a and m must be coprime.', false)
})

runCase("Affine Cipher > decode > decode exercism", () => {
  const key = { a: 3, b: 7 }
  equalString(decode('tytgn fjr', key), 'exercism')
})

runCase("Affine Cipher > decode > decode a sentence", () => {
  const key = { a: 19, b: 16 }
  const phrase = 'qdwju nqcro muwhn odqun oppmd aunwd o'
  const expected = 'anobstacleisoftenasteppingstone'
  equalString(decode(phrase, key), expected)
})

runCase("Affine Cipher > decode > decode numbers", () => {
  const key = { a: 25, b: 7 }
  equalString(decode('odpoz ub123 odpoz ub', key), 'testing123testing')
})

runCase("Affine Cipher > decode > decode all the letters", () => {
  const key = { a: 17, b: 33 }
  const phrase = 'swxtj npvyk lruol iejdc blaxk swxmh qzglf'
  const expected = 'thequickbrownfoxjumpsoverthelazydog'
  equalString(decode(phrase, key), expected)
})

runCase("Affine Cipher > decode > decode with no spaces in input", () => {
  const key = { a: 17, b: 33 }
  const phrase = 'swxtjnpvyklruoliejdcblaxkswxmhqzglf'
  const expected = 'thequickbrownfoxjumpsoverthelazydog'
  equalString(decode(phrase, key), expected)
})

runCase("Affine Cipher > decode > decode with too many spaces", () => {
  const key = { a: 15, b: 16 }
  equalString(decode('vszzm    cly   yd cg    qdp', key), 'jollygreengiant')
})

runCase("Affine Cipher > decode > decode with a not coprime to m", () => {
  const key = { a: 13, b: 5 }
  throwsMessage(() => { decode('Test', key) }, 'a and m must be coprime.', false)
})

console.log(`${passed} passed, ${failed} failed`)
