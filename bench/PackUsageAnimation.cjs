// Optional. Node 22+. Supply the fresh frame directory from CheckUsageSamples.ps1 and a new .png path.
// Repackages the original compressed WPF frames, retimed for inspection. No screen recording.
const fs = require("node:fs");
const path = require("node:path");
const { crc32, inflateSync } = require("node:zlib");
const assert = require("node:assert/strict");
const [, , src, out] = process.argv;
const n = 138;
const signature = Buffer.from("89504e470d0a1a0a","hex");
function be(...numbers) {
  const bytes = Buffer.alloc(numbers.length * 4);
  numbers.forEach((num,i) => bytes.writeUInt32BE(num, i*4));
  return bytes;
}
function chunk(tag, data) {
  const block = Buffer.concat([Buffer.from(tag), data]);
  return Buffer.concat([be(data.length), block, be(crc32(block))]);
}
function* read(png) {
  assert.deepEqual(png.subarray(0, 8), signature);
  for(let i = 8; i < png.length; ) {
    const end = i + 8 + png.readUInt32BE(i);
    assert.equal(crc32(png.subarray(i+4, end)), png.readUInt32BE(end));
    yield [png.toString("ascii", i+4, i+8), png.subarray(i+8,end)];
    i = end + 4;
  }
}
const chunks = [signature], pixels = [];
let geometry, seq = 0;
for(let i=0; i<n; i++) {
  const parts = [...read(fs.readFileSync(path.join(src, String(i).padStart(3,"0")+".png")))];
  const header = parts.find(([name])=>name === "IHDR")[1];
  if(i===0) {
    geometry = header;
    assert.equal(header.subarray(8).toString("hex"),"0806000000");
    chunks.push(chunk("IHDR", header), chunk("acTL", be(n,0)));
  }
  assert.deepEqual(header, geometry);
  const delay = [19,32,45].includes(i%46) ? 520 : 40;
  chunks.push(chunk("fcTL",Buffer.concat([be(seq++),header.subarray(0,8),be(0,0,(delay<<16)+1000), Buffer.alloc(2)])));
  const data = Buffer.concat(parts.filter(([name])=>name==="IDAT").map(([,data])=>data));
  assert.equal(inflateSync(data).length,(4*header.readUInt32BE(0)+1)*header.readUInt32BE(4));
  pixels.push(data);
  chunks.push(i===0 ? chunk("IDAT",data) : chunk("fdAT",Buffer.concat([be(seq++),data])));
}
chunks.push(chunk("IEND",Buffer.alloc(0)));
const png = Buffer.concat(chunks);
let frame = 0, expected = 0;
for(const [name,data] of read(png)){
  if(name==="fcTL" || name==="fdAT") assert.equal(data.readUInt32BE(0),expected++);
  if(name==="IDAT" || name==="fdAT") assert.deepEqual(data.subarray(name==="IDAT"?0:4),pixels[frame++]);
}
assert.equal(frame,n);
fs.writeFileSync(out,png,{flag:"wx"});
console.log(frame,"verified synthetic WPF frames.",png.length,"bytes.");
