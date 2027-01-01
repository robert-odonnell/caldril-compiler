import { Settings } from "./ini.ts";

const base = [
  "; distribution defaults",
  "workers = 2",
  "label=shared",
  "[image]",
  "workers=6",
  "format=rgb",
  "[caption]",
  "format=text",
];

const overrides = [
  "# operator overrides",
  "[image]",
  "workers=4",
  "label=",
  "format=mode=gray",
  "[]",
  "bad",
  "=orphan",
];

const settings = new Settings();
for (const layer of [base, overrides]) {
  const issues = settings.read(layer.join("\n"));
  console.log(`read ${layer.length} lines, ${issues.length} issues`);
  for (const issue of issues) {
    console.log(issue);
  }
  for (const section of ["image", "caption", "audio"]) {
    for (const key of ["workers", "format", "label"]) {
      const value = settings.value(section, key);
      console.log(`${section}.${key}=[${value ?? "unset"}]`);
    }
  }
}
