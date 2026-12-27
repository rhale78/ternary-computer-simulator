import { useEffect, useRef } from 'react';
import { COLUMNS, ROWS } from '../screen/feed';
import { GLYPH_HEIGHT, GLYPH_WIDTH, glyphPixels } from '../screen/glyphs';
import { screenCells } from './moments';

const WIDTH = COLUMNS * GLYPH_WIDTH;
const HEIGHT = ROWS * GLYPH_HEIGHT;

/** The text screen of a moment in the font of the machine. The server keeps the characters, not their colours. */
export function MomentPicture({ preview }: { preview: string }) {
  const canvas = useRef<HTMLCanvasElement>(null);
  useEffect(() => {
    const context = canvas.current?.getContext('2d');
    if (!canvas.current || !context) {
      return;
    }
    // Setting the colour of the style and reading it back gives #rrggbb, whatever the style sheet says.
    context.fillStyle = getComputedStyle(canvas.current).color;
    const colour = Number.parseInt(String(context.fillStyle).slice(1), 16);
    const image = context.createImageData(WIDTH, HEIGHT);
    for (const { column, row, code } of screenCells(preview)) {
      glyphPixels(code).forEach((level, i) => {
        const x = column * GLYPH_WIDTH + (i % GLYPH_WIDTH);
        const y = row * GLYPH_HEIGHT + Math.floor(i / GLYPH_WIDTH);
        image.data.set([colour >> 16, (colour >> 8) & 255, colour & 255, (level * 255) / 2], (y * WIDTH + x) * 4);
      });
    }
    context.putImageData(image, 0, 0);
  }, [preview]);
  return <canvas ref={canvas} width={WIDTH} height={HEIGHT} aria-hidden />;
}
