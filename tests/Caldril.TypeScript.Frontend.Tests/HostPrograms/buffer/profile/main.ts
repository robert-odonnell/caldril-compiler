const bytes = new Uint8Array([0x12, 0x34, 0x56, 0x78]);
const packet = new DataView(bytes.buffer);
console.log(packet.getUint16(0, false), packet.getUint16(2, false));
