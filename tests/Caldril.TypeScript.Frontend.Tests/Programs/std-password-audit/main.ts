import { Auditor, identifierProblems, joined, RATINGS } from "./audit.ts";
import type { Rating, Report } from "./audit.ts";
import { InputError } from "./chars.ts";
import { PatternFinder } from "./patterns.ts";
import { standardPolicy } from "./rules.ts";

const COMMON_WORDS = [
  "password", "letmein", "dragon", "monkey", "welcome", "secret", "summer", "winter", "login", "master",
  "shadow", "sunshine", "iloveyou", "football", "princess", "hunter", "freedom", "whatever", "trustno",
  "starwars", "batman", "access", "hello", "admin", "pass", "love",
];

// Account identifier and password.
const ACCOUNTS: [string, string][] = [
  ["alice", "password"], ["bob", "P@ssw0rd!"], ["carol", "qwerty123"], ["dave", "aaaaaaaa"],
  ["erin", "7391"], ["frank", "abcdefgh"], ["grace", "ZYXWvut987"], ["heidi", "Summer2024"],
  ["ivan", "Ivan-1987-ivan"], ["judy", "letmein!!!"], ["mallory", "m0nk3y-business"], ["niaj", "Zx8!kQ"],
  ["olivia", "0l1v1a#Secure"], ["peggy", "N0tS0Simple"], ["rupert", "Tr0ub4dor&3"],
  ["sybil", "deadbeefcafe1234"], ["trent", "9f86d081884c7d65b2a17"], ["victor", "correct horse battery staple"],
  ["walter", "x9$Lm2!qRt7#Vb"], ["wendy", "Blue-Giraffe-Eats-17-Plums"], ["zed", ""],
];

const auditor = new Auditor(new PatternFinder(COMMON_WORDS), standardPolicy(8));
const counts = new Map<Rating, number>();
const totals = new Map<Rating, number>();
const reports: Report[] = [];

console.log("-- passwords: rating and score, the estimate in bits (alphabet alone -> with patterns), the rules");
for (const [identifier, password] of ACCOUNTS) {
  const report = auditor.audit(identifier, password);
  reports.push(report);
  counts.set(report.rating, (counts.get(report.rating) ?? 0) + 1);
  totals.set(report.rating, (totals.get(report.rating) ?? 0) + report.score);
  const bits = `${report.subject.rawBits.toFixed(1)} -> ${report.subject.effectiveBits.toFixed(1)}`;
  console.log(`${report.rating.padEnd(7)}${String(report.score).padStart(3)}  '${password}'  ${bits} bits: ${report.breakdown}`);
  if (report.findings.length() > 0) {
    console.log(`           ${joined(report.findings, "; ")}`);
  }
}

console.log("-- ratings");
for (const rating of RATINGS) {
  const count = counts.get(rating) ?? 0;
  const mean = count === 0 ? "-" : ((totals.get(rating) ?? 0) / count).toFixed(2);
  const who = reports.filter((report) => report.rating === rating).map((report) => report.subject.identifier);
  console.log(`${rating.padEnd(7)}${String(count).padStart(2)}  mean score ${mean.padStart(6)}  ${who.join(" ")}`);
}
const scored = reports.reduce((sum, report) => sum + report.score, 0);
console.log(`${reports.length} passwords, ${reports.filter((report) => report.findings.length() > 0).length} with findings, score total ${scored}`);

console.log("-- identifiers");
for (const identifier of ["alice", "mary_ann-2", "9lives", "Root", "bob..smith-", "dev team", "o'brien"]) {
  const problems = identifierProblems(identifier);
  console.log(`${`'${identifier}'`.padEnd(14)}${problems.length() === 0 ? "accepted" : joined(problems, "; ")}`);
}

console.log("-- input that is not printable ASCII");
const refused: [string, string, string][] = [
  ["an identifier with a diaeresis", "zo\u00eb", "S3cure-Enough-2024"],
  ["a password with an accent", "yuki", "caf\u00e9-au-lait-99"],
  ["a password in Cyrillic", "omar", "\u043f\u0430\u0440\u043e\u043b\u044c123"],
  ["a password with a tab", "tess", "two\twords"],
];
for (const [label, identifier, password] of refused) {
  try {
    console.log(`${label}: ${auditor.audit(identifier, password).rating}`);
  } catch (error) {
    if (!(error instanceof InputError)) {
      throw error;
    }
    console.log(`${label}: ${error.name}: ${error.message}`);
  }
}
