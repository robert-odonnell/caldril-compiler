// NewPromiseResolveThenableJob reads then now and calls it in a job.
const thenable = { get then() { console.log("read"); return (resolve:any)=>{ console.log("call"); resolve(1); resolve(2) } } };
Promise.resolve(thenable).then(x=>console.log(x));
queueMicrotask(()=>console.log("job"));
console.log("end");
// > read
// > end
// > call
// > job
// > 1
