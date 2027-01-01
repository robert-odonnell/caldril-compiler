import { LocalDate } from "./calendar";
import { CurrencyMismatch, Money } from "./money";

const price = Money.of("1234.50", "EUR");
console.log(`${price}`, String(price.times("1.19")), price.times(3).toString(), price.negate().toString());
console.log(Money.of(5, "JPY").times("0.5").toString(), Money.of(7, "JPY").times("0.5").toString(), Money.of(5, "JPY").times(0.5, "half-up").toString(), Money.of("-0.05", "USD").times("0.5", "down").toString());
console.log(Money.of("100", "USD").allocate(1, 1, 1).join(" + "), Money.of("-0.05", "USD").allocate(3, 7).map(String).join(" "));
console.log(Money.sum([Money.of("0.10", "USD"), Money.of("0.20", "USD")], "USD").equals(Money.of("0.30", "USD")), Money.zero("KWD") === Money.zero("KWD"), Money.zero("KWD").toString());
console.log(["3", "1.5", "2"].map((amount) => Money.of(amount, "KWD")).sort(Money.compare).join(" "), price.toJSON(), JSON.stringify({ price: price.toJSON() }));

for (const work of [() => price.plus(Money.zero("USD")), () => Money.of("1.234", "EUR"), () => Money.of("x", "EUR")]) {
  try {
    console.log(work().toString());
  } catch (error) {
    if (error instanceof CurrencyMismatch) console.log("mismatch:", error.message);
    else if (error instanceof RangeError) console.log("range:", error.message);
    else throw error;
  }
}

const start = LocalDate.parse("2024-01-31");
console.log([1, 2, 13].map((n) => start.add(n, "month")).join(), start.weekday, start.monthName, start.until(LocalDate.of(2024, 12, 25)));
console.log(`${LocalDate.of(2024, 2, 29).add(1, "year")}`, start.add(-31).toString(), start.add(1, "week").format("d MMM yyyy"));
console.log([...start.to(LocalDate.of(2024, 5, 31), 1, "month")].map((date) => date.format("dd/MM")).join(" "));
console.log(LocalDate.compare(start, LocalDate.of(2024, 2, 1)) < 0, LocalDate.of(2024, 1, 1).until(start), start.with({ day: 1 }).toString(), start.with({ year: 2025, month: 3 }).format("MMMM d, yyyy"));
for (const text of ["2023-02-29", "soon"]) {
  try {
    LocalDate.parse(text);
  } catch (error) {
    console.log((error as Error).name, (error as Error).message);
  }
}

interface Invoice { readonly number: string; readonly due: LocalDate; readonly total: Money }
const invoices: Invoice[] = [
  { number: "A-1", due: start.add(30), total: Money.of("99.99", "EUR") },
  { number: "A-2", due: start.add(-1, "month"), total: Money.of("1000000", "EUR") },
];
for (const { number, due, total } of invoices.toSorted((a, b) => LocalDate.compare(a.due, b.due))) console.log(number.padEnd(5), due.format(), total.toString().padStart(15));
