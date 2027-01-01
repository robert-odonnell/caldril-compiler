import { Bank } from "./bank.ts";
import { BankError, InsufficientFundsError } from "./errors.ts";
import { cents, formatCents } from "./money.ts";

const bank = new Bank("First Caldril Bank");
const alice = bank.openChecking("Alice", cents(100));
const aliceSavings = bank.openSavings("Alice", 0.03);
const bob = bank.openChecking("Bob", 0);

alice.deposit(cents(1250.5), "salary");
aliceSavings.deposit(cents(5000));
bob.deposit(cents(300));

function attempt(description: string, action: () => void): void {
  try {
    action();
    console.log(`ok: ${description}`);
  } catch (e) {
    if (e instanceof InsufficientFundsError) {
      console.log(`declined: ${description}: short by ${formatCents(e.requested - e.available)}`);
    } else if (e instanceof BankError) {
      console.log(`failed: ${description}: ${e.name}: ${e.message}`);
    } else {
      throw e;
    }
  }
}

attempt("Alice pays rent", () => alice.withdraw(cents(1100), "rent"));
attempt("Alice buys a bike", () => alice.withdraw(cents(250), "bike"));
attempt("Alice buys groceries", () => alice.withdraw(cents(80.25), "groceries"));
attempt("Bob sends Alice 120", () => bank.transfer(bob.id, alice.id, cents(120)));
attempt("Bob sends Alice 500", () => bank.transfer(bob.id, alice.id, cents(500)));
attempt("transfer to nobody", () => bank.transfer(alice.id, "CHK-9999", cents(1)));
attempt("negative deposit", () => bob.deposit(cents(-5)));
attempt("savings withdrawal 1", () => aliceSavings.withdraw(cents(100)));
attempt("savings withdrawal 2", () => aliceSavings.withdraw(cents(100)));
attempt("savings withdrawal 3", () => aliceSavings.withdraw(cents(100)));
attempt("Alice dips into overdraft", () => alice.withdraw(cents(120), "concert"));

bank.closeMonth();
attempt("savings withdrawal after month end", () => aliceSavings.withdraw(cents(100)));

console.log("");
for (const account of bank.all()) {
  const { owner, lines } = account.statement();
  console.log(`${account.id} ${account.type} (${owner}): balance ${formatCents(account.balance)}`);
  for (const line of lines) {
    console.log(`  ${line}`);
  }
}

console.log("");
console.log(`${bank.name} holds ${formatCents(bank.totalDeposits())}`);
const kinds = [...bank.countByKind()].map(([kind, count]) => `${kind}=${count}`);
console.log(`transactions by kind: ${kinds.join(", ")}`);
