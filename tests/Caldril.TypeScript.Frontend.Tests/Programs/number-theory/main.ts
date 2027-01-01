// Whole numbers of any size: modular powers, a primality test, continued fractions and digits of pi.
function modPow(base: bigint, exponent: bigint, modulus: bigint): bigint {
  let result = 1n;
  let b = base % modulus;
  for (let e = exponent; e > 0n; e >>= 1n) {
    if ((e & 1n) !== 0n) result = (result * b) % modulus;
    b = (b * b) % modulus;
  }
  return result;
}

function isPrime(n: bigint): boolean {
  if (n < 2n) return false;
  const witnesses = [2n, 3n, 5n, 7n, 11n, 13n, 17n, 19n, 23n, 29n, 31n, 37n] as const;
  for (const p of witnesses) if (n % p === 0n) return n === p;
  let d = n - 1n;
  let r = 0;
  while (d % 2n === 0n) {
    d /= 2n;
    r++;
  }
  search: for (const a of witnesses) {
    let x = modPow(a, d, n);
    if (x === 1n || x === n - 1n) continue;
    for (let i = 1; i < r; i++) {
      x = (x * x) % n;
      if (x === n - 1n) continue search;
    }
    return false;
  }
  return true;
}

function* piDigits(): Generator<number, never> {
  let [q, r, t, k, m, x] = [1n, 0n, 1n, 1n, 3n, 3n];
  while (true) {
    if (4n * q + r - t < m * t) {
      yield Number(m);
      [q, r, m] = [10n * q, 10n * (r - m * t), (10n * (3n * q + r)) / t - 10n * m];
    } else {
      [q, r, t, k, m, x] = [q * k, (2n * q + r) * x, t * x, k + 1n, (q * (7n * k + 2n) + r * x) / (t * x), x + 2n];
    }
  }
}

console.log(modPow(3n, 200n, 1_000_007n) === modPow(9n, 100n, 1_000_007n));
console.log([561n, 7919n, 2n ** 61n - 1n, 2n ** 67n - 1n].map(isPrime).join(" "));
let digits = "";
for (const digit of piDigits()) {
  digits += digit;
  if (digits.length === 20) break;
}
console.log(digits);
console.log((2n ** 100n).toString(), (255n).toString(16), BigInt("0x1f") + 1n);
console.log(-7n / 2n, -7n % 2n, typeof 1n);
