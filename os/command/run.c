/* run.c - takes a command line apart and runs it.

   A line is made of jobs, separated by & ; a job is made of stages, separated by | ; a stage is a command with
   its redirections. A job followed by & runs in the background. All stages of a job run at the same time, joined
   by pipes: TernDOS can do that, so no temporary files are needed as in DOS. */
#include "shell.h"

struct builtin builtins[] = {
    { "CALL", do_call },   { "CD", do_cd },       { "CHDIR", do_cd },    { "CLS", do_cls },
    { "COPY", do_copy },   { "DATE", do_date },   { "DEL", do_del },     { "DIR", do_dir },
    { "ECHO", do_echo },   { "ERASE", do_del },   { "EXIT", do_exit },   { "FOR", do_for },
    { "GOTO", do_goto },   { "HELP", do_help },   { "IF", do_if },       { "KILL", do_kill },
    { "MD", do_md },       { "MKDIR", do_md },    { "PATH", do_path },   { "PAUSE", do_pause },
    { "PROMPT", do_prompt }, { "RD", do_rd },     { "REM", do_rem },     { "REN", do_ren },
    { "RENAME", do_ren },  { "RMDIR", do_rd },    { "SET", do_set },     { "SHIFT", do_shift },
    { "TIME", do_time },   { "TYPE", do_type },   { "VER", do_ver },     { "VOL", do_vol },
    { NULL, NULL }
};

#define MAX_STAGES 9
#define MAX_JOBS   18

/* One command of a pipe line. The names are "" when the stream is not redirected. */
struct stage {
    char *text;
    char input[PATH_MAX];
    char output[PATH_MAX];
    char errors[PATH_MAX];
    int  append[3];                        /* >> instead of > , for each of the three */
};

struct job {
    int  pid;
    char name[18];
};

static struct job jobs[MAX_JOBS];          /* background programs we have not reported yet */

/* --- small text helpers --- */

char *skip_blanks(const char *s)
{
    while (isspace(*s)) {
        s++;
    }
    return (char *)s;
}

/* Copies the next word. Quotes keep spaces together and are taken off. */
char *next_word(char *s, char *word, int size)
{
    int quoted = 0;
    s = skip_blanks(s);
    while (*s && (quoted || !isspace(*s))) {
        if (*s == '"') {
            quoted = !quoted;
        } else if (size > 1) {
            *word++ = *s;
            size--;
        }
        s++;
    }
    *word = 0;
    return skip_blanks(s);
}

/* Finds the next character of `set` that is not between quotes, or the end of the text. */
static char *find_outside(char *s, const char *set)
{
    int quoted = 0;
    while (*s) {
        if (*s == '"') {
            quoted = !quoted;
        } else if (!quoted && strchr(set, *s)) {
            return s;
        }
        s++;
    }
    return s;
}

/* "/W" and "/W/P" are switches; "/BIN/EDIT" is a path. Switches have one letter each. */
static int is_switches(const char *word)
{
    if (*word != '/') {
        return 0;
    }
    while (*word == '/') {
        if (!isalpha(word[1]) && word[1] != '?') {
            return 0;
        }
        word += 2;
    }
    return *word == 0;
}

void split_args(struct args *a, const char *tail)
{
    char *from;
    char *to = a->text;
    int used = 0;
    a->count = 0;
    from = skip_blanks(tail);
    while (*from) {
        char *start = to;
        from = next_word(from, to, a->text + LINE_SIZE - to);
        if (is_switches(start)) {
            char *p;
            for (p = start + 1; *p && used < 26; p += 2) {
                a->switches[used++] = toupper(*p);
                if (p[1] == 0) {
                    break;
                }
            }
        } else if (a->count == MAX_ITEMS) {
            complain("Only the first %d names are used", MAX_ITEMS);
            break;
        } else {
            /* DIR LIB/S : a switch may hang on to a word. But C:/T is a path. */
            char *slash = strrchr(start, '/');
            if (slash && slash > start && slash[-1] != ':' && slash[1] && slash[2] == 0 && used < 26) {
                a->switches[used++] = toupper(slash[1]);
                *slash = 0;
            }
            a->item[a->count++] = start;
            to = start + strlen(start) + 1;
        }
    }
    a->switches[used] = 0;
}

