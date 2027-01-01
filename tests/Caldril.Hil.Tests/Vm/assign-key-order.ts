class Log {
    set z(n: number) { console.log("z", n); }
    set 10(n: number) { console.log("ten", n); }
    set 2(n: number) { console.log("two", n); }
}
Object.assign(new Log(), { z: 1, 10: 2, 2: 3 });
// > two 3
// > ten 2
// > z 1
