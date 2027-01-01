import { List } from './list-ops.ts'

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

function equalNumbers(actual: readonly number[], expected: readonly number[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} numbers, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    if (actual[i] !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${actual[i]}`)
  }
}

function equalNumber(actual: number | null | undefined, expected: number | null | undefined): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

function equalNumberRows(actual: readonly (readonly number[])[], expected: readonly (readonly number[])[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} rows, got ${actual.length}`)
  }
  for (let row = 0; row < expected.length; row++) equalNumbers(actual[row], expected[row])
}

function listValues<T>(list: { forEach(callback: (value: T) => void): void }): T[] {
  const values: T[] = []
  list.forEach((value: T) => { values.push(value) })
  return values
}

runCase("append entries to a list and return the new list > empty lists", () => {
  const list1 = List.create<number>()
  const list2 = List.create<number>()
  equalNumbers(listValues<number>(list1.append(list2)), listValues<number>(List.create<number>()))
})

runCase("append entries to a list and return the new list > list to empty list", () => {
  const list1 = List.create<number>()
  const list2 = List.create(1, 2, 3, 4)
  equalNumbers(listValues<number>(list1.append(list2)), listValues<number>(list2))
})

runCase("append entries to a list and return the new list > empty list to list", () => {
  const list1 = List.create(1, 2, 3, 4)
  const list2 = List.create<number>()
  equalNumbers(listValues<number>(list1.append(list2)), listValues<number>(list1))
})

runCase("append entries to a list and return the new list > non-empty lists", () => {
  const list1 = List.create(1, 2)
  const list2 = List.create(2, 3, 4, 5)
  equalNumbers(listValues<number>(list1.append(list2)), [1, 2, 2, 3, 4, 5])
})

runCase("concatenate lists and lists of lists into new list > empty list", () => {
  const list1 = List.create<number>()
  const list2 = List.create<typeof list1>()
  equalNumbers(listValues<number>(list1.concatenate(list2)), [])
})

runCase("concatenate lists and lists of lists into new list > list of lists", () => {
  const list1 = List.create(1, 2)
  const list2 = List.create(3)
  const list3 = List.create<number>()
  const list4 = List.create(4, 5, 6)
  const listOfLists = List.create(list2, list3, list4)
  equalNumbers(listValues<number>(list1.concatenate(listOfLists)), [1, 2, 3, 4, 5, 6])
})

runCase("filter list returning only values that satisfy the filter function > empty list", () => {
  const list1 = List.create<number>()
  equalNumbers(listValues<number>(list1.filter((el) => el % 2 === 1)), [])
})

runCase("filter list returning only values that satisfy the filter function > non empty list", () => {
  const list1 = List.create(1, 2, 3, 5)
  equalNumbers(listValues<number>(list1.filter((el) => el % 2 === 1)), [1, 3, 5])
})

runCase("returns the length of a list > empty list", () => {
  const list1 = List.create<number>()
  equalNumber(list1.length(), 0)
})

runCase("returns the length of a list > non-empty list", () => {
  const list1 = List.create(1, 2, 3, 4)
  equalNumber(list1.length(), 4)
})

runCase("returns a list of elements whose values equal the list value transformed by the mapping function > empty list", () => {
  const list1 = List.create<number>()
  equalNumbers(listValues<number>(list1.map((el) => ++el)), [])
})

runCase("returns a list of elements whose values equal the list value transformed by the mapping function > non-empty list", () => {
  const list1 = List.create(1, 3, 5, 7)
  equalNumbers(listValues<number>(list1.map((el) => ++el)), [2, 4, 6, 8])
})

runCase("folds (reduces) the given list from the left with a function > empty list", () => {
  const list1 = List.create<number>()
  equalNumber(list1.foldl((acc, el) => el * acc, 2), 2)
})

runCase("folds (reduces) the given list from the left with a function > direction independent function applied to non-empty list", () => {
  const list1 = List.create(1, 2, 3, 4)
  equalNumber(list1.foldl((acc, el) => acc + el, 5), 15)
})

runCase("folds (reduces) the given list from the left with a function > direction dependent function applied to non-empty list", () => {
  const list1 = List.create(1, 2, 3, 4)
  equalNumber(list1.foldl((acc, el) => el / acc, 24), 64)
})

runCase("folds (reduces) the given list from the right with a function > empty list", () => {
  const list1 = List.create<number>()
  equalNumber(list1.foldr((acc, el) => el * acc, 2), 2)
})

runCase("folds (reduces) the given list from the right with a function > direction independent function applied to non-empty list", () => {
  const list1 = List.create(1, 2, 3, 4)
  equalNumber(list1.foldr((acc, el) => acc + el, 5), 15)
})

runCase("folds (reduces) the given list from the right with a function > direction dependent function applied to non-empty list", () => {
  const list1 = List.create(1, 2, 3, 4)
  equalNumber(list1.foldr((acc, el) => el / acc, 24), 9)
})

runCase("reverse the elements of a list > empty list", () => {
  const list1 = List.create<number>()
  equalNumbers(listValues<number>(list1.reverse()), [])
})

runCase("reverse the elements of a list > non-empty list", () => {
  const list1 = List.create(1, 3, 5, 7)
  equalNumbers(listValues<number>(list1.reverse()), [7, 5, 3, 1])
})

runCase("reverse the elements of a list > list of lists is not flattened", () => {
  const list1 = List.create([1, 2], [3], [], [4, 5, 6])
  equalNumberRows(listValues<number[]>(list1.reverse()), [[4, 5, 6], [], [3], [1, 2]])
})

console.log(`${passed} passed, ${failed} failed`)
