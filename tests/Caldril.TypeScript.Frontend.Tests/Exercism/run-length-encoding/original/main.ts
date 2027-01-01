import { encode, decode } from './run-length-encoding.ts'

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

runCase("run-length encode a string > empty string", () => {
  const expected = ''
  equalString(encode(''), expected)
})

runCase("run-length encode a string > single characters only are encoded without count", () => {
  const expected = 'XYZ'
  equalString(encode('XYZ'), expected)
})

runCase("run-length encode a string > string with no single characters", () => {
  const expected = '2A3B4C'
  equalString(encode('AABBBCCCC'), expected)
})

runCase("run-length encode a string > single characters mixed with repeated characters", () => {
  const expected = '12WB12W3B24WB'
  equalString(encode('WWWWWWWWWWWWBWWWWWWWWWWWWBBBWWWWWWWWWWWWWWWWWWWWWWWWB'), expected)
})

runCase("run-length encode a string > multiple whitespace mixed in string", () => {
  const expected = '2 hs2q q2w2 '
  equalString(encode('  hsqq qww  '), expected)
})

runCase("run-length encode a string > lowercase characters", () => {
  const expected = '2a3b4c'
  equalString(encode('aabbbcccc'), expected)
})

runCase("run-length decode a string > empty string", () => {
  const expected = ''
  equalString(decode(''), expected)
})

runCase("run-length decode a string > single characters only", () => {
  const expected = 'XYZ'
  equalString(decode('XYZ'), expected)
})

runCase("run-length decode a string > string with no single characters", () => {
  const expected = 'AABBBCCCC'
  equalString(decode('2A3B4C'), expected)
})

runCase("run-length decode a string > single characters with repeated characters", () => {
  const expected = 'WWWWWWWWWWWWBWWWWWWWWWWWWBBBWWWWWWWWWWWWWWWWWWWWWWWWB'
  equalString(decode('12WB12W3B24WB'), expected)
})

runCase("run-length decode a string > multiple whitespace mixed in string", () => {
  const expected = '  hsqq qww  '
  equalString(decode('2 hs2q q2w2 '), expected)
})

runCase("run-length decode a string > lower case string", () => {
  const expected = 'aabbbcccc'
  equalString(decode('2a3b4c'), expected)
})

runCase("encode and then decode > encode followed by decode gives original string", () => {
  equalString(decode(encode('zzz ZZ  zZ')), 'zzz ZZ  zZ')
})

console.log(`${passed} passed, ${failed} failed`)