int has_switch(struct args *a, int letter)
{
    return strchr(a->switches, letter) != NULL;
}

/* A switch that is not known must not be passed over in silence: DEL /S would seem to have done its work. */
int check_switches(struct args *a, const char *known, const char *command)
{
    int first = strspn(a->switches, known);
    if (a->switches[first] == 0) {
        return 1;
    }
    complain("%s does not know the switch /%c. Try HELP %s", command, a->switches[first], command);
    return 0;
}

/* --- which command is it? --- */

static int takes_paths(struct builtin *b)
{
    return b->run == do_cd || b->run == do_dir || b->run == do_type || b->run == do_del || b->run == do_md ||
           b->run == do_rd || b->run == do_copy;
}

/* A built-in command may be followed directly by its arguments: CD\, CD.., DIR\BIN, DIR/W, ECHO. */
struct builtin *find_builtin(const char *text, int *length)
{
    struct builtin *b;
    int letters = 0;
    int next;
    while (isalpha(text[letters])) {
        letters++;
    }
    next = text[letters];
    for (b = builtins; b->name; b++) {
        if (strlen(b->name) == letters && strnicmp(b->name, text, letters) == 0) {
            int is_cd = b->run == do_cd;
            int is_echo = b->run == do_echo;
            if (next == 0 || isspace(next) || next == '/' || next == '"' || next == '=' ||
                next == '\\' && takes_paths(b) || next == '.' && is_cd || is_echo && (next == '.' || next == ':')) {
                *length = letters;
                return b;
            }
        }
    }
    return NULL;
}

/* How many single changes turn one word into the other, as far as `limit`. A helper for "Did you mean". */
static int distance(const char *a, const char *b, int limit)
{
    int best;
    int other;
    while (*a && toupper(*a) == toupper(*b)) {
        a++;
        b++;
    }
    if (*a == 0 && *b == 0) {
        return 0;
    }
    if (limit == 0) {
        return 1;
    }
    if (*a && a[1] && toupper(*a) == toupper(b[0] ? b[1] : 0) && toupper(a[1]) == toupper(*b)) {
        return 1 + distance(a + 2, b + 2, limit - 1);       /* two letters swapped */
    }
    best = *a && *b ? distance(a + 1, b + 1, limit - 1) : 99;
    other = *a ? distance(a + 1, b, limit - 1) : 99;
    best = other < best ? other : best;
    other = *b ? distance(a, b + 1, limit - 1) : 99;
    best = other < best ? other : best;
    return 1 + best;
}

static void consider(const char *typed, const char *name, char *best, int *score)
{
    int limit = strlen(typed) > 4 ? 2 : 1;
    int d = distance(typed, name, limit);
    if (d <= limit && d < *score) {
        *score = d;
        strlcpy(best, name, 17);
    }
}

static void unknown_command(const char *name)
{
    struct builtin *b;
    struct find *f = malloc(sizeof(struct find));
    char *path = getenv("PATH");
    char best[18];
    int score = 99;
    if (path_isdir(name) && name[0]) {
        complain("%s is a directory. CD %s goes there", name, name);
        free(f);
        return;
    }
    if (path == NULL) {
        complain("Bad command or file name: %s. PATH is empty, so only the current directory was searched.\n"
                 "PATH C:\\BIN;C:\\ brings the programs back", name);
        free(f);
        return;
    }
    for (b = builtins; b->name; b++) {
        consider(name, b->name, best, &score);
    }
    while (f && path && *path) {
        char pattern[PATH_MAX];
        int length = strcspn(path, ";");
        int ok;
        strlcpy(pattern, path, length + 1);
        path_join(pattern, pattern, "*.EXE");
        for (ok = find_first(f, pattern); ok > 0; ok = find_next(f)) {
            *path_extension(f->name) = 0;
            consider(name, f->name, best, &score);
        }
        path += length + (path[length] == ';');
    }
    free(f);
    fflush(stdout);
    fprintf(stderr, "Bad command or file name: %s\n", name);
    if (score < 99) {
        fprintf(stderr, "Did you mean %s? ", best);
    }
    fprintf(stderr, "HELP lists the commands.\n");
    last_code = 1;
}

/* --- redirection --- */

