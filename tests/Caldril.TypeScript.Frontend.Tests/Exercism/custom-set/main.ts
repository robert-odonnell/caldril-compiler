import { CustomSet } from './custom-set.ts'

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

function equalBoolean(actual: boolean, expected: boolean): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

runCase("CustomSet > empty: returns true if the set contains no elements > sets with no elements are empty", () => {
  const actual = new CustomSet<number>().empty()
  equalBoolean(actual, true)
})

runCase("CustomSet > empty: returns true if the set contains no elements > sets with elements are not empty", () => {
  const actual = new CustomSet<number>([1]).empty()
  equalBoolean(actual, false)
})

runCase("CustomSet > contains: sets can report if they contain an element > nothing is contained in an empty set", () => {
  const actual = new CustomSet<number>().contains(1)
  equalBoolean(actual, false)
})

runCase("CustomSet > contains: sets can report if they contain an element > when the element is in the set", () => {
  const actual = new CustomSet<number>([1, 2, 3]).contains(1)
  equalBoolean(actual, true)
})

runCase("CustomSet > contains: sets can report if they contain an element > when the element is not in the set", () => {
  const actual = new CustomSet<number>([1, 2, 3]).contains(4)
  equalBoolean(actual, false)
})

runCase("CustomSet > subset: a set is a subset if all of its elements are contained in the other set > empty set is a subset of another empty set", () => {
  const actual = new CustomSet<number>().subset(new CustomSet<number>())
  equalBoolean(actual, true)
})

runCase("CustomSet > subset: a set is a subset if all of its elements are contained in the other set > empty set is a subset of non-empty set", () => {
  const actual = new CustomSet<number>().subset(new CustomSet<number>([1]))
  equalBoolean(actual, true)
})

runCase("CustomSet > subset: a set is a subset if all of its elements are contained in the other set > non-empty set is not a subset of empty set", () => {
  const actual = new CustomSet<number>([1]).subset(new CustomSet<number>())
  equalBoolean(actual, false)
})

runCase("CustomSet > subset: a set is a subset if all of its elements are contained in the other set > set is a subset of set with exact same elements", () => {
  const actual = new CustomSet<number>([1, 2, 3]).subset(new CustomSet<number>([1, 2, 3]))
  equalBoolean(actual, true)
})

runCase("CustomSet > subset: a set is a subset if all of its elements are contained in the other set > set is a subset of larger set with same elements", () => {
  const actual = new CustomSet<number>([1, 2, 3]).subset(
    new CustomSet<number>([4, 1, 2, 3])
  )
  equalBoolean(actual, true)
})

runCase("CustomSet > subset: a set is a subset if all of its elements are contained in the other set > set is not a subset of set that does not contain its elements", () => {
  const actual = new CustomSet<number>([1, 2, 3]).subset(new CustomSet<number>([4, 1, 3]))
  equalBoolean(actual, false)
})

runCase("CustomSet > disjoint: sets are disjoint if they share no elements > the empty set is disjoint with itself", () => {
  const actual = new CustomSet<number>().disjoint(new CustomSet<number>([]))
  equalBoolean(actual, true)
})

runCase("CustomSet > disjoint: sets are disjoint if they share no elements > empty set is disjoint with non-empty set", () => {
  const actual = new CustomSet<number>().disjoint(new CustomSet<number>([1]))
  equalBoolean(actual, true)
})

runCase("CustomSet > disjoint: sets are disjoint if they share no elements > non-empty set is disjoint with empty set", () => {
  const actual = new CustomSet<number>([1]).disjoint(new CustomSet<number>([]))
  equalBoolean(actual, true)
})

runCase("CustomSet > disjoint: sets are disjoint if they share no elements > sets are not disjoint if they share an element", () => {
  const actual = new CustomSet<number>([1, 2]).disjoint(new CustomSet<number>([2, 3]))
  equalBoolean(actual, false)
})

runCase("CustomSet > disjoint: sets are disjoint if they share no elements > sets are disjoint if they share no elements", () => {
  const actual = new CustomSet<number>([1, 2]).disjoint(new CustomSet<number>([3, 4]))
  equalBoolean(actual, true)
})

runCase("CustomSet > eql: sets with the same elements are equal > empty sets are equal", () => {
  const actual = new CustomSet<number>().eql(new CustomSet<number>())
  equalBoolean(actual, true)
})

runCase("CustomSet > eql: sets with the same elements are equal > empty set is not equal to non-empty set", () => {
  const actual = new CustomSet<number>().eql(new CustomSet<number>([1, 2, 3]))
  equalBoolean(actual, false)
})

runCase("CustomSet > eql: sets with the same elements are equal > non-empty set is not equal to empty set", () => {
  const actual = new CustomSet<number>([1, 2, 3]).eql(new CustomSet<number>())
  equalBoolean(actual, false)
})

runCase("CustomSet > eql: sets with the same elements are equal > sets with the same elements are equal", () => {
  const actual = new CustomSet<number>([1, 2]).eql(new CustomSet<number>([2, 1]))
  equalBoolean(actual, true)
})

