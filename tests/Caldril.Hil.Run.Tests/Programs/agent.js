// ECMA-262 9.7 and 25.4. An agent has its own globals and receives a shared block.
let data = new Int32Array(new SharedArrayBuffer(4));
host.agent.start("$262.agent.receiveBroadcast(b => { let v = new Int32Array(b); Atomics.store(v, 0, 23); Atomics.notify(v, 0); })");
host.agent.broadcast(data.buffer);
Atomics.wait(data, 0, 0, 4000);
console.log(Atomics.load(data, 0));
// > 23
