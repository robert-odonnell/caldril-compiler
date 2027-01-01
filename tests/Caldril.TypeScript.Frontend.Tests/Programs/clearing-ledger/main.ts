import { DuplicateReference, Ledger, PostingError } from "./ledger.ts";

const book = new Ledger();
book.open("desk", 10000);
book.open("travel", 2000);
book.open("tax", 0);

function post(ref: string, from: string, to: string, cents: number): void {
  try {
    book.transfer({ ref, from, to, cents });
    console.log(`accepted ${ref}`);
  } catch (error) {
    if (error instanceof DuplicateReference) {
      console.log(`duplicate ${error.message}`);
    } else if (error instanceof PostingError) {
      console.log(`rejected ${ref}: ${error.message}`);
    } else {
      throw error;
    }
  }
}

post("A", "desk", "tax", 750);
post("B", "travel", "desk", 2500);
post("B", "travel", "desk", 1250);
post("A", "desk", "tax", 750);
post("C", "tax", "other", 25);
post("D", "desk", "desk", 30);

for (const account of ["desk", "travel", "tax"]) {
  console.log(`${account} statement`);
  for (const line of book.statement(account)) {
    console.log(`  ${line}`);
  }
}
