// Icons (32 x 32), small pictures for lists (at most 18 x 12) and mouse pointers (at most 16 x 18), all drawn for WIN.
// The colours are the numbers -13 to 13 of fine graphics; null shows what is behind. The names below are those of win.h.

const K = -13, NAVY = -12, BLUE = -11, FOREST = -10, PINE = -9, FACE = -8, GREEN = -7, SHADE = -6, CYAN = -5, WINE = -4;
const MAGENTA = 7, TITLE = -2, OLIVE = -1, GREY = 0, SKY = 1, SOFT = 10, LIME = 3, ICE = 4, RED = 5, ORANGE = 8, ROSE = 9, YELLOW = 11, CREAM = 12, W = 13;

function canvas(width, height, draw) {
  const rows = Array.from({ length: height }, () => Array(width).fill(null));
  const put = (x, y, c) => { if (x >= 0 && x < width && y >= 0 && y < height) rows[y][x] = c; };
  const g = {
    put,
    fill(x, y, w, h, c) { for (let j = 0; j < h; j++) for (let i = 0; i < w; i++) put(x + i, y + j, c); return g; },
    box(x, y, w, h, c) { return g.fill(x, y, w, 1, c).fill(x, y + h - 1, w, 1, c).fill(x, y, 1, h, c).fill(x + w - 1, y, 1, h, c); },
    // a raised plate: light above and on the left, shade below and on the right, a black line around
    plate(x, y, w, h, face, light = W, shade = SHADE) {
      return g.fill(x, y, w, h, face).fill(x + 1, y + 1, w - 2, 1, light).fill(x + 1, y + 1, 1, h - 2, light)
        .fill(x + 1, y + h - 2, w - 2, 1, shade).fill(x + w - 2, y + 1, 1, h - 2, shade).box(x, y, w, h, K);
    },
    line(x1, y1, x2, y2, c) {
      const n = Math.max(Math.abs(x2 - x1), Math.abs(y2 - y1)) || 1;
      for (let i = 0; i <= n; i++) put(Math.round(x1 + ((x2 - x1) * i) / n), Math.round(y1 + ((y2 - y1) * i) / n), c);
      return g;
    },
    disc(cx, cy, rx, ry, c, edge = null) {
      const inside = (x, y) => ((x - cx) / (rx + 0.3)) ** 2 + ((y - cy) / (ry + 0.3)) ** 2 <= 1;
      for (let y = 0; y < height; y++) for (let x = 0; x < width; x++) {
        if (!inside(x, y)) continue;
        const border = edge !== null && !(inside(x - 1, y) && inside(x + 1, y) && inside(x, y - 1) && inside(x, y + 1));
        put(x, y, border ? edge : c);
      }
      return g;
    },
    // only the outline of a disc: what is inside stays
    ring(cx, cy, rx, ry, c) {
      const inside = (x, y) => ((x - cx) / (rx + 0.3)) ** 2 + ((y - cy) / (ry + 0.3)) ** 2 <= 1;
      for (let y = 0; y < height; y++) for (let x = 0; x < width; x++) {
        if (inside(x, y) && !(inside(x - 1, y) && inside(x + 1, y) && inside(x, y - 1) && inside(x, y + 1))) put(x, y, c);
      }
      return g;
    },
    shape(points, c, edge = null) {
      for (let y = 0; y < height; y++) for (let x = 0; x < width; x++) {
        let odd = false;
        points.forEach(([x1, y1], i) => {
          const [x2, y2] = points[(i + 1) % points.length];
          if (y1 > y !== y2 > y && x < ((x2 - x1) * (y - y1)) / (y2 - y1) + x1) odd = !odd;
        });
        if (odd) put(x, y, c);
      }
      if (edge !== null) points.forEach(([x1, y1], i) => g.line(x1, y1, ...points[(i + 1) % points.length], edge));
      return g;
    },
    art(x, y, lines, colours) { lines.forEach((line, j) => [...line].forEach((mark, i) => { if (mark in colours) put(x + i, y + j, colours[mark]); })); return g; },
  };
  draw(g);
  return rows;
}
const icon = (draw) => canvas(32, 32, draw);

