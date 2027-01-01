// spec: TS-PATTERN-004(4). The chosen branch fixes insertion order.
function sample(ok: boolean) {
    const status = ok ? { code: 1, ok, data: 3 } : { data: 2, error: 1, ok };
    const record = { ...status, ok: false };
    console.log(Object.keys(record).join(), JSON.stringify({ ...record }));
}
sample(true);
sample(false);
// > code,ok,data {"code":1,"ok":false,"data":3}
// > data,error,ok {"data":2,"error":1,"ok":false}
export {};