/* Cuts "> name", ">> name", "2> name", "2>&1" and "< name" out of a stage. Returns 0 when a name is missing. */
static int take_redirections(struct stage *s)
{
    char *p = s->text;
    s->input[0] = 0;
    s->output[0] = 0;
    s->errors[0] = 0;
    s->append[0] = s->append[1] = s->append[2] = 0;
    while (*(p = find_outside(p, "<>"))) {
        char *start = p;
        char *name = s->output;
        char *end;
        int quoted = 0;
        int length = 0;
        int appending;
        if (*p == '<') {
            name = s->input;
        } else if (p > s->text && (p[-1] == '1' || p[-1] == '2') && (p == s->text + 1 || isspace(p[-2]))) {
            name = p[-1] == '2' ? s->errors : s->output;    /* a number names the stream */
            start--;
        }
        p++;
        appending = *p == '>';
        p += appending;
        s->append[name == s->errors ? 2 : 1] = appending;
        p = skip_blanks(p);
        end = p;
        while (*end && (quoted || !isspace(*end) && *end != '<' && *end != '>')) {
            if (*end == '"') {
                quoted = !quoted;
            } else if (length < PATH_MAX - 1) {
                name[length++] = *end;
            }
            end++;
        }
        name[length] = 0;
        if (length == 0) {
            complain("A file name is missing after %c", *start == '<' ? '<' : '>');
            return 0;
        }
        memmove(start, end, strlen(end) + 1);
        p = start;
    }
    return 1;
}

static int open_stream(const char *name, int mode)
{
    int handle = dos_open(name, mode);
    if (handle < 0) {
        explain(name, handle);
    }
    return handle;
}

/* Fills handles[] for a stage. `handles` holds what the stage would use without redirection; opened[] gets
   what must be closed again. */
static int open_streams(struct stage *s, int *handles, int *opened)
{
    char *names[3];
    int modes[3];
    names[0] = s->input;
    names[1] = s->output;
    names[2] = s->errors;
    modes[0] = O_READ;
    modes[1] = s->append[1] ? O_APPEND : O_CREATE;
    modes[2] = s->append[2] ? O_APPEND : O_CREATE;
    opened[0] = opened[1] = opened[2] = -1;
    for (int i = 0; i < 3; i++) {
        if (names[i][0] && names[i][0] != '&') {
            opened[i] = open_stream(names[i], modes[i]);
            if (opened[i] < 0) {
                return 0;
            }
            handles[i] = opened[i];
        }
    }
    /* 2>&1 : wherever the other stream goes, so this comes last. */
    for (int i = 1; i < 3; i++) {
        if (names[i][0] == '&' && (names[i][1] == '1' || names[i][1] == '2')) {
            handles[i] = handles[names[i][1] - '0'];
        }
    }
    return 1;
}

static void close_streams(int *opened)
{
    for (int i = 0; i < 3; i++) {
        if (opened[i] >= 0) {
            dos_close(opened[i]);
        }
    }
}

/* Points our own stdin, stdout and stderr somewhere else. Built-in commands and batch files run inside the
   shell, so this is how their output is redirected. */
static void use_handles(int *handles)
{
    fflush(NULL);
    for (int i = 0; i < 3; i++) {
        FILE *f = &__stdfiles[i];
        if (f->handle != handles[i]) {
            f->handle = handles[i];
            f->pos = 0;
            f->end = 0;
            f->eof = 0;
            f->error = 0;
            f->writing = 0;
            f->bylines = i == 2 ? 2 : -1;
        }
    }
}

/* --- running --- */

/* Splits the tail for a program and starts it. */
static int start_program(char *path, char *name, char *tail, int flags, int *handles)
{
    struct args *a = malloc(sizeof(struct args));
    char *argv[MAX_ITEMS + 2];
    char *to;
    int count = 0;
    int pid;
    if (a == NULL) {
        return E_NOMEM;
    }
    argv[count++] = name;
    to = a->text;
    tail = skip_blanks(tail);
    while (*tail && count <= MAX_ITEMS) {
        argv[count++] = to;
        tail = next_word(tail, to, a->text + LINE_SIZE - to);
        to += strlen(to) + 1;
    }
    argv[count] = NULL;
    pid = spawn_with(path, argv, flags, handles);
    free(a);
    return pid;
}