runCase("CustomSet > eql: sets with the same elements are equal > sets with different elements are not equal", () => {
  const actual = new CustomSet<number>([1, 2, 3]).eql(new CustomSet<number>([1, 2, 4]))
  equalBoolean(actual, false)
})

runCase("CustomSet > add: unique elements can be added to a set > add to empty set", () => {
  const actual = new CustomSet<number>().add(3)
  const expected = new CustomSet<number>([3])
  equalBoolean(actual.eql(expected), true)
})

runCase("CustomSet > add: unique elements can be added to a set > add to non-empty set", () => {
  const actual = new CustomSet<number>([1, 2, 4]).add(3)
  const expected = new CustomSet<number>([1, 2, 3, 4])
  equalBoolean(actual.eql(expected), true)
})

runCase("CustomSet > add: unique elements can be added to a set > adding an existing element does not change the set", () => {
  const actual = new CustomSet<number>([1, 2, 3]).add(3)
  const expected = new CustomSet<number>([1, 2, 3])
  equalBoolean(actual.eql(expected), true)
})

runCase("CustomSet > intersection: returns a set of all shared elements > intersection of two empty sets is an empty set", () => {
  const actual = new CustomSet<number>().intersection(new CustomSet<number>())
  const expected = new CustomSet<number>()
  equalBoolean(actual.eql(expected), true)
})

runCase("CustomSet > intersection: returns a set of all shared elements > intersection of an empty set and non-empty set is an empty set", () => {
  const actual = new CustomSet<number>().intersection(new CustomSet<number>([3, 2, 5]))
  const expected = new CustomSet<number>([])
  equalBoolean(actual.eql(expected), true)
})

runCase("CustomSet > intersection: returns a set of all shared elements > intersection of a non-empty set and an empty set is an empty set", () => {
  const actual = new CustomSet<number>([1, 2, 3, 4]).intersection(new CustomSet<number>([]))
  const expected = new CustomSet<number>([])
  equalBoolean(actual.eql(expected), true)
})

runCase("CustomSet > intersection: returns a set of all shared elements > intersection of two sets with no shared elements is an empty set", () => {
  const actual = new CustomSet<number>([1, 2, 3]).intersection(
    new CustomSet<number>([4, 5, 6])
  )
  const expected = new CustomSet<number>([])
  equalBoolean(actual.eql(expected), true)
})

runCase("CustomSet > intersection: returns a set of all shared elements > intersection of two sets with shared elements is a set of the shared elements", () => {
  const actual = new CustomSet<number>([1, 2, 3, 4]).intersection(
    new CustomSet<number>([3, 2, 5])
  )
  const expected = new CustomSet<number>([2, 3])
  equalBoolean(actual.eql(expected), true)
})

runCase("CustomSet > difference of a set is a set of all elements that are only in the first set > difference of two empty sets is an empty set", () => {
  const actual = new CustomSet<number>().difference(new CustomSet<number>())
  const expected = new CustomSet<number>()
  equalBoolean(actual.eql(expected), true)
})

runCase("CustomSet > difference of a set is a set of all elements that are only in the first set > difference of empty set and non-empty set is an empty set", () => {
  const actual = new CustomSet<number>().difference(new CustomSet<number>([3, 2, 5]))
  const expected = new CustomSet<number>()
  equalBoolean(actual.eql(expected), true)
})

runCase("CustomSet > difference of a set is a set of all elements that are only in the first set > difference of a non-empty set and an empty set is the non-empty set", () => {
  const actual = new CustomSet<number>([1, 2, 3, 4]).difference(new CustomSet<number>())
  const expected = new CustomSet<number>([1, 2, 3, 4])
  equalBoolean(actual.eql(expected), true)
})

runCase("CustomSet > difference of a set is a set of all elements that are only in the first set > difference of two non-empty sets is a set of elements that are only in the first set", () => {
  const actual = new CustomSet<number>([3, 2, 1]).difference(new CustomSet<number>([2, 4]))
  const expected = new CustomSet<number>([1, 3])
  equalBoolean(actual.eql(expected), true)
})

runCase("CustomSet > union: returns a set of all elements in either set > union of empty sets is an empty set", () => {
  const actual = new CustomSet<number>().union(new CustomSet<number>())
  const expected = new CustomSet<number>()
  equalBoolean(actual.eql(expected), true)
})

runCase("CustomSet > union: returns a set of all elements in either set > union of an empty set and non-empty set is the non-empty set", () => {
  const actual = new CustomSet<number>().union(new CustomSet<number>([2]))
  const expected = new CustomSet<number>([2])
  equalBoolean(actual.eql(expected), true)
})

runCase("CustomSet > union: returns a set of all elements in either set > union of a non-empty set and empty set is the non-empty set", () => {
  const actual = new CustomSet<number>([1, 3]).union(new CustomSet<number>())
  const expected = new CustomSet<number>([1, 3])
  equalBoolean(actual.eql(expected), true)
})

runCase("CustomSet > union: returns a set of all elements in either set > union of non-empty sets contains all unique elements", () => {
  const actual = new CustomSet<number>([1, 3]).union(new CustomSet<number>([2, 3]))
  const expected = new CustomSet<number>([1, 2, 3])
  equalBoolean(actual.eql(expected), true)
})

console.log(`${passed} passed, ${failed} failed`)
