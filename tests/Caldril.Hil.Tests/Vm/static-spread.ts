// spec: TS-CLASSVALUE-006(2), TS-PATTERN-025(8)
class Parent { static a = 1; static b = 2; }
class Child extends Parent { static c = 3; }
class Empty extends Parent {}
console.log(JSON.stringify({ ...Empty }));
console.log(JSON.stringify({ ...Child }));
Child.b = 5;
console.log(JSON.stringify({ ...Child }));
Child.a = 6;
Child.b = 7;
console.log(JSON.stringify({ ...Child }));
console.log(JSON.stringify({ ...Parent }));
// > {}
// > {"c":3}
// > {"c":3,"b":5}
// > {"c":3,"b":7,"a":6}
// > {"a":1,"b":2}
