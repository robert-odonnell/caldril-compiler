import { DiffieHellman } from './diffie-hellman.ts'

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

function throwing(action: () => void): void {
  try {
    action()
  } catch {
    return
  }
  throw new Error('expected an exception')
}

function equalNumber(actual: number | null | undefined, expected: number | null | undefined): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

runCase("diffie-hellman > throws an error if the constructor arguments are out of range", () => {
  throwing(() => {
    new DiffieHellman(0, 9999)
  })
})

runCase("diffie-hellman > throws an error if the constructor arguments are not prime", () => {
  throwing(() => {
    new DiffieHellman(10, 13)
  })
})

{
  const p = 23

  const g = 5

  const diffieHellman = new DiffieHellman(p, g)

  runCase("diffie-hellman > input validation > throws an error if private key is negative", () => {
    throwing(() => {
      diffieHellman.getPublicKey(-1)
    })
  })

  runCase("diffie-hellman > input validation > throws an error if private key is zero", () => {
    throwing(() => {
      diffieHellman.getPublicKey(0)
    })
  })

  runCase("diffie-hellman > input validation > throws an error if private key is one", () => {
    throwing(() => {
      diffieHellman.getPublicKey(1)
    })
  })

  runCase("diffie-hellman > input validation > throws an error if private key equals the modulus parameter p", () => {
    throwing(() => {
      diffieHellman.getPublicKey(p)
    })
  })

  runCase("diffie-hellman > input validation > throws an error if private key is greater than the modulus parameter p", () => {
    throwing(() => {
      diffieHellman.getPublicKey(p + 1)
    })
  })
}

{
  const diffieHellman = new DiffieHellman(23, 5)

  const alicePrivateKey = 6

  const alicePublicKey = 8

  const bobPrivateKey = 15

  const bobPublicKey = 19

  runCase("diffie-hellman > stateless calculation > can calculate public key using private key", () => {
    equalNumber(diffieHellman.getPublicKey(alicePrivateKey), alicePublicKey)
  })

  runCase("diffie-hellman > stateless calculation > can calculate public key when given a different private key", () => {
    equalNumber(diffieHellman.getPublicKey(bobPrivateKey), bobPublicKey)
  })
}

runCase("diffie-hellman > can calculate secret using other party's public key", () => {
  equalNumber(new DiffieHellman(23, 5).getSecret(19, 6), 2)
})

runCase("diffie-hellman > key exchange", () => {
  const diffieHellman = new DiffieHellman(23, 5)

  const alicePrivateKey = 6
  const bobPrivateKey = 15
  const alicePublicKey = diffieHellman.getPublicKey(alicePrivateKey)
  const bobPublicKey = diffieHellman.getPublicKey(bobPrivateKey)

  const secretA = diffieHellman.getSecret(bobPublicKey, alicePrivateKey)
  const secretB = diffieHellman.getSecret(alicePublicKey, bobPrivateKey)

  equalNumber(secretA, secretB)
})

console.log(`${passed} passed, ${failed} failed`)
