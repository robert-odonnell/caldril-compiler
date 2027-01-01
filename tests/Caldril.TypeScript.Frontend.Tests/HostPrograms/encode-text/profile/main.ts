import * as Utf8 from "caldril:utf8";

const bytes = Utf8.encode("café");
console.log(bytes.length, bytes.at(3), bytes.at(4));
