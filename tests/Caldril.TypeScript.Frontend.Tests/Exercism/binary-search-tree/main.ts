import { BinarySearchTree } from './binary-search-tree.ts'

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

function equalNumbers(actual: readonly number[], expected: readonly number[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} numbers, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    const value = actual.at(i)
    if (value !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${value}`)
  }
}

function recordAllData(bst: BinarySearchTree): number[] {
  const out: number[] = []
  bst.each((data) => {
    out.push(data)
  })
  return out
}

runCase("BinarySearchTree > should retain data", () => {
  equalNumber(new BinarySearchTree(4).data, 4)
})

runCase("BinarySearchTree > should insert a lesser number to the left", () => {
  const four = new BinarySearchTree(4)
  four.insert(2)

  equalNumber(four.data, 4)
  equalNumber(four.left?.data, 2)
})

runCase("BinarySearchTree > should insert the same number to the left", () => {
  const four = new BinarySearchTree(4)
  four.insert(4)

  equalNumber(four.data, 4)
  equalNumber(four.left?.data, 4)
})

runCase("BinarySearchTree > should insert a greater number to the right", () => {
  const four = new BinarySearchTree(4)
  four.insert(5)

  equalNumber(four.data, 4)
  equalNumber(four.right?.data, 5)
})

runCase("BinarySearchTree > should deal with a complex tree", () => {
  const four = new BinarySearchTree(4)
  four.insert(2)
  four.insert(6)
  four.insert(1)
  four.insert(3)
  four.insert(7)
  four.insert(5)

  equalNumber(four.data, 4)
  equalNumber(four.left?.data, 2)
  equalNumber(four.left?.left?.data, 1)
  equalNumber(four.left?.right?.data, 3)
  equalNumber(four.right?.data, 6)
  equalNumber(four.right?.left?.data, 5)
  equalNumber(four.right?.right?.data, 7)
})

runCase("BinarySearchTree > should iterate over one element", () => {
  equalNumbers(recordAllData(new BinarySearchTree(4)), [4])
})

runCase("BinarySearchTree > should iterate over smaller element", () => {
  const four = new BinarySearchTree(4)
  four.insert(2)

  equalNumbers(recordAllData(four), [2, 4])
})

runCase("BinarySearchTree > should iterate over larger element", () => {
  const four = new BinarySearchTree(4)
  four.insert(5)

  equalNumbers(recordAllData(four), [4, 5])
})

runCase("BinarySearchTree > should iterate over complex tree", () => {
  const four = new BinarySearchTree(4)
  four.insert(2)
  four.insert(1)
  four.insert(3)
  four.insert(6)
  four.insert(7)
  four.insert(5)

  equalNumbers(recordAllData(four), [1, 2, 3, 4, 5, 6, 7])
})

console.log(`${passed} passed, ${failed} failed`)
