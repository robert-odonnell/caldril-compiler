// spec: TS-PATTERN-005(2)
interface Row { id: number }
async function page(): Promise<[Row[], boolean]> {
    return [[1, 2].map(id => ({ id })), true];
}
const [rows, last] = await page();
rows.push({ id: 3 });
console.log(rows.map(row => row.id).join(), last);
// > 1,2,3 true