/* A command that has to run beside the shell: in a pipe or in the background. */
static int start_stage(char *text, int flags, int *handles)
{
    char name[PATH_MAX];
    char found[PATH_MAX];
    char *tail;
    int length;
    text = skip_blanks(text);
    tail = next_word(text, name, PATH_MAX);
    if (find_builtin(text, &length) == NULL && path_program(name, found) &&
        stricmp(path_extension(found), ".EXE") == 0) {
        return start_program(found, name, tail, flags, handles);
    }
    /* Built-in commands and batch files need a shell of their own. */
    char *argv[4];
    argv[0] = "COMMAND";
    argv[1] = "/C";
    argv[2] = text;
    argv[3] = NULL;
    return spawn_with(getenv("COMSPEC"), argv, flags, handles);
}

/* These can fail, so they set the exit code. The others leave it alone: a SET or a PAUSE between a program and
   IF ERRORLEVEL does no harm. */
static int sets_code(struct builtin *b)
{
    return takes_paths(b) || b->run == do_ren || b->run == do_kill;
}

/* A single command in the foreground. */
static void run_simple(char *text)
{
    char name[PATH_MAX];
    char found[PATH_MAX];
    struct builtin *b;
    char *tail;
    int handles[3];
    int length;
    int pid;
    text = skip_blanks(text);
    if (*text == 0 || *text == ':') {
        return;
    }
    b = find_builtin(text, &length);
    if (b && strncmp(skip_blanks(text + length), "/?", 2) == 0) {
        text[length] = 0;
        do_help(text);
        return;
    }
    if (b) {
        if (sets_code(b)) {
            last_code = 0;
        }
        (*b->run)(text + length);
        if (broken == 1) {
            stop_batches();
        }
        return;
    }
    tail = next_word(text, name, PATH_MAX);
    if (strlen(name) == 2 && name[1] == ':') {
        do_cd(name);
        return;
    }
    if (!path_program(name, found)) {
        char *slash = strchr(name, '/');   /* SORT/R */
        if (slash == NULL || slash == name) {
            unknown_command(name);
            return;
        }
        *slash = 0;
        if (!path_program(name, found)) {
            unknown_command(name);
            return;
        }
        tail = strchr(text, '/');
    }
    if (stricmp(path_extension(found), ".BAT") == 0) {
        run_batch(found, tail, 0);
        return;
    }
    handles[0] = stdin->handle;
    handles[1] = stdout->handle;
    handles[2] = stderr->handle;
    pid = start_program(found, name, tail, SPAWN_FOREGROUND, handles);
    if (pid < 0) {
        explain(found, pid);
        return;
    }
    last_code = dos_wait(pid);
    if (last_code == E_INTR) {
        stop_batches();
    }
}

static void remember_job(int pid, char *text)
{
    for (int i = 0; i < MAX_JOBS; i++) {
        if (jobs[i].pid == 0) {
            jobs[i].pid = pid;
            next_word(text, jobs[i].name, sizeof(jobs[i].name));
            break;
        }
    }
    printf("[%d] started\n", pid);
}

static int has_ended(int pid)
{
    struct procinfo info;
    for (int i = 0; dos_procinfo(i, &info) > 0; i++) {
        if (info.pid == pid) {
            return info.state == PROC_ENDED;
        }
    }
    return 1;
}

void report_jobs(void)
{
    for (int i = 0; i < MAX_JOBS; i++) {
        if (jobs[i].pid && has_ended(jobs[i].pid)) {
            int code = dos_wait(jobs[i].pid);
            printf("[%d] %s has ended", jobs[i].pid, jobs[i].name);
            if (code && code != E_NOTFOUND) {
                printf(" with code %d", code);
            }
            putchar('\n');
            jobs[i].pid = 0;
        }
    }
}

/* Runs one command inside the shell, with its redirections. */
static void run_here(struct stage *s)
{
    int before[3];
    int handles[3];
    int opened[3];
    int lost = 0;
    for (int i = 0; i < 3; i++) {
        before[i] = handles[i] = __stdfiles[i].handle;
    }
    if (open_streams(s, handles, opened)) {
        use_handles(handles);
        run_simple(s->text);
        fflush(stdout);
        lost = opened[1] >= 0 && ferror(stdout);
        use_handles(before);
    }
    close_streams(opened);
    if (lost) {                            /* programs notice it themselves, the built-in commands do not */
        complain("%s is not complete. Is the disk full?", s->output);
    }
}