const sheet = (g, x, y, w, h) => { // a page with a turned corner
  g.fill(x, y, w, h, W).box(x, y, w, h, K);
  for (let i = 0; i < 6; i++) g.fill(x + w - 6 + i, y, 6 - i, i, null);
  for (let i = 0; i < 6; i++) g.fill(x + w - 6, y + i, i + 1, 1, FACE).put(x + w - 6 + i, y + i, K);
  g.fill(x + w - 6, y, 1, 6, K).fill(x + w - 6, y + 5, 6, 1, K);
  for (let i = 0; i < 6; i++) for (let j = 0; j < i; j++) g.put(x + w - 6 + i, y + j, null);
};
const wall = (g, title) => g.plate(1, 3, 30, 26, FACE).fill(3, 5, 26, 4, title).fill(26, 6, 2, 2, W);

export const icons = {
  programs: icon((g) => {
    wall(g, TITLE).fill(3, 10, 26, 17, W).box(3, 10, 26, 17, SHADE);
    [[6, 13, RED], [14, 13, YELLOW], [22, 13, BLUE], [6, 20, GREEN], [14, 20, ORANGE], [22, 20, PINE]].forEach(([x, y, c]) => g.fill(x, y, 5, 4, c).box(x, y, 5, 4, K));
  }),
  files: icon((g) => {
    g.plate(5, 1, 22, 29, OLIVE, YELLOW, WINE);
    [4, 12, 20].forEach((y) => g.plate(7, y, 18, 8, ORANGE, CREAM, OLIVE).fill(12, y + 2, 8, 3, W).box(12, y + 2, 8, 3, K).fill(14, y + 6, 4, 1, K));
    g.fill(7, 30, 4, 1, K).fill(21, 30, 4, 1, K);
  }),
  notes: icon((g) => {
    g.fill(4, 4, 21, 26, SHADE).plate(3, 3, 21, 26, CREAM, W, GREY);
    for (let x = 5; x < 23; x += 3) g.fill(x, 1, 1, 4, K).fill(x + 1, 1, 1, 4, W);
    for (let y = 9; y < 26; y += 3) g.fill(6, y, y === 24 ? 8 : 15, 1, SKY);
    g.shape([[28, 9], [31, 12], [19, 25], [15, 27], [16, 22]], YELLOW, K).shape([[16, 22], [19, 25], [15, 27]], ROSE, K).line(27, 11, 18, 21, W);
    g.fill(28, 8, 3, 3, RED).put(15, 27, K);
  }),
  calc: icon((g) => {
    g.plate(5, 1, 22, 30, GREY, W, SHADE).fill(8, 4, 16, 6, FOREST).box(8, 4, 16, 6, K);
    g.fill(20, 5, 1, 4, LIME).fill(17, 5, 1, 4, LIME).fill(16, 5, 3, 1, LIME).fill(12, 6, 3, 1, LIME);
    [12, 16, 20, 24].forEach((y, j) => [8, 12, 16, 20].forEach((x, i) => g.fill(x, y, 3, 3, i === 3 ? RED : j === 3 ? BLUE : W).fill(x + 1, y + 2, 3, 1, K).fill(x + 3, y + 1, 1, 2, K)));
  }),
  paint: icon((g) => {
    g.disc(14, 18, 13, 10, CREAM, K).disc(18, 24, 3, 2, null, K);
    [[7, 14, RED], [13, 12, YELLOW], [20, 13, GREEN], [5, 20, BLUE], [10, 24, MAGENTA]].forEach(([x, y, c]) => g.disc(x, y, 2, 2, c, K));
    g.shape([[29, 1], [31, 3], [21, 17], [18, 15]], ORANGE, K).shape([[18, 15], [21, 17], [18, 20], [14, 21]], K, K).line(28, 4, 21, 13, YELLOW);
  }),
  clock: icon((g) => {
    g.disc(16, 16, 14, 14, SHADE).disc(15, 15, 14, 14, TITLE, K).disc(15, 15, 11, 11, W, K);
    [[15, 6], [24, 15], [15, 24], [6, 15]].forEach(([x, y]) => g.fill(x - (y === 15 ? 1 : 0), y - (x === 15 ? 1 : 0), y === 15 ? 2 : 1, x === 15 ? 2 : 1, K));
    g.line(15, 15, 15, 8, K).line(16, 15, 16, 8, K).line(15, 15, 20, 19, RED).line(15, 16, 20, 20, RED).fill(14, 14, 3, 3, K);
  }),
  terminal: icon((g) => {
    g.plate(2, 2, 28, 22, FACE).fill(5, 5, 22, 15, K).box(5, 5, 22, 15, SHADE).plate(8, 23, 16, 4, GREY).plate(4, 26, 24, 5, FACE);
    g.line(8, 8, 11, 11, LIME).line(11, 11, 8, 14, LIME).fill(13, 15, 5, 1, LIME).fill(25, 21, 2, 1, RED);
  }),
  system: icon((g) => {
    for (let i = 7; i < 26; i += 4) g.fill(i, 1, 2, 30, GREY).fill(i + 1, 1, 1, 30, SHADE).fill(1, i, 30, 2, GREY).fill(1, i + 1, 30, 1, SHADE);
    g.plate(5, 5, 22, 22, PINE, CYAN, NAVY).fill(10, 10, 12, 12, K).box(10, 10, 12, 12, SHADE);
    g.fill(12, 15, 2, 1, BLUE).fill(16, 13, 1, 5, W).fill(19, 15, 2, 1, RED).fill(20, 14, 0, 3, RED);
  }),
  colours: icon((g) => {
    g.plate(2, 2, 28, 28, FACE);
    const all = [RED, ORANGE, YELLOW, GREEN, CYAN, BLUE, MAGENTA, W, K];
    all.forEach((c, i) => g.fill(5 + (i % 3) * 8, 5 + Math.floor(i / 3) * 8, 6, 6, c).box(5 + (i % 3) * 8, 5 + Math.floor(i / 3) * 8, 6, 6, K));
  }),
  diag: icon((g) => {
    g.plate(2, 3, 25, 21, FACE).fill(5, 6, 19, 15, FOREST).box(5, 6, 19, 15, SHADE);
    [[6, 14, 10, 14], [10, 14, 12, 9], [12, 9, 15, 19], [15, 19, 17, 12], [17, 12, 18, 14], [18, 14, 22, 14]].forEach(([a, b, c, d]) => g.line(a, b, c, d, LIME));
    g.disc(22, 22, 7, 7, W, K).line(18, 22, 21, 25, PINE).line(18, 23, 21, 26, PINE).line(21, 25, 26, 18, PINE).line(21, 26, 26, 19, PINE);
  }),
  program: icon((g) => {
    wall(g, SHADE).fill(3, 10, 26, 17, K);
    g.line(6, 13, 8, 15, W).line(8, 15, 6, 17, W).fill(10, 18, 5, 1, W).fill(6, 21, 12, 1, SHADE).fill(6, 24, 8, 1, SHADE);
  }),
  sample: icon((g) => {
    sheet(g, 5, 1, 22, 30);
    g.fill(8, 9, 9, 1, BLUE).fill(10, 12, 12, 1, SHADE).fill(10, 15, 10, 1, SHADE).fill(12, 18, 11, 1, GREEN).fill(10, 21, 8, 1, SHADE).fill(8, 24, 3, 1, BLUE);
  }),
  question: icon((g) => {
    g.disc(15, 15, 14, 14, TITLE, K);
    g.art(10, 6, ['..######..', '.########.', '###....###', '##......##', '.......###', '......###.', '....####..', '....###...', '....##....', '....##....', '..........', '..........', '....###...', '....###...', '....###...'], { '#': W });
  }),
  notice: icon((g) => {
    g.disc(15, 15, 14, 14, PINE, K).fill(14, 6, 4, 4, W).fill(12, 12, 6, 2, W).fill(14, 12, 4, 11, W).fill(12, 22, 8, 2, W);
  }),
  warning: icon((g) => {
    g.shape([[15, 1], [16, 1], [31, 29], [0, 29]], YELLOW, K).fill(1, 29, 30, 1, K).fill(14, 10, 4, 10, K).fill(15, 20, 2, 2, K).fill(14, 24, 4, 3, K);
  }),
  problem: icon((g) => {
    g.shape([[9, 1], [22, 1], [30, 9], [30, 22], [22, 30], [9, 30], [1, 22], [1, 9]], RED, K);
    for (let i = 0; i < 4; i++) g.line(8 + i, 8, 20 + i, 23, W).line(20 + i, 8, 8 + i, 23, W);
  }),
  // programs with windows (gui.h), in the order of the table in manager.c
  calendar: icon((g) => {
    g.fill(4, 6, 26, 25, SHADE).fill(3, 4, 26, 26, W).box(3, 4, 26, 26, K).fill(4, 5, 24, 6, RED).fill(4, 11, 24, 1, K);
    [8, 15, 22].forEach((x) => g.fill(x, 1, 3, 6, K).fill(x + 1, 2, 1, 4, W));
    for (let y = 14; y < 27; y += 5) for (let x = 6; x < 26; x += 5) g.fill(x, y, 3, 3, SHADE);
    g.fill(15, 18, 5, 5, YELLOW).box(15, 18, 5, 5, K);
  }),
  cards: icon((g) => {
    g.fill(8, 2, 22, 16, SKY).box(8, 2, 22, 16, K).fill(5, 7, 22, 16, ICE).box(5, 7, 22, 16, K).fill(2, 12, 23, 17, W).box(2, 12, 23, 17, K);
    g.fill(3, 13, 21, 3, ORANGE).fill(3, 16, 21, 1, K).fill(5, 19, 5, 1, SHADE).fill(12, 19, 10, 1, K).fill(5, 22, 5, 1, SHADE).fill(12, 22, 8, 1, K).fill(5, 25, 5, 1, SHADE).fill(12, 25, 9, 1, K);
  }),
  charmap: icon((g) => {
    g.plate(2, 2, 28, 28, W, W, SOFT).fill(11, 3, 1, 26, SHADE).fill(20, 3, 1, 26, SHADE).fill(3, 11, 26, 1, SHADE).fill(3, 20, 26, 1, SHADE).fill(12, 12, 8, 8, NAVY);
    g.art(4, 5, ['.##', '#..#', '####', '#..#', '#..#'], { '#': K }).art(13, 5, ['###', '#..#', '###', '#..#', '###'], { '#': K }).art(22, 5, ['.###', '#', '#', '#', '.###'], { '#': K });
    g.art(13, 14, ['.###', '#', '###', '#', '.###'], { '#': W }).art(4, 14, ['#..#', '.', '#..#', '#..#', '.###'], { '#': K }).art(22, 14, ['.#', '###', '.#', '.', '###'], { '#': K });
    g.art(4, 23, ['..#', '.##', '#####', '.##', '..#'], { '#': K }).art(13, 23, ['#####', '.....', '#####'], { '#': K }).art(22, 23, ['..#', '.###', '#####', '.###', '..#'], { '#': RED });
  }),
  chart: icon((g) => {
    g.fill(3, 3, 27, 27, SHADE).fill(2, 2, 27, 27, W).box(2, 2, 27, 27, K).fill(6, 5, 1, 21, K).fill(6, 25, 20, 1, K);
    [[9, 15, RED], [14, 10, BLUE], [19, 18, YELLOW]].forEach(([x, y, c]) => g.fill(x, y, 4, 25 - y, c).box(x, y, 4, 26 - y, K));
    g.line(9, 12, 15, 6, FOREST).line(15, 6, 21, 13, FOREST).line(21, 13, 26, 7, FOREST);
  }),
  logic: icon((g) => {
    g.fill(1, 8, 11, 2, RED).fill(1, 22, 11, 2, BLUE).fill(22, 15, 9, 2, SHADE);
    g.shape([[10, 3], [18, 3], [24, 9], [26, 16], [24, 23], [18, 29], [10, 29]], YELLOW, K).fill(13, 15, 7, 2, K).fill(15, 13, 3, 6, K);
  }),
  music: icon((g) => {
    for (let y = 6; y < 27; y += 5) g.fill(1, y, 30, 1, SHADE);
    g.disc(9, 25, 4, 3, K).disc(22, 22, 4, 3, K).fill(12, 6, 2, 20, K).fill(25, 3, 2, 20, K).shape([[12, 5], [27, 2], [27, 7], [12, 10]], K);
  }),
  tasks: icon((g) => {
    g.fill(5, 4, 24, 27, SHADE).plate(3, 3, 24, 27, CREAM, W, GREY).plate(10, 1, 10, 5, FACE);
    [[9, GREEN], [16, YELLOW], [23, W]].forEach(([y, c]) => g.fill(6, y, 5, 5, c).box(6, y, 5, 5, K).fill(13, y + 2, 11, 1, K));
  }),
  view: icon((g) => {
    g.fill(2, 4, 28, 22, ORANGE).box(2, 4, 28, 22, K).fill(5, 7, 22, 16, SKY).box(5, 7, 22, 16, K).disc(21, 11, 2, 2, YELLOW);
    g.shape([[6, 22], [12, 12], [18, 22]], FOREST).shape([[13, 22], [19, 15], [26, 22]], GREEN).disc(23, 23, 5, 5, ICE, K).line(27, 27, 30, 30, K).line(26, 27, 29, 30, K).line(27, 26, 30, 29, K);
  }),
  // a globe with its lines
  web: icon((g) => {
    g.disc(16, 16, 13, 13, SKY, K);
    g.shape([[7, 8], [14, 6], [17, 10], [12, 15], [9, 14]], GREEN).shape([[18, 15], [25, 13], [26, 19], [20, 25], [17, 20]], GREEN);
    g.ring(16, 16, 6, 13, NAVY).line(16, 4, 16, 28, NAVY).line(4, 16, 28, 16, NAVY).line(6, 10, 26, 10, NAVY).line(6, 22, 26, 22, NAVY);
    g.ring(16, 16, 13, 13, K);
  }),
};

