const chunks: string[] = [];
for await (const chunk of process.stdin.setEncoding("utf8")) {
    chunks.push(chunk);
}
for (const line of chunks.join("").split(/\r?\n/)) {
    if (line === "") break;
    console.log(line.toUpperCase());
}
