/** Reading of binary frames. The layout is described in protocol.ts. */

export interface Block {
  type: number;
  id: number;
  buffer: ArrayBuffer;
  offset: number;
  length: number;
}

export interface Frame {
  cycle: number;
  blocks: Block[];
}

const FRAME_HEADER = 16;
const BLOCK_HEADER = 8;
const text = new TextDecoder();

export function decodeFrame(buffer: ArrayBuffer): Frame {
  const view = new DataView(buffer);
  if (buffer.byteLength < FRAME_HEADER || view.getUint32(0, false) !== 0x54524e31) {
    throw new Error('Not a machine frame.');
  }
  const count = view.getUint32(4, true);
  const blocks: Block[] = [];
  let position = FRAME_HEADER;
  for (let i = 0; i < count; i++) {
    const length = view.getUint32(position + 4, true);
    const offset = position + BLOCK_HEADER;
    if (offset + length > buffer.byteLength) {
      throw new Error(`Block ${i} runs past the end of the frame.`);
    }
    blocks.push({ type: view.getUint8(position), id: view.getUint16(position + 2, true), buffer, offset, length });
    position = offset + ((length + 7) & ~7);
  }
  return { cycle: view.getFloat64(8, true), blocks };
}

export const asBytes = (block: Block): Uint8Array => new Uint8Array(block.buffer, block.offset, block.length);
export const asInt16 = (block: Block): Int16Array => new Int16Array(block.buffer, block.offset, block.length >> 1);
export const asFloat32 = (block: Block): Float32Array => new Float32Array(block.buffer, block.offset, block.length >> 2);
export const asJson = <T>(block: Block): T => JSON.parse(text.decode(asBytes(block))) as T;
