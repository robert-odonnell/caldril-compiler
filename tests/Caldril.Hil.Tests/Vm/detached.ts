// spec: TS-FUNCTION-009(13)
class Prefix {
    constructor(readonly text: string) {}
    answer(q: string) { return this.text + q; }
}
const prefix = new Prefix("p");
const answer = prefix.answer;
try { console.log(answer("x")); } catch (e) { console.log(e instanceof TypeError); }
// > true
console.log(prefix.answer("x"));
// > px
