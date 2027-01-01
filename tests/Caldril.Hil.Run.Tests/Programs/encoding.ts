console.log(encodeURIComponent("a +/"), decodeURI("%2F%20%23"), atob(btoa("café")));
const b = new TextEncoder().encode("λ");
console.log([...b], new TextDecoder().decode(b));
const u = new URL("../b?q=a+b", "https://example.org/a/");
console.log(u.pathname, u.searchParams.get("q"));
u.searchParams.append("x", "a&b");
console.log(u.toString());
// > a%20%2B%2F %2F %23 café
// > [206, 187] λ
// > /b a b
// > https://example.org/b?q=a+b&x=a%26b
