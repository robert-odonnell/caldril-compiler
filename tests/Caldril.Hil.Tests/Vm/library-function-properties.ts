const absolute = Math.abs;
const minimum = Math.min;
const print = console.log;
const convert = String;
const fail = Error;
const resolve = Promise.resolve;
console.log(absolute.name, absolute.length, minimum.name, minimum.length);
// > abs 1 min 2
console.log(print.name, print.length, convert.name, convert.length);
// > log 0 String 1
console.log(fail.name, fail.length, resolve.name, resolve.length);
// > Error 1 resolve 1
