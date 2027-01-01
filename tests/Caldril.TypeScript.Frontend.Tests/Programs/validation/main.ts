import { andThen, collect, map, unwrapOr, type Result } from "./result.ts";
import { between, check, isEmail, matches, maxLength, minLength, parseAge, required } from "./rules.ts";

interface SignupForm {
  username: string;
  email: string;
  age: string;
  password: string;
  interests: string;
}

interface Account {
  username: string;
  email: string;
  age: number;
  interests: string[];
  strength: "weak" | "fair" | "strong";
}

const isUsernameChar = (ch: string): boolean => (ch >= "a" && ch <= "z") || (ch >= "0" && ch <= "9") || ch === "_";

function passwordStrength(password: string): Account["strength"] {
  let classes = 0;
  if ([...password].some((ch) => ch >= "a" && ch <= "z")) classes++;
  if ([...password].some((ch) => ch >= "A" && ch <= "Z")) classes++;
  if ([...password].some((ch) => ch >= "0" && ch <= "9")) classes++;
  if ([...password].some((ch) => !(ch >= "a" && ch <= "z") && !(ch >= "A" && ch <= "Z") && !(ch >= "0" && ch <= "9"))) classes++;
  if (password.length >= 12 && classes >= 3) {
    return "strong";
  }
  return classes >= 2 ? "fair" : "weak";
}

function validate(form: SignupForm): Result<Account, string[]> {
  const username = check(form.username, [
    required("username"),
    minLength("username", 3),
    maxLength("username", 16),
    matches("username", isUsernameChar, "lowercase letters, digits and _"),
  ]);
  const email = check(form.email, [required("email"), (value) => (isEmail(value) ? null : `'${value}' is not an email address`)]);
  const age = andThen(
    map(parseAge(form.age), (n) => n),
    (n): Result<number> => {
      const problem = between("age", 13, 120)(n);
      return problem === null ? { ok: true, value: n } : { ok: false, error: problem };
    },
  );
  const password = check(form.password, [minLength("password", 8)]);

  const errors: string[] = [];
  if (!username.ok) errors.push(...username.error);
  if (!email.ok) errors.push(...email.error);
  if (!age.ok) errors.push(age.error);
  if (!password.ok) errors.push(...password.error);
  if (!username.ok || !email.ok || !age.ok || !password.ok) {
    return { ok: false, error: errors };
  }
  const interests = form.interests
    .split(",")
    .map((s) => s.trim().toLowerCase())
    .filter((s, i, all) => s.length > 0 && all.indexOf(s) === i);
  return {
    ok: true,
    value: { username: username.value, email: email.value.toLowerCase(), age: age.value, interests, strength: passwordStrength(form.password) },
  };
}

const forms: SignupForm[] = [
  { username: "ada_l", email: "Ada@Example.org", age: "36", password: "Analytical-Engine-1843", interests: "math, poetry, Math, engines" },
  { username: "Bob!", email: "bob@", age: "twelve", password: "short", interests: "" },
  { username: "", email: "carol@example.com", age: "9", password: "password123", interests: " , ,chess" },
  { username: "dmr", email: "dmr@bell labs.com", age: "70", password: "unixunixunix", interests: "c, unix" },
  { username: "grace_hopper_1906_navy", email: "grace@navy.mil", age: "85.5", password: "COBOL&compilers", interests: "ships" },
];

let accepted = 0;
for (const form of forms) {
  const result = validate(form);
  if (result.ok) {
    accepted++;
    const a = result.value;
    console.log(`accepted ${a.username} <${a.email}>, age ${a.age}, password ${a.strength}, interests [${a.interests.join("|")}]`);
  } else {
    console.log(`rejected '${form.username}':`);
    for (const problem of result.error) {
      console.log(`  - ${problem}`);
    }
  }
}
console.log(`${accepted} of ${forms.length} forms accepted`);

const ages = collect(["21", "34", "x", "50", "4.5"].map(parseAge));
console.log(ages.ok ? `all ages: ${ages.value.join(", ")}` : `bad ages: ${ages.error.join("; ")}`);
const good = collect(["1", "2", "3"].map(parseAge));
console.log(`sum of good ages: ${unwrapOr(map(good, (values) => values.reduce((a, b) => a + b, 0)), -1)}`);
console.log(`fallback: ${unwrapOr(parseAge("?"), 0)}`);
