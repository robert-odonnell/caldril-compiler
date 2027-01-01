// excludes: a value read before it is there
export {};
class Gauge { level: number; constructor() { this.show(); this.level = 1; this.show(); } show(): void { console.log(this.level); } }
new Gauge();
// > undefined
// > 1
