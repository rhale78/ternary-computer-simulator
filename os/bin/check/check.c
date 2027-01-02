/* CHECK - runs an exercise that somebody has written, and says what is not right yet.   CHECK [exercise [program]]
   An exercise is a text in C:\EXERCISE: what is to be done, and tests with what is typed and what has to come out.
   The program may be in BASIC, Tercet, C or assembly. Nothing leaves the computer. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>
#include <tools.h>

#define FOLDER  "C:\\EXERCISE"
#define PATIENT 20000                      /* milliseconds for one test */
#define MOST    9841                       /* trytes that a program may write */
#define TESTS   27

struct test {
    char *given;                           /* the lines behind `give`, each ending with a new line */
    char *wanted;
    char *why;
};

static char *text;                         /* the exercise. Its lines are cut apart in it */
static struct test tests[TESTS];
static int test_count;
static char in_file[PATH_MAX];
static char out_file[PATH_MAX];
static char exe_file[PATH_MAX];
static char output[MOST + 1];

static int stop(const char *format, const char *what)
{
    fflush(stdout);
    fprintf(stderr, format, what);
    fputc('\n', stderr);
    exit(2);
    return 0;
}

/* --- reading an exercise --- */

static void read_all(const char *name)
{
    char path[PATH_MAX];
    struct dirent entry;
    FILE *f;
    if (strlen(name) > 12 || strcspn(name, "\\/:.*?") < strlen(name)) {
        stop("%s is no name of an exercise. CHECK lists them", name);
    }
    path_join(path, FOLDER, name);
    strcat(path, ".TXT");
    f = fopen(path, "r");
    if (f == NULL || dos_stat(path, &entry) < 0) {
        stop("There is no exercise %s. CHECK lists them", name);
    }
    text = malloc(entry.size + 1);
    if (text == NULL) {
        stop("%s", strerror(E_NOMEM));
    }
    text[fread(text, 1, entry.size, f)] = 0;
    fclose(f);
}

/* Appends a line to a text that grows inside of the exercise: there is always room, because the words before it are left out. */
static char *put(char *to, const char *line)
{
    int length = strlen(line);
    memmove(to, line, length);
    to[length] = '\n';
    to[length + 1] = 0;
    return to + length + 1;
}

/* Shows the title and the task, or only takes the tests apart. */
static void take_apart(int show)
{
    char *line = text;
    while (*line) {
        char *next = line + strcspn(line, "\n");
        char *rest;
        next += *next == '\n';
        line[strcspn(line, "\r\n")] = 0;
        rest = line + strcspn(line, " ");
        if (*rest) {
            *rest++ = 0;
        }
        if (strcmp(line, "title") == 0) {
            printf(show ? "%s\n\n" : "%s", rest);
        } else if (strcmp(line, "task") == 0) {
            if (show) {
                printf("  %s\n", rest);
            }
        } else if (strcmp(line, "test") == 0) {
            if (test_count == TESTS) {
                stop("The exercise has more than %s tests", "27");
            }
            test_count++;
        } else if (test_count && (strcmp(line, "give") == 0 || strcmp(line, "want") == 0)) {
            char **part = *line == 'g' ? &tests[test_count - 1].given : &tests[test_count - 1].wanted;
            if (*part == NULL) {
                *part = line;
                put(line, rest);
            } else {
                put(*part + strlen(*part), rest);
            }
        } else if (test_count && strcmp(line, "why") == 0) {
            tests[test_count - 1].why = rest;
        }
        line = next;
    }
}

/* --- running a program --- */

static int is_running(int pid)
{
    struct procinfo info;
    for (int i = 0; dos_procinfo(i, &info) == 1; i++) {
        if (info.pid == pid) {
            return info.state != PROC_ENDED;
        }
    }
    return 0;
}

/* What the program writes goes to `output`. Returns its exit code, or 1000: it took too long, 1001: it wrote too much. */
static int run(const char *path, char **argv, const char *input)
{
    int handles[3];
    int until;
    int pid;
    int code = 0;
    int count;
    int in = dos_open(in_file, O_CREATE);
    if (in >= 0 && input) {
        dos_write(in, input, strlen(input));
    }
    dos_close(in);
    handles[0] = dos_open(in_file, O_READ);
    handles[1] = dos_open(out_file, O_CREATE);
    handles[2] = handles[1];
    if (handles[0] < 0 || handles[1] < 0) {
        stop("There is no room for the test on drive %s", "C:");
    }
    pid = spawn_with(path, argv, SPAWN_FOREGROUND, handles);
    dos_close(handles[0]);
    if (pid < 0) {
        stop("The program cannot be started: %s", strerror(pid));
    }
    until = dos_millis() + PATIENT;
    while (is_running(pid) && code == 0) {
        code = dos_millis() - until >= 0 ? 1000 : dos_seek(handles[1], 0, SEEK_CUR) > MOST ? 1001 : 0;
        if (code) {
            dos_kill(pid);
        } else {
            dos_sleep(20);
        }
    }
    pid = dos_wait(pid);
    dos_close(handles[1]);
    if (pid == E_INTR && code == 0) {
        exit(2);                           /* Ctrl+C */
    }
    in = dos_open(out_file, O_READ);
    count = in < 0 ? 0 : dos_read(in, output, MOST);
    output[count > 0 ? count : 0] = 0;
    dos_close(in);
    return code ? code : pid;
}

