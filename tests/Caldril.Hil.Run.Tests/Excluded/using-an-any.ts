// excludes: using an `any`
export {};
const data: any = JSON.parse('{"go":[1,2,3]}'); console.log(data.go.length + data.go[1], data.missing); try { data.missing.x; } catch (e) { console.log((e as Error).name); }
// > 5 undefined
// > TypeError
