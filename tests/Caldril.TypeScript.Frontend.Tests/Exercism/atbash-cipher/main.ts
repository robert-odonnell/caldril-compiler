import { encode, decode } from './atbash-cipher.ts'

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

runCase("AtbashCipher > encoding > encode yes", () => {
  const cipherText = encode('yes')
  equalString(cipherText, 'bvh')
})

runCase("AtbashCipher > encoding > encode no", () => {
  const cipherText = encode('no')
  equalString(cipherText, 'ml')
})

runCase("AtbashCipher > encoding > encode OMG", () => {
  const cipherText = encode('OMG')
  equalString(cipherText, 'lnt')
})

runCase("AtbashCipher > encoding > encode spaces", () => {
  const cipherText = encode('O M G')
  equalString(cipherText, 'lnt')
})

runCase("AtbashCipher > encoding > encode mindblowingly", () => {
  const cipherText = encode('mindblowingly')
  equalString(cipherText, 'nrmwy oldrm tob')
})

runCase("AtbashCipher > encoding > encode numbers", () => {
  const cipherText = encode('Testing,1 2 3, testing.')
  equalString(cipherText, 'gvhgr mt123 gvhgr mt')
})

runCase("AtbashCipher > encoding > encode deep thought", () => {
  const cipherText = encode('Truth is fiction.')
  equalString(cipherText, 'gifgs rhurx grlm')
})

runCase("AtbashCipher > encoding > encode all the letters", () => {
  const cipherText = encode('thequickbrownfoxjumpsoverthelazydog')
  equalString(cipherText, 'gsvjf rxpyi ldmul cqfnk hlevi gsvoz abwlt')
})

runCase("AtbashCipher > decode > decode exercism", () => {
  const plainText = decode('vcvix rhn')
  equalString(plainText, 'exercism')
})

runCase("AtbashCipher > decode > decode a sentence", () => {
  const cipherText = decode('zmlyh gzxov rhlug vmzhg vkkrm thglm v')
  equalString(cipherText, 'anobstacleisoftenasteppingstone')
})

runCase("AtbashCipher > decode > decode numbers", () => {
  const plainText = decode('gvhgr mt123 gvhgr mt')
  equalString(plainText, 'testing123testing')
})

runCase("AtbashCipher > decode > decode all the letters", () => {
  const cipherText = decode('gsvjf rxpyi ldmul cqfnk hlevi gsvoz abwlt')
  equalString(cipherText, 'thequickbrownfoxjumpsoverthelazydog')
})

console.log(`${passed} passed, ${failed} failed`)