static const struct { const char *ending; const char *translator; } languages[] = {
    { ".BAS", "C:\\BIN\\BASIC.EXE" }, { ".TCT", "C:\\BIN\\TCT.EXE" }, { ".C", "C:\\BIN\\CC.EXE" }, { ".ASM", "C:\\BIN\\ASM.EXE" }, { ".EXE", NULL }
};
#define LANGUAGES (sizeof(languages) / sizeof(languages[0]))

/* Finds the file and translates it when it has to be. Leaves in exe_file what has to be started, and returns the argument for
   it or NULL. */
static char *prepare(const char *name)
{
    static char path[PATH_MAX];
    char *argv[5];
    int kind = -1;
    if (strlen(name) > PATH_MAX - 6) {
        stop("%.40s is too long for a name", name);
    }
    strcpy(path, name);
    for (int i = 0; i < LANGUAGES; i++) {
        if (stricmp(path_extension(name), languages[i].ending) == 0) {
            kind = i;
        }
    }
    for (int i = 0; kind < 0 && *path_extension(name) == 0 && i < LANGUAGES; i++) {
        strcpy(path + strlen(name), languages[i].ending);
        kind = path_exists(path) ? i : -1;
    }
    if (kind < 0 || !path_exists(path) || path_isdir(path)) {
        stop("There is no program %s. It ends with .BAS, .TCT, .C or .ASM", name);
    }
    argv[0] = (char *)path_name(languages[kind].translator ? languages[kind].translator : path);
    argv[1] = path;
    argv[2] = NULL;
    if (kind == 0) {
        strcpy(exe_file, languages[0].translator);
        argv[1] = "/C";                    /* mistakes in the text are shown once, not for each test */
        argv[2] = path;
        argv[3] = NULL;
    } else if (kind == 1) {
        strcpy(exe_file, path);
        strcpy(exe_file + strlen(path) - 4, ".EXE");
    } else if (languages[kind].translator) {
        dos_temporary(exe_file);
        argv[2] = "-o";
        argv[3] = exe_file;
        argv[4] = NULL;
    } else {
        strcpy(exe_file, path);
        return NULL;
    }
    if (run(languages[kind].translator, argv, NULL) != 0) {
        printf("%s cannot be translated yet:\n\n%s", path, output);
        exit(1);
    }
    return kind == 0 ? path : NULL;
}

/* --- comparing --- */

static char *next_word(char *p, int *length)
{
    p += strspn(p, " \t\r\n");
    *length = strcspn(p, " \t\r\n");
    return p;
}

static int is_number(const char *word)
{
    word += *word == '-' || *word == '+';
    return strspn(word, "0123456789.") == strlen(word) && *word;
}

/* yes and YES are the same, 2.5 and 2.50 as well, and with a point the last places do not count. */
static int same_word(const char *a, int a_length, const char *b, int b_length)
{
    char x[60];
    char y[60];
    if (a_length == b_length && strnicmp(a, b, a_length) == 0) {
        return 1;
    }
    if (a_length > 59 || b_length > 59 || (memchr(a, '.', a_length) == NULL && memchr(b, '.', b_length) == NULL)) {
        return 0;
    }
    memcpy(x, a, a_length);
    x[a_length] = 0;
    memcpy(y, b, b_length);
    y[b_length] = 0;
    if (is_number(x) && is_number(y)) {
        float d = atof(x) - atof(y);
        float size = atof(y);
        size = size < 0 ? -size : size;
        return (d < 0 ? -d : d) <= 0.0001 * (size > 1 ? size : 1.0);
    }
    return 0;
}

static int count_words(char *p)
{
    int count = 0;
    int length;
    while (*(p = next_word(p, &length))) {
        count++;
        p += length;
    }
    return count;
}