const pointer = (lines, map = { '#': K, o: W, s: SHADE }) => canvas(Math.max(...lines.map((l) => l.length)), 18, (g) => g.art(0, 0, lines, map));

export const small = {
  folder: canvas(18, 12, (g) => {
    g.fill(2, 1, 6, 2, ORANGE).box(1, 1, 7, 3, K).fill(1, 3, 14, 8, YELLOW).box(1, 3, 14, 8, K).fill(2, 4, 12, 1, CREAM);
  }),
  text: canvas(18, 12, (g) => {
    g.fill(3, 0, 10, 12, W).box(3, 0, 10, 12, K).fill(5, 3, 6, 1, SHADE).fill(5, 5, 6, 1, SHADE).fill(5, 7, 6, 1, SHADE).fill(5, 9, 4, 1, SHADE);
  }),
  program: canvas(18, 12, (g) => {
    g.fill(1, 1, 14, 10, W).box(1, 1, 14, 10, K).fill(2, 2, 12, 2, TITLE).fill(2, 4, 12, 1, K);
  }),
  data: canvas(18, 12, (g) => {
    g.fill(3, 0, 10, 12, FACE).box(3, 0, 10, 12, K).fill(5, 3, 2, 2, K).fill(9, 3, 2, 2, K).fill(5, 7, 2, 2, K).fill(9, 7, 2, 2, K);
  }),
  picture: canvas(18, 12, (g) => {
    g.fill(1, 0, 14, 12, W).box(1, 0, 14, 12, K).fill(3, 2, 10, 8, SKY).shape([[3, 10], [6, 5], [9, 10]], GREEN).shape([[7, 10], [10, 6], [13, 10]], FOREST).fill(10, 3, 2, 2, YELLOW);
  }),
  up: canvas(18, 12, (g) => {
    g.art(2, 1, ['....#.......', '...###......', '..#####.....', '.#######....', '...###......', '...###......', '...#########', '...#########', '....########'], { '#': TITLE });
  }),
  // the tools of the paint program
  brush: canvas(18, 12, (g) => {
    g.line(14, 0, 8, 6, WINE).line(15, 1, 9, 7, ORANGE).line(15, 0, 8, 7, ORANGE).shape([[8, 6], [10, 8], [6, 11], [2, 11], [4, 9]], K);
  }),
  line: canvas(18, 12, (g) => { g.line(3, 10, 14, 1, K); }),
  box: canvas(18, 12, (g) => { g.box(3, 1, 12, 10, K); }),
  block: canvas(18, 12, (g) => { g.fill(3, 1, 12, 10, SKY).box(3, 1, 12, 10, K); }),
  ellipse: canvas(18, 12, (g) => { g.disc(9, 5.5, 6, 5, null, K); }),
  disc: canvas(18, 12, (g) => { g.disc(9, 5.5, 6, 5, SKY, K); }),
  pour: canvas(18, 12, (g) => {
    g.shape([[8, 1], [13, 6], [8, 11], [3, 6]], K).shape([[8, 3], [11, 6], [5, 6]], W).shape([[5, 6], [11, 6], [8, 9]], RED).fill(14, 6, 2, 5, RED).fill(8, 0, 1, 3, K);
  }),
  rubber: canvas(18, 12, (g) => {
    g.shape([[6, 2], [16, 2], [12, 9], [2, 9]], K).shape([[7, 3], [14, 3], [11, 8], [4, 8]], ROSE).shape([[7, 3], [9, 3], [6, 8], [4, 8]], W);
  }),
};

