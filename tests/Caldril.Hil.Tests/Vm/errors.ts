class Failure extends Error {
    constructor(value: number) { super("number " + value); this.name = "Failure"; }
}
try { throw new Failure(4); } catch (e) { if (e instanceof Error) console.log(e.name, e.message); }
// > Failure number 4