/* The words that are wanted have to be the last ones that came. So a program may ask "Which number? " before, as it likes. */
static int is_right(char *wanted)
{
    int skip = count_words(output) - count_words(wanted);
    char *came = output;
    int a;
    int b;
    int first = 1;
    if (skip < 0) {
        return 0;
    }
    while (skip--) {
        came = next_word(came, &a);
        came += a;
    }
    while (*(wanted = next_word(wanted, &b))) {
        came = next_word(came, &a);
        if (first && a > b && !isalnum(came[a - b - 1]) && !strchr("+-.", came[a - b - 1])) {
            came += a - b;                 /* "Which number?5": the question had no blank at its end */
            a = b;
        }
        if (!same_word(came, a, wanted, b)) {
            return 0;
        }
        came += a;
        wanted += b;
        first = 0;
    }
    return 1;
}

/* --- telling --- */

static void show(const char *name, const char *lines)
{
    int row = 0;
    printf("     %-10s", name);
    if (lines == NULL || lines[strspn(lines, " \t\r\n")] == 0) {
        printf("nothing\n");
        return;
    }
    while (*lines && row < 9) {
        int length = strcspn(lines, "\n");
        if (row++) {
            printf("               ");
        }
        fwrite(lines, 1, length < 60 ? length : 60, stdout);
        putchar('\n');
        lines += length + (lines[length] == '\n');
    }
}

static int check(int number, const char *program, char *argument)
{
    struct test *t = &tests[number];
    char *argv[3];
    int code;
    argv[0] = (char *)path_name(program);
    argv[1] = argument;
    argv[2] = NULL;
    code = run(program, argv, t->given);
    if (code < 1000 && t->wanted && is_right(t->wanted)) {
        printf("  %d  ok\n", number + 1);
        return 1;
    }
    printf("  %d  not yet\n", number + 1);
    if (t->given) {
        show("typed", t->given);
    }
    show("expected", t->wanted);
    show("came", output);
    if (code == 1000) {
        printf("     It did not come to an end in 20 seconds. Is there a loop that never stops?\n");
    } else if (code == 1001) {
        printf("     It wrote more than 9,841 characters. Is there a loop that never stops?\n");
    } else if (t->why) {
        printf("     %s\n", t->why);
    }
    return 0;
}

static int list_one(const char *path, struct dirent *entry)
{
    char name[17];
    char line[80];
    FILE *f = fopen(path, "r");
    if (f) {
        entry_name(entry, name);
        *path_extension(name) = 0;
        if (fgets(line, sizeof(line), f) && strncmp(line, "title ", 6) == 0) {
            printf("  %-10s %s", name, line + 6);
        }
        fclose(f);
    }
    return 0;
}

static void name_file(char *to, const char *letter)
{
    char *folder = getenv("TEMP");
    char name[16];
    sprintf(name, "CHK%s%d.$$$", letter, dos_getpid());
    path_join(to, folder ? folder : "C:\\", name);
}

int main(int argc, char **argv)
{
    char *argument;
    int right = 0;
    if (help_wanted(argc, argv, "CHECK")) {
        return 0;
    }
    if (argc > 3) {
        stop("CHECK [exercise [program]], for example CHECK %s", "DIGITS DIGITS.BAS");
    }
    if (argc == 1) {
        if (tool_walk(FOLDER "\\*.TXT", 0, list_one) <= 0) {
            stop("There are no exercises in %s", FOLDER);
        }
        printf("\nCHECK DIGITS shows one of them, CHECK DIGITS MY.BAS tests your program.\n");
        return 0;
    }
    read_all(argv[1]);
    take_apart(argc == 2);
    if (argc == 2) {
        strupr(argv[1]);
        printf("\nWrite it in BASIC, Tercet, C or assembly, for example %s.BAS. Then:\n  CHECK %s %s.BAS\n", argv[1], argv[1], argv[1]);
        return 0;
    }
    printf(test_count == 1 ? ": one test\n" : ": %d tests\n", test_count);
    fflush(stdout);
    name_file(in_file, "I");
    name_file(out_file, "O");
    name_file(exe_file, "X");
    strcpy(path_extension(exe_file), ".EXE");
    dos_temporary(in_file);
    dos_temporary(out_file);
    argument = prepare(argv[2]);
    for (int i = 0; i < test_count; i++) {
        if (!check(i, exe_file, argument)) {
            break;                         /* one thing at a time */
        }
        right++;
        fflush(stdout);
    }
    if (right == test_count) {
        printf(right == 1 ? "That is right. Well done!\n" : "All %d are right. Well done!\n", right);
        return 0;
    }
    printf("%d of %d so far. Change the program and try again.\n", right, test_count);
    return 1;
}
