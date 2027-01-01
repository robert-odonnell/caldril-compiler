// spec: TS-CLASS-015(2), CMP-HIL-022(1)
class Score {
    rows: number[] = [];
    wins: { X: number[], O: number[] } = { X: [], O: [] };
    winner: string | undefined = undefined;
    constructor() { this.rows.push(4); }
}
const a = new Score();
a.wins.X.push(7);
console.log(a.rows.length, a.wins.X[0], new Score().wins.X.length, a.winner);
console.log(1 / Math.min(0, -0), 1 / Math.max(-0, 0), Math.max(NaN, 2));
// > 1 7 0 undefined
// > -Infinity Infinity NaN
