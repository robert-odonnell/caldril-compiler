// spec: TS-DATE-001(7)
for (const time of [-8640000000000000, -62167219200000, 8640000000000000]) {
    const date = new Date(time);
    console.log(Date.parse(date.toString()), Date.parse(date.toUTCString()));
}
// > -8640000000000000 -8640000000000000
// > -62167219200000 -62167219200000
// > 8640000000000000 8640000000000000
