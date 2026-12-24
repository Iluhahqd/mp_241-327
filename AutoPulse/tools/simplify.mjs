import { MeshoptSimplifier as simp } from 'meshoptimizer';
import fs from 'node:fs';
await simp.ready;
const source = fs.readFileSync(process.argv[2]);
const output = fs.openSync(process.argv[3], 'w');
let offset = source.byteOffset;
while (offset < source.byteOffset + source.length) {
    const [size, count, target] = new Uint32Array(source.buffer, offset, 3);
    offset += 12;
    const v = new Float32Array(source.buffer, offset, size*8);
    offset += v.byteLength;
    let indices = new Uint32Array(source.buffer, offset, count);
    offset += indices.byteLength;
    if (target < count) {
        [indices] = simp.simplifyWithAttributes(indices, v, 8, v, 8,
            [0, 0, 0, .12, .12, .12, .05, .05], null, target, .035, ['Permissive']);
    }
    fs.writeSync(output, new Uint32Array([indices.length]));
    fs.writeSync(output, indices);
}
fs.closeSync(output);
