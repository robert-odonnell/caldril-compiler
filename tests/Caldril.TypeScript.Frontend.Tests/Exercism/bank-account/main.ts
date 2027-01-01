import { BankAccount, ValueError } from './bank-account.ts'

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

function equalNumber(actual: number | null | undefined, expected: number | null | undefined): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

function throwsValueError(action: () => void): void {
  try {
    action()
  } catch (error) {
    if (error instanceof ValueError) return
    if (error instanceof Error) throw new Error(`expected ValueError, got Error: ${error.message}`)
    throw new Error('expected ValueError, got a different exception')
  }
  throw new Error('expected ValueError, but nothing was thrown')
}

runCase("Bank Account > newly opened account has zero balance", () => {
  const account = new BankAccount()
  account.open()
  equalNumber(account.balance, 0)
})

runCase("Bank Account > can deposit money", () => {
  const account = new BankAccount()
  account.open()
  account.deposit(100)
  equalNumber(account.balance, 100)
})

runCase("Bank Account > can deposit money sequentially", () => {
  const account = new BankAccount()
  account.open()
  account.deposit(100)
  account.deposit(50)
  equalNumber(account.balance, 150)
})

runCase("Bank Account > can withdraw money", () => {
  const account = new BankAccount()
  account.open()
  account.deposit(100)
  account.withdraw(50)
  equalNumber(account.balance, 50)
})

runCase("Bank Account > can withdraw money sequentially", () => {
  const account = new BankAccount()
  account.open()
  account.deposit(100)
  account.withdraw(20)
  account.withdraw(80)
  equalNumber(account.balance, 0)
})

runCase("Bank Account > checking balance of closed account throws error", () => {
  const account = new BankAccount()
  account.open()
  account.close()
  throwsValueError(() => { account.balance })
})

runCase("Bank Account > deposit into closed account throws error", () => {
  const account = new BankAccount()
  account.open()
  account.close()
  throwsValueError(() => {
    account.deposit(50)
  })
})

runCase("Bank Account > withdraw from closed account throws error", () => {
  const account = new BankAccount()
  account.open()
  account.close()
  throwsValueError(() => {
    account.withdraw(50)
  })
})

runCase("Bank Account > close already closed account throws error", () => {
  const account = new BankAccount()
  throwsValueError(() => {
    account.close()
  })
})

runCase("Bank Account > open already opened account throws error", () => {
  const account = new BankAccount()
  account.open()
  throwsValueError(() => {
    account.open()
  })
})

runCase("Bank Account > reopened account does not retain balance", () => {
  const account = new BankAccount()
  account.open()
  account.deposit(50)
  account.close()
  account.open()
  equalNumber(account.balance, 0)
})

runCase("Bank Account > cannot withdraw more than deposited", () => {
  const account = new BankAccount()
  account.open()
  account.deposit(25)
  throwsValueError(() => {
    account.withdraw(50)
  })
})

runCase("Bank Account > cannot withdraw negative amount", () => {
  const account = new BankAccount()
  account.open()
  account.deposit(100)
  throwsValueError(() => {
    account.withdraw(-50)
  })
})

runCase("Bank Account > cannot deposit negative amount", () => {
  const account = new BankAccount()
  account.open()
  throwsValueError(() => {
    account.deposit(-50)
  })
})

console.log(`${passed} passed, ${failed} failed`)
