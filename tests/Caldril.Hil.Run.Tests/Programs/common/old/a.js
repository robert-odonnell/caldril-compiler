exports.one = 1; exports.f = function () { "use strict"; return typeof this; }; exports.default = "d"; exports.again = require("./a") === exports;
