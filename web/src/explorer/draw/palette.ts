import { LEVEL_CONFLICT, LEVEL_FLOATING, LEVEL_MINUS, LEVEL_PLUS, LEVEL_ZERO } from '../../net/protocol';

/** Canvas copies of the tokens in design/tokens.css; a canvas cannot read custom properties per frame. */
export const MASK = '#0f3f36';
export const MASK_DEEP = '#092b25';
export const MASK_RAISED = '#17544a';
export const SILK = '#f1f5ef';
export const SILK_DIM = '#a9bdb3';
export const GOLD = '#e0a92e';
export const INK = '#12241f';

/** Index is the level code; one more for a wire whose level is not known yet. */
export const LEVELS: string[] = [];
LEVELS[LEVEL_MINUS] = '#5bb0ff';
LEVELS[LEVEL_ZERO] = '#d5dfd8';
LEVELS[LEVEL_PLUS] = '#ff6b57';
LEVELS[LEVEL_FLOATING] = '#8fa39b';
LEVELS[LEVEL_CONFLICT] = '#ff4fc8';
export const LEVEL_UNKNOWN = 5;
LEVELS[LEVEL_UNKNOWN] = '#7f978c';

/** Thickness by level: the outer levels are thick, 0 is thin, so the picture also works without colour. */
export const WEIGHT: number[] = [1.45, 0.85, 1.45, 0.85, 1.45, 0.85];

/** Ground of a part's inside. Each step down is a little darker, down to bare silicon. */
const GROUNDS = ['#0f3f36', '#0c342d', '#0a2d27', '#092b25', '#08261f', '#07221d'];
export const ground = (depth: number): string => GROUNDS[Math.min(depth, GROUNDS.length - 1)]!;
/** Face of a closed part that lies on that ground. */
const FACES = ['#17544a', '#154a41', '#13433b', '#113f37', '#103931', '#0f342d'];
export const face = (depth: number): string => FACES[Math.min(depth, FACES.length - 1)]!;

export const UI_FONT = '"Saira Variable", system-ui, sans-serif';
export const CODE_FONT = '"Red Hat Mono Variable", ui-monospace, monospace';
