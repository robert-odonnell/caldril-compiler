// spec: CMP-HIL-013(4)
const scores = [1, 4];
function change() { scores[0] += 2; }
function sum() {
    let result = 0;
    for (const i of [0, 1, 0]) {
        result += scores[i];
        change();
    }
    return result;
}
console.log(sum(), sum());
// > 10 22
