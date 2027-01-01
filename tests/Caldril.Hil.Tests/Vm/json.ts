const value: unknown = JSON.parse("123");
if (typeof value === "number") console.log(JSON.stringify({ count: value, valid: true }));
// > {"count":123,"valid":true}