/* Starts all stages at once, each reading what the one before it writes. */
static void run_pipe(struct stage *stages, int count, int background)
{
    int pids[MAX_STAGES];
    /* A background program must not take the keys that are meant for the prompt. */
    int next_input = background ? dos_open("NUL", O_READ) : stdin->handle;
    int started = 0;
    int flags = background ? SPAWN_BACKGROUND : SPAWN_FOREGROUND;
    while (started < count) {
        struct stage *s = &stages[started];
        int handles[3];
        int opened[3];
        int ends[2];
        int last = started == count - 1;
        int pid;
        handles[0] = next_input;
        handles[1] = stdout->handle;
        handles[2] = stderr->handle;
        ends[0] = ends[1] = -1;
        if (!last) {
            int result = dos_pipe(ends);
            if (result < 0) {
                explain("Pipe", result);
                break;
            }
            handles[1] = ends[1];
        }
        pid = E_FAILED;
        if (open_streams(s, handles, opened)) {
            pid = start_stage(s->text, flags, handles);
            if (pid < 0) {
                explain(skip_blanks(s->text), pid);
            }
        }
        close_streams(opened);
        /* Our own ends must be closed, or the reader would never see the end of its input. */
        if (next_input != stdin->handle) {
            dos_close(next_input);
        }
        if (!last) {
            dos_close(ends[1]);
        }
        next_input = ends[0];
        if (pid < 0) {
            break;
        }
        pids[started++] = pid;
    }
    if (started < count && next_input >= 0 && next_input != stdin->handle) {
        dos_close(next_input);
    }
    if (background) {
        if (started > 0) {
            remember_job(pids[started - 1], stages[0].text);
        }
        return;
    }
    for (int i = 0; i < started; i++) {
        last_code = dos_wait(pids[i]);
    }
    if (last_code == E_INTR) {
        stop_batches();
    }
}

static void run_job(char *text, int background)
{
    struct stage *stages = malloc(MAX_STAGES * sizeof(struct stage));
    int count = 0;
    int ok = 1;
    if (stages == NULL) {                  /* a program has taken all memory; KILL must work all the same */
        if (background || *find_outside(text, "|<>")) {
            explain("Command", E_NOMEM);
        } else {
            run_simple(text);
        }
        return;
    }
    while (ok) {
        char *end = find_outside(text, "|");
        int more = *end == '|';
        *end = 0;
        if (*skip_blanks(text) == 0 && (more || count > 0)) {
            complain(more && count > 0 && end == text ? "|| is not known here. IF ERRORLEVEL 1 tests whether a command failed" :
                     "A command is missing next to |");
            ok = 0;
        } else if (count == MAX_STAGES) {
            complain("Too many commands in one pipe line, the most is %d", MAX_STAGES);
            ok = 0;
        } else {
            stages[count].text = text;
            ok = take_redirections(&stages[count++]);
        }
        text = end + 1;
        if (!more) {
            break;
        }
    }
    if (ok && count == 1 && !background) {
        run_here(stages);
    } else if (ok) {
        run_pipe(stages, count, background);
    }
    free(stages);
}

void run_line(char *line)
{
    struct builtin *b;
    int length;
    line = skip_blanks(line);
    while (*line == '@') {
        line = skip_blanks(line + 1);
    }
    /* IF and FOR carry a whole command line of their own, with its own pipes and redirections. */
    b = find_builtin(line, &length);
    if (b && (b->run == do_if || b->run == do_for || b->run == do_rem) && *skip_blanks(line + length) != '/') {
        (*b->run)(line + length);
        return;
    }
    while (*line && !leaving) {
        char *end = find_outside(line, "&");
        while (*end == '&' && end > line && end[-1] == '>') {
            end = find_outside(end + 1, "&");               /* the & of 2>&1 separates nothing */
        }
        int background = *end == '&';
        if (background && end[1] == '&') {
            complain("&& is not known here, and one & means: in the background.\n"
                     "Use two lines; IF NOT ERRORLEVEL 1 tests whether the first command worked");
            return;
        }
        *end = 0;
        if (*skip_blanks(line)) {
            run_job(line, background);
        }
        line = background ? end + 1 : end;
    }
}
