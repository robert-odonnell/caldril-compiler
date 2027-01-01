const response = await fetch("https://example.com/");
if (!response.ok) throw new Error(`HTTP ${response.status}`);
console.log(await response.text());
