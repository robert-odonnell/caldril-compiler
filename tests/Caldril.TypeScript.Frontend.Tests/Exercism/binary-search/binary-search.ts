export function find(array: number[], element: number): number | never {
  let start = 0
  let end = array.length - 1
  let middle: number

  while (start <= end) {
    middle = Math.floor((start + end) / 2)
    const value = array.at(middle)
    if (value === undefined) break
    if (element === value) {
      return middle
    } else if (element < value) {
      end = middle - 1
    } else if (element > value) {
      start = middle + 1
    }
  }

  throw new Error('Value not in array')
}
