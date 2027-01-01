function K() { return new.target ? this : "called"; } K.two = 2; module.exports = K;
