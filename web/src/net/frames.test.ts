import { describe, expect, it } from 'vitest';
import { asInt16, asJson, decodeFrame } from './frames';

function frame(blocks: { type: number; id: number; payload: Uint8Array }[], cycle: number): ArrayBuffer {
  const size = 16 + blocks.reduce((sum, b) => sum + 8 + ((b.payload.length + 7) & ~7), 0);
  const buffer = new ArrayBuffer(size);
  const view = new DataView(buffer);
  new Uint8Array(buffer).set([0x54, 0x52, 0x4e, 0x31]);
  view.setUint32(4, blocks.length, true);
  view.setFloat64(8, cycle, true);
  let position = 16;
  for (const block of blocks) {
    view.setUint8(position, block.type);
    view.setUint16(position + 2, block.id, true);
    view.setUint32(position + 4, block.payload.length, true);
    new Uint8Array(buffer, position + 8).set(block.payload);
    position += 8 + ((block.payload.length + 7) & ~7);
  }
  return buffer;
}

describe('decodeFrame', () => {
  it('finds every block, also after payloads that need padding', () => {
    const json = new TextEncoder().encode('{"running":true}x'.slice(0, 16));
    const numbers = new Uint8Array(new Int16Array([-9841, 0, 9841]).buffer);
    const decoded = decodeFrame(frame([{ type: 6, id: 3, payload: numbers }, { type: 1, id: 0, payload: json }], 123456789012));
    expect(decoded.cycle).toBe(123456789012);
    expect([...asInt16(decoded.blocks[0])]).toEqual([-9841, 0, 9841]);
    expect(decoded.blocks[0].id).toBe(3);
    expect(asJson<{ running: boolean }>(decoded.blocks[1]).running).toBe(true);
  });

  it('rejects other data', () => {
    expect(() => decodeFrame(new ArrayBuffer(32))).toThrow('Not a machine frame');
  });
});
