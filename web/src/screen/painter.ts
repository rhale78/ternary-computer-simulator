import { fitPicture, type Fit } from './fit';
import { PictureBuffer } from './picture';

/** Coloured rim around the picture, in pixels of the machine. */
const BORDER = 3;

export interface PainterOptions {
  scaling: 'auto' | 'whole' | 'fill';
  tube: boolean;
}

/** Puts the picture on a canvas whose pixels are real device pixels. */
export class Painter {
  readonly buffer = new PictureBuffer();
  fit: Fit = { scale: 1, width: 0, height: 0, left: 0, top: 0 };
  private readonly source = document.createElement('canvas');
  private readonly enlarged = document.createElement('canvas');
  private image: ImageData | null = null;
  private space = { width: 0, height: 0 };

  constructor(
    private readonly canvas: HTMLCanvasElement,
    private options: PainterOptions,
  ) {}

  /** The space for the picture in device pixels. */
  resize(width: number, height: number, options: PainterOptions): void {
    this.space = { width, height };
    this.options = options;
    this.arrange();
    this.show();
  }

  draw(picture: Int16Array, blinkOn: boolean): void {
    const { width } = this.buffer;
    if (this.buffer.draw(picture, blinkOn)) {
      if (width !== this.buffer.width || !this.image) {
        this.image = new ImageData(new Uint8ClampedArray(this.buffer.pixels.buffer), this.buffer.width, this.buffer.height);
        this.arrange();
      }
      this.show();
    }
  }

  /** Where a point of the window lies in the picture, from 0 to 1, limited to the picture. */
  locate(clientX: number, clientY: number): { x: number; y: number } {
    const box = this.canvas.getBoundingClientRect();
    const share = (at: number, size: number, pixels: number): number => Math.max(0, Math.min(0.99999, ((at / size) * (pixels + 2 * BORDER) - BORDER) / pixels));
    return { x: share(clientX - box.left, box.width, this.buffer.width), y: share(clientY - box.top, box.height, this.buffer.height) };
  }

  /** The opposite of locate: a rectangle of the picture as offsets inside the canvas, in CSS pixels. */
  area(x: number, y: number, width: number, height: number): { left: number; top: number; width: number; height: number } {
    const scale = this.fit.scale / devicePixelRatio;
    return { left: (x + BORDER) * scale, top: (y + BORDER) * scale, width: width * scale, height: height * scale };
  }

  private arrange(): void {
    this.fit = fitPicture(this.space.width, this.space.height, this.buffer.width + 2 * BORDER, this.buffer.height + 2 * BORDER, this.options.scaling);
    const { width, height, left, top } = this.fit;
    this.canvas.width = Math.max(1, width);
    this.canvas.height = Math.max(1, height);
    const { style } = this.canvas;
    style.width = `${width / devicePixelRatio}px`;
    style.height = `${height / devicePixelRatio}px`;
    style.left = `${left / devicePixelRatio}px`;
    style.top = `${top / devicePixelRatio}px`;
    // The glass of the tube lies on the picture only, with one scan line per line of the machine.
    const glass = this.canvas.parentElement?.style;
    glass?.setProperty('--glass-left', style.left);
    glass?.setProperty('--glass-top', style.top);
    glass?.setProperty('--glass-width', style.width);
    glass?.setProperty('--glass-height', style.height);
    glass?.setProperty('--glass-line', `${Math.max(2 / devicePixelRatio, this.fit.scale / devicePixelRatio)}px`);
  }

  private show(): void {
    const context = this.canvas.getContext('2d', { alpha: false });
    if (!context || !this.image || this.fit.width === 0) {
      return;
    }
    const { source, enlarged } = this;
    const width = this.buffer.width + 2 * BORDER;
    const height = this.buffer.height + 2 * BORDER;
    if (source.width !== width || source.height !== height) {
      source.width = width;
      source.height = height;
    }
    const pen = source.getContext('2d', { alpha: false });
    if (!pen) {
      return;
    }
    const { border } = this.buffer;
    pen.fillStyle = `rgb(${border & 255} ${(border >> 8) & 255} ${(border >> 16) & 255})`;
    pen.fillRect(0, 0, width, height);
    pen.putImageData(this.image, BORDER, BORDER);

    const { scale } = this.fit;
    if (Number.isInteger(scale)) {
      context.imageSmoothingEnabled = false;
      context.drawImage(source, 0, 0, this.canvas.width, this.canvas.height);
    } else {
      // Enlarge with hard edges past the wanted size, then shrink smoothly: only the borders between pixels get soft.
      const factor = Math.max(1, Math.ceil(scale));
      if (enlarged.width !== width * factor || enlarged.height !== height * factor) {
        enlarged.width = width * factor;
        enlarged.height = height * factor;
      }
      const large = enlarged.getContext('2d', { alpha: false });
      if (large) {
        large.imageSmoothingEnabled = false;
        large.drawImage(source, 0, 0, enlarged.width, enlarged.height);
        context.imageSmoothingEnabled = true;
        context.imageSmoothingQuality = 'high';
        context.drawImage(enlarged, 0, 0, this.canvas.width, this.canvas.height);
      }
    }
    if (this.options.tube) {
      // Light that spills over from bright pixels.
      context.save();
      context.globalCompositeOperation = 'lighter';
      context.globalAlpha = 0.45;
      context.filter = `blur(${Math.max(1, scale * 1.6)}px)`;
      context.drawImage(source, 0, 0, this.canvas.width, this.canvas.height);
      context.restore();
    }
  }
}
