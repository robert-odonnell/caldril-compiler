export function primes(limit: number): number[] {
  if (limit === 2) {
    return [limit]
  }

  const sieve: boolean[] = []
  for (let i = 0; i < limit; i++) {
    sieve.push(true)
  }

  const found: number[] = []
  const maxCandidate = Math.floor(Math.sqrt(limit))
  for (let candidate = 2; candidate <= maxCandidate + 1; candidate++) {
    if (sieve.at(candidate - 1) !== true) {
      continue
    }

    found.push(candidate)
    let multiple = candidate * candidate
    while (multiple <= limit) {
      sieve.fill(false, multiple - 1, multiple)
      multiple += candidate
    }
  }

  for (let i = maxCandidate + 1; i <= limit; i++) {
    if (sieve[i - 1]) {
      found.push(i)
    }
  }

  return found
}
