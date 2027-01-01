interface Input {
  maxFactor: number
  minFactor?: number
}

type Factors = [number, number][]
interface PalindromeShape {
  readonly value: number | null
  readonly factors: Factors
}

function lexical(a: string, b: string): number {
  if (a < b) return -1
  if (a > b) return 1
  return 0
}

function orderPair(pair: [number, number]): [number, number] {
  return lexical(String(pair[0]), String(pair[1])) <= 0 ? pair : [pair[1], pair[0]]
}

const reverseString = (str: string): string => str.split('').reverse().join('')

class Palindrome implements PalindromeShape {
  public readonly value: number
  public readonly factors: Factors

  constructor(factor1: number, factor2: number) {
    this.value = factor1 * factor2
    this.factors = [orderPair([factor1, factor2])]
  }

  public withFactors(factors: Factors[number]): this {
    this.factors.push(orderPair(factors))
    this.factors.sort((a, b) => lexical(a.join(','), b.join(',')))

    return this
  }

  public valid(): boolean {
    const s = `${this.value}`
    return s === reverseString(s)
  }

  public merge(other: Palindrome): this {
    other.factors.forEach((f) => {
      this.factors.push(f)
    })
    this.factors.sort((a, b) => lexical(a.join(','), b.join(',')))

    return this
  }
}
class Palindromes {
  constructor(
    public maxFactor: number,
    public minFactor = 1
  ) {}

  public get largest(): PalindromeShape {
    let best = new Palindrome(this.minFactor, this.minFactor)
    for (let m = this.maxFactor; m >= this.minFactor; m -= 1) {
      let p: Palindrome | null = null
      for (let n = m; n >= this.minFactor && (p === null || !p.valid()); n -= 1) {
        p = new Palindrome(m, n)
        if (p.valid()) {
          if (best.value < p.value) {
            best = p
          } else if (best.value === p.value) {
            best = p.merge(best)
          }
        }
      }
    }
    if (best.valid()) {
      return best
    }

    return { value: null, factors: [] }
  }

  public get smallest(): PalindromeShape {
    let smallest: PalindromeShape = { value: null, factors: [] }
    for (let m = this.minFactor; m <= this.maxFactor; m += 1) {
      for (let n = this.minFactor; n <= this.maxFactor; n += 1) {
        const p = new Palindrome(m, n)
        if (p.valid() && (smallest.value === null || smallest.value === 0 || smallest.value > p.value)) {
          smallest = p
        }
      }
    }

    return smallest
  }
}

export function generate(params: Input): Palindromes {
  const minFactor = params.minFactor === undefined || params.minFactor === 0
    ? 1 : params.minFactor
  if (minFactor > params.maxFactor) {
    throw new Error('min must be <= max')
  }
  return new Palindromes(params.maxFactor, minFactor)
}
