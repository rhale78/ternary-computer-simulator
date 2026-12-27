import { useEffect } from 'react';
import { Button, classes } from '../design';
import { LESSONS, TRACKS } from './content';
import { LessonPage } from './LessonPage';
import type { Lesson } from './model';
import { loadProgress, nextLesson, openLesson, useLessons, type LessonProgress } from './progress';
import './lessons.css';

export default function LessonsView() {
  const open = useLessons((state) => state.open);
  const step = useLessons((state) => state.step);
  useEffect(() => void loadProgress(), []);
  return open ? <LessonPage lesson={open} step={step} /> : <Overview />;
}

function Overview() {
  const progress = useLessons((state) => state.progress);
  const next = nextLesson(progress);
  const done = LESSONS.filter((lesson) => progress[lesson.id]?.done).length;
  return (
    <div className="lesson on-film">
      <div className="lesson-scroll">
        <div className="lesson-text overview">
          <h2>{done === LESSONS.length ? 'You know this computer now' : 'From a single trit to a running program'}</h2>
          <p>
            {done === 0
              ? 'Short steps on this side, the working machine on the other. Nothing you do here can break it.'
              : `${done} of ${LESSONS.length} lessons done.`}
          </p>
          {next && (
            <Button variant="main" onClick={() => openLesson(next)}>
              {progress[next.id] ? `Go on with “${next.title}”` : `Start “${next.title}”`}
            </Button>
          )}
          {TRACKS.map((track) => (
            <section key={track.id}>
              <h3>{track.title}</h3>
              <p>{track.summary}</p>
              <ol className="track">
                {LESSONS.filter((lesson) => lesson.track === track.id).map((lesson) => (
                  <LessonLine key={lesson.id} lesson={lesson} progress={progress[lesson.id]} />
                ))}
              </ol>
            </section>
          ))}
        </div>
      </div>
    </div>
  );
}

function LessonLine({ lesson, progress }: { lesson: Lesson; progress: LessonProgress | undefined }) {
  const state = progress?.done ? 'Done' : progress ? `Step ${progress.step + 1} of ${lesson.steps.length}` : `${lesson.minutes} min`;
  return (
    <li className={classes(progress?.done && 'is-done', progress && !progress.done && 'is-begun')}>
      <button type="button" onClick={() => openLesson(lesson)}>
        <strong>{lesson.title}</strong>
        <span className="track-state">{state}</span>
        <span className="track-summary">{lesson.summary}</span>
      </button>
    </li>
  );
}
