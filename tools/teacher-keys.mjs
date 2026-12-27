// Which exams and quizzes need a key in teacher-keys/, and which of them have none.
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { join, relative } from 'node:path';

const COURSES = ['docs', 'courses'];

/** All files below a folder, with / between the names, as seen from there. */
export function filesBelow(folder) {
  if (!existsSync(folder)) {
    return [];
  }
  return readdirSync(folder, { withFileTypes: true, recursive: true })
    .filter((one) => one.isFile())
    .map((one) => relative(folder, join(one.parentPath, one.name)).replaceAll('\\', '/'))
    .sort();
}

/** Exams, and quizzes that do not show their answers themselves: course/name without .md. */
export function graded(root) {
  const folder = join(root, ...COURSES);
  return filesBelow(folder).filter((name) => name.endsWith('.md')).filter((name) => {
    const text = readFileSync(join(folder, name), 'utf8');
    return /^\*\*Kind:\*\* Exam\s*$/m.test(text) || (/^\*\*Kind:\*\* Quiz\s*$/m.test(text) && !/^## Answers\s*$/m.test(text));
  }).map((name) => name.slice(0, -3));
}

export function missingKeys(root) {
  return graded(root).filter((name) => {
    const key = join(root, 'teacher-keys', 'courses', `${name}-key.md`);
    return !existsSync(key) || !/^\*\*Kind:\*\* Answer key\s*$/m.test(readFileSync(key, 'utf8'));
  });
}
