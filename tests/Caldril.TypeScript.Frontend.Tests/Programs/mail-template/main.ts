import { compile } from "./template.ts";

const headings = [
  "Dear {{name | customer}},",
  "Your {{item|parcel}} is at {{site | reception}}.",
  "{{name}}{{suffix}}",
  "No signature required.",
];

const desk = new Map<string, string>();
desk.set("site", "desk 4");
desk.set("item", "print");
const office = new Map<string, string>();
office.set("name", "Imani");
office.set("suffix", " (team lead)");
office.set("site", "");

for (const heading of headings) {
  const render = compile(heading);
  console.log(`template ${heading}`);
  for (const fields of [desk, office]) {
    console.log(`[${render(fields)}]`);
  }
}

for (const broken of ["Dear {{name", "{{ | unknown}}"]) {
  try {
    compile(broken);
  } catch (error) {
    if (!(error instanceof Error)) throw error;
    console.log(error.message);
  }
}
