// An empty list has no first node. Every node, including its tail, keeps T.
class Cell<T> {
  constructor(readonly value: T, readonly next?: Cell<T>) {}
}

export class List<T> {
  private first: Cell<T> | undefined

  static create<T>(...values: T[]): List<T> {
    const result = new List<T>()
    for (const value of values) result.first = new Cell(value, result.first)
    return result.reverse()
  }

  forEach(callback: (value: T) => void): void {
    for (let node = this.first; node !== undefined; node = node.next) callback(node.value)
  }

  foldl<U>(callback: (acc: U, value: T) => U, initial: U): U {
    let result = initial
    for (let node = this.first; node !== undefined; node = node.next) {
      result = callback(result, node.value)
    }
    return result
  }

  foldr<U>(callback: (acc: U, value: T) => U, initial: U): U {
    return this.reverse().foldl(callback, initial)
  }

  length(): number {
    return this.foldl((count, _) => count + 1, 0)
  }

  reverse(): List<T> {
    const result = new List<T>()
    for (let node = this.first; node !== undefined; node = node.next) {
      result.first = new Cell(node.value, result.first)
    }
    return result
  }

  append(other: List<T>): List<T> {
    const result = new List<T>()
    result.first = other.first
    for (let node = this.reverse().first; node !== undefined; node = node.next) {
      result.first = new Cell(node.value, result.first)
    }
    return result
  }

  concatenate(others: List<List<T>>): List<T> {
    return others.foldl<List<T>>((result, list) => result.append(list), this)
  }

  filter(predicate: (value: T) => boolean): List<T> {
    const result = new List<T>()
    for (let node = this.first; node !== undefined; node = node.next) {
      if (predicate(node.value)) result.first = new Cell(node.value, result.first)
    }
    return result.reverse()
  }

  map<U>(expression: (value: T) => U): List<U> {
    const result = new List<U>()
    for (let node = this.first; node !== undefined; node = node.next) {
      result.first = new Cell(expression(node.value), result.first)
    }
    return result.reverse()
  }
}
