import { LinkedList } from './linked-list.ts'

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

runCase("LinkedList > add/extract elements to the end of the list with push/pop", () => {
  const list = new LinkedList<number>()
  list.push(10)
  list.push(20)
  equalNumber(list.pop(), 20)
  equalNumber(list.pop(), 10)
})

runCase("LinkedList > extract elements from the beginning of the list with shift", () => {
  const list = new LinkedList<number>()
  list.push(10)
  list.push(20)
  equalNumber(list.shift(), 10)
  equalNumber(list.shift(), 20)
})

runCase("LinkedList > add/extract elements from the beginning of the list with unshift/shift", () => {
  const list = new LinkedList<number>()
  list.unshift(10)
  list.unshift(20)
  equalNumber(list.shift(), 20)
  equalNumber(list.shift(), 10)
})

runCase("LinkedList > unshift/pop", () => {
  const list = new LinkedList<number>()
  list.unshift(10)
  list.unshift(20)
  equalNumber(list.pop(), 10)
  equalNumber(list.pop(), 20)
})

runCase("LinkedList > example", () => {
  const list = new LinkedList<number>()
  list.push(10)
  list.push(20)
  equalNumber(list.pop(), 20)
  list.push(30)
  equalNumber(list.shift(), 10)
  list.unshift(40)
  list.push(50)
  equalNumber(list.shift(), 40)
  equalNumber(list.pop(), 50)
  equalNumber(list.shift(), 30)
})

runCase("LinkedList > can count its elements", () => {
  const list = new LinkedList<number>()
  equalNumber(list.count(), 0)
  list.push(10)
  equalNumber(list.count(), 1)
  list.push(20)
  equalNumber(list.count(), 2)
})

runCase("LinkedList > sets head/tail after popping last element", () => {
  const list = new LinkedList<number>()
  list.push(10)
  list.pop()
  list.unshift(20)
  equalNumber(list.count(), 1)
  equalNumber(list.pop(), 20)
})

runCase("LinkedList > sets head/tail after shifting last element", () => {
  const list = new LinkedList<number>()
  list.unshift(10)
  list.shift()
  list.push(20)
  equalNumber(list.count(), 1)
  equalNumber(list.shift(), 20)
})

runCase("LinkedList > deletes the element with the specified value from the list", () => {
  const list = new LinkedList<number>()
  list.push(10)
  list.push(20)
  list.push(30)
  list.delete(20)
  equalNumber(list.count(), 2)
  equalNumber(list.pop(), 30)
  equalNumber(list.shift(), 10)
})

runCase("LinkedList > deletes the only element", () => {
  const list = new LinkedList<number>()
  list.push(10)
  list.delete(10)
  equalNumber(list.count(), 0)
})

runCase("LinkedList > delete does not modify the list if the element is not found", () => {
  const list = new LinkedList<number>()
  list.push(10)
  list.delete(20)
  equalNumber(list.count(), 1)
})

console.log(`${passed} passed, ${failed} failed`)
