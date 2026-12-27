// Walks through the lessons on a running server the way a learner would: opens every step, uses "Do it for me" or
// solves the small machine, and reports every task that does not get done and every part that does not exist.
// node tools/lessons.mjs <url> [lesson ids, comma separated] [folder for pictures]
import { chromium } from 'playwright';
import { createServer } from 'vite';

const [url, only = '', pictures] = process.argv.slice(2);
const vite = await createServer({ configFile: false, server: { middlewareMode: true }, appType: 'custom', logLevel: 'error', optimizeDeps: { noDiscovery: true } });
const { LESSONS } = await vite.ssrLoadModule('/src/lessons/content/index.ts');
const { paragraphs, parse } = await vite.ssrLoadModule('/src/lessons/markup.ts');
await vite.close();

const problems = [];
const wanted = only ? only.split(',') : LESSONS.map((lesson) => lesson.id);

/** Does the design have this part? The answer comes from the server, like the circuit view's. */
async function partExists(path) {
  if (path === '') {
    return true;
  }
  let cell = (await (await fetch(`${url}/api/design`)).json()).top;
  for (const name of path.split('/')) {
    const [module] = await (await fetch(`${url}/api/cells?names=${encodeURIComponent(cell)}`)).json();
    const part = module?.instances?.find((instance) => instance.name === name);
    if (!part) {
      return false;
    }
    cell = part.cell;
  }
  return true;
}

const paths = new Set();
for (const lesson of LESSONS) {
  for (const step of lesson.steps) {
    const actions = [...(step.actions ?? []).flatMap((action) => action.run), ...(step.task?.help ?? [])];
    actions.filter((action) => action.do === 'circuit').forEach((action) => paths.add(action.path));
    paragraphs(step.text).flatMap(parse).filter((piece) => piece.kind === 'link').forEach((piece) => paths.add(piece.path));
    if (step.task?.done.when === 'circuit') {
      paths.add(step.task.done.path);
    }
  }
}
for (const path of paths) {
  if (!(await partExists(path))) {
    problems.push(`no such part: ${path}`);
  }
}
console.log(`${paths.size} parts of the circuit are mentioned`);

const browser = await chromium.launch({ channel: 'chrome', headless: true });
try {
  const page = await browser.newPage({ viewport: { width: 1600, height: 900 } });
  page.on('pageerror', (error) => problems.push(`page error: ${error.message}`));
  await page.goto(`${url}/#lessons/lessons,screen`);
  await page.waitForTimeout(1200);
  const reject = page.getByRole('button', { name: 'Reject' });
  if (await reject.count()) {
    await reject.first().click();
  }
  for (const lesson of LESSONS.filter((candidate) => wanted.includes(candidate.id))) {
    const all = page.getByRole('button', { name: 'All lessons' });
    if (await all.count()) {
      await all.click();
    }
    await page.locator('.track button', { hasText: lesson.title }).click();
    await page.locator('.step-trace li button').first().click();
    for (const [index, step] of lesson.steps.entries()) {
      const name = `${lesson.id} ${index + 1} "${step.title}"`;
      await page.locator('.lesson-text h2', { hasText: step.title }).waitFor({ timeout: 4000 });
      const started = Date.now();
      if (step.task) {
        await solve(page, step);
        // The philosophers lock each other out by chance, mostly within ten seconds, but it can take a minute.
        const done = await page.locator('.task.is-done').waitFor({ timeout: 90000 }).then(() => true, () => false);
        console.log(`${done ? 'done  ' : 'OPEN  '} ${name}  ${((Date.now() - started) / 1000).toFixed(1)} s`);
        if (!done) {
          problems.push(`task stays open: ${name}`);
        }
      }
      if (pictures) {
        await page.waitForTimeout(600);
        await page.screenshot({ path: `${pictures}/${lesson.id}-${index + 1}.png` });
      }
      if (step.task?.done.when === 'program' && step.task.done.name === 'EDIT') {
        await page.locator('canvas:visible').last().click();
        await page.keyboard.press('Alt+x');
      }
      for (const action of step.actions ?? []) {
        await page.getByRole('button', { name: action.label }).click();
        await page.waitForTimeout(300);
        if (action.run.some((one) => one.do === 'type')) {
          await leaveProgram(page);
        }
      }
      await page.locator('.lesson-nav button').last().click();
      await page.waitForTimeout(150);
    }
  }
} finally {
  await browser.close();
}

/** Ctrl+C ends whatever the action has started and does nothing at the prompt. */
async function leaveProgram(page) {
  const screen = page.locator('canvas:visible').last();
  await page.waitForTimeout(700);
  await screen.click();
  await page.keyboard.press('Control+c');
  await page.waitForTimeout(400);
}

async function solve(page, step) {
  const widget = step.widget;
  if (widget?.kind === 'quiz') {
    await page.locator('.quiz-answer').nth(widget.answers.findIndex((answer) => answer.right)).click();
  } else if (widget?.kind === 'weights') {
    await set(page, 'Place', widget.trits, widget.goal);
  } else if (widget?.kind === 'adder') {
    await set(page, 'First, place', widget.trits, widget.goal[0]);
    await set(page, 'Second, place', widget.trits, widget.goal[1]);
  } else if (widget?.kind === 'threads') {
    // Taking turns after every instruction leads to all three goals.
    for (let click = 0; click < 20; click++) {
      const button = page.getByRole('button', { name: `Thread ${1 + (click % 2)} goes on` });
      if (await button.isEnabled()) {
        await button.click();
      }
    }
  } else {
    const help = page.locator('.task button');
    // The task may already be done, for example because the view is open.
    if (await help.count()) {
      await help.click({ timeout: 2000 }).catch(() => undefined);
    }
  }
}

async function set(page, prefix, trits, value) {
  let rest = value;
  for (let place = 0; place < trits; place++) {
    const trit = ((((rest + 1) % 3) + 3) % 3) - 1;
    rest = (rest - trit) / 3;
    await page.getByRole('button', { name: `${prefix} worth ${3 ** place}:` }).focus();
    await page.keyboard.press(trit === 1 ? '+' : trit === -1 ? '-' : '0');
  }
}

console.log(problems.length === 0 ? 'No problems.' : problems.join('\n'));
process.exit(problems.length === 0 ? 0 : 1);
