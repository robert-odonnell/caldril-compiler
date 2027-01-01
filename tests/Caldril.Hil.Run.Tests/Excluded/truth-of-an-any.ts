// excludes: truth of an `any`
export {};
const data: any = JSON.parse('[0,"",null,"0",[]]'); let s = ""; for (const x of data) { if (x) s += "t"; else s += "f"; } console.log(s);
// > ffftt
