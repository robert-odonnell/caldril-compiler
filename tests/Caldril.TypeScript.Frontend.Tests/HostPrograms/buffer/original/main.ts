const bytes = Buffer.from([0x12, 0x34, 0x56, 0x78]);
console.log(bytes.readUInt16BE(0), bytes.readUInt16BE(2));