export const pointers = {
  arrow: pointer([
    '#', '##', '#o#', '#oo#', '#ooo#', '#oooo#', '#ooooo#', '#oooooo#', '#ooooooo#', '#oooooooo#', '#ooooo#####', '#oo#oo#', '#o##oo#', '##..#oo#', '#...#oo#', '.....#oo#', '.....#oo#', '......##']),
  beam: pointer([
    '.', 'oooo.oooo', 'o###o###o', 'oooo#oooo', '...o#o', '...o#o', '...o#o', '...o#o', '...o#o', '...o#o', '...o#o', '...o#o', '...o#o', '...o#o', 'oooo#oooo', 'o###o###o', 'oooo.oooo']),
  wait: pointer([
    '#############', '#ooooooooooo#', '#############', '.#ooooooooo#', '.#ooooooooo#', '.#ososososo#', '..#ososoos#', '...#ososo#', '....#oso#', '....#oso#', '...#oosoo#', '..#ooosooo#', '.#ooososooo#', '.#oososososo#'.slice(0, 12), '.#osososoos#', '#############', '#ooooooooooo#', '#############']),
  cross: pointer([
    '.', '......o', '.....o#o', '.....o#o', '.....o#o', '.....o#o', '.ooooo#ooooo', 'o#####.#####o', '.ooooo#ooooo', '.....o#o', '.....o#o', '.....o#o', '.....o#o', '......o']),
  across: pointer([
    '.', '.', '.', '...oo.....oo', '..o#o.....o#o', '.o##ooooooo##o', 'o#############o', '.o##ooooooo##o', '..o#o.....o#o', '...oo.....oo']),
  down: pointer([
    '......o', '.....o#o', '....o###o', '...o#####o', '...ooo#ooo', '.....o#o', '.....o#o', '.....o#o', '.....o#o', '.....o#o', '...ooo#ooo', '...o#####o', '....o###o', '.....o#o', '......o']),
  corner: pointer([
    'ooooooo', 'o#####o', 'o####o', 'o###o', 'o####o', 'o#oo##o', 'oo..o##o..oo', '.....o##oo#o', '......o####o', '.......o###o', '......o####o', '.....o#####o', '.....ooooooo']),
};
