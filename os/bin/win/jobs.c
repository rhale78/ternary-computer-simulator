/* jobs.c - long work with files, done by a second thread, so that no window has to wait for it (since 2026-12-26).

   The work waits in a queue, and one thread after the other does one piece of it. Such a thread draws nothing and touches no
   window: it only calls the functions of work.c. WIN looks a few times a second how far it is, and tells the windows of
   Files. So the two share nothing but the few variables marked volatile. */
#include "win.h"
#include <thread.h>

#define MOST_JOBS 9
#define STACK     9000                 /* folders in folders: copy_tree() calls itself */
#define QUIET     200                  /* milliseconds: what is done sooner is not worth a word */

static struct job jobs[MOST_JOBS];     /* the first one is being done */
static int count;
static int thread;
static int started_at;
static int told;                       /* the user sees how far it is */
static volatile int over;              /* the thread says: done ... */
static volatile int result;            /* ... with this result */
static volatile int stopping;          /* we say: stop */
static volatile int trytes;            /* copied so far */
static volatile int files;             /* finished so far */

/* For work.c, now and then: this much more is done. Shall it go on? */
int job_goes_on(int more_trytes, int more_files)
{
    trytes += more_trytes;
    files += more_files;
    return !stopping;
}

static int work(void *argument)
{
    struct job *j = argument;
    int r = 0;
    if (j->what != J_DELETE) {
        r = j->folder ? copy_tree(j->from, j->to) : copy_file(j->from, j->to);
    }
    if (r >= 0 && j->what != J_COPY) {     /* when it is stopped in between, a part of the old folder is still there */
        r = j->folder ? delete_tree(j->from) : dos_delete(j->from);
    }
    result = r;
    over = 1;
    return 0;
}

static void start(void)
{
    if (count == 0) {
        return;
    }
    over = result = stopping = trytes = files = told = 0;
    started_at = dos_millis();
    thread = thread_start_with(work, &jobs[0], STACK);
    if (thread < 0) {
        work(&jobs[0]);                /* no room for a thread: then the others have to wait after all */
    }
}

/* 0: too much is waiting already. `size` is that of a file. */
int job_add(int what, int folder, int size, const char *from, const char *to)
{
    struct job *j = &jobs[count];
    if (count == MOST_JOBS) {
        return 0;
    }
    j->what = what;
    j->folder = folder;
    j->size = size;
    strlcpy(j->from, from, PATH_MAX);
    strlcpy(j->to, to, PATH_MAX);
    if (count++ == 0) {
        start();
    }
    return 1;
}

int jobs_busy(void)
{
    return count;
}

/* Will there be a file of this name when the work is done? */
int job_makes(const char *path)
{
    for (int i = 0; i < count; i++) {
        if (stricmp(jobs[i].to, path) == 0) {
            return 1;
        }
    }
    return 0;
}

/* Gives up what is being done and what waits. A file that is half copied goes away again. */
void jobs_stop(void)
{
    if (count) {
        stopping = 1;
        count = 1;
    }
}

/* WIN ends: waits until the thread has put everything in order. */
void jobs_end(void)
{
    jobs_stop();
    if (count && thread >= 0) {
        thread_join(thread);
    }
    count = 0;
}

/* What is going on, for the last row of Files. 0: nothing worth a word. */
int job_text(char *to, int size)
{
    struct job *j = &jobs[0];
    const char *name = path_name(j->what == J_DELETE ? j->from : j->to);
    const char *verb = j->what == J_DELETE ? "Deleting" : j->what == J_MOVE ? "Moving" : "Copying";
    if (count == 0 || !told) {
        return 0;
    }
    if (stopping) {
        snprintf(to, size, "Stopping%s", "\u{2026}");
    } else if (j->folder) {
        snprintf(to, size, "%s %s: %d %s. Esc stops it.", verb, name, files, files == 1 ? "file" : "files");
    } else {
        snprintf(to, size, "%s %s: %d%%. Esc stops it.", verb, name, j->size > 0 ? trytes / (j->size / 100 + 1) : 0);
    }
    return 1;
}

/* Called whenever WIN has nothing else to do. Returns the milliseconds until the next look. The lists of Files may change by
   this, so it has to wait while a question is open that may be about one of their files. */
int jobs_look(void)
{
    struct job done;
    int r;
    if (count == 0) {
        return 1000;
    }
    if (!over) {
        if (dos_millis() - started_at >= QUIET) {
            told = 1;
            files_progress();
        }
        return told ? QUIET : 30;
    }
    if (windows_held() || dialog_on_top()) {
        return 50;
    }
    if (thread >= 0) {
        thread_join(thread);
    }
    done = jobs[0];
    r = result;
    count--;
    memmove(jobs, jobs + 1, count * sizeof(struct job));
    start();
    files_again(r >= 0 && done.what != J_DELETE ? done.to : NULL);
    if (r < 0 && r != E_INTR) {
        problem(done.what == J_DELETE ? done.from : done.to, r);
    }
    return 0;
}
