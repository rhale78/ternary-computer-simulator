/* main.c - COMMAND.EXE, the TernDOS command interpreter.

   COMMAND            a shell that asks for commands until EXIT
   COMMAND /C line    runs one line and ends; this is how pipes run built-in commands
   COMMAND /K line    runs one line, then asks for more
   COMMAND /T         the lines come through a pipe from somebody who sees already what he types (TELNETD)
   COMMAND /P         the very first shell, started by the kernel: runs AUTOEXEC.BAT */
#include "shell.h"

extern int __end_on_lost_output;

int last_code;
int echo_on = 1;
int leaving;
int interactive;
int shown_there;
int broken;

void complain(const char *format, ...)
{
    va_list args;
    va_start(args, format);
    fflush(stdout);
    vfprintf(stderr, format, args);
    putc('\n', stderr);
    va_end(args);
    last_code = 1;
}

void explain(const char *what, int error)
{
    /* The system answers "not found" to a name that is too long, and drive H: "denied" to one with a < in it. */
    char *name = path_name(what);
    if (error == E_INVALID || error == E_NOTFOUND && strlen(name) > 16 || error == E_DENIED && strpbrk(name, "<>|\"")) {
        complain("%s is not a valid name. Names have up to 16 letters, digits or . _ - and no blanks", what);
        return;
    }
    if (error == E_FAILED && (toupper(what[0]) == 'H' && what[1] == ':')) {
        complain("Drive H: is not there. It is a shared folder, and this simulation was started without one");
        return;
    }
    complain("%s: %s", what, strerror(error));
}

/* The character of the next key, or EOF for Ctrl+C. */
static int typed_character(void)
{
    int key = dos_readkey(1);
    if (key < 0 || is_ctrl_c(key)) {
        broken = 1;
        return EOF;
    }
    return KEY_CHAR(key);
}

/* When the input is a file or a pipe, as in ECHO Y | DEL *.*, the answer comes from there. */
static int answer_character(void)
{
    return isatty(stdin->handle) ? typed_character() : getc(stdin);
}

static int yes_or_no(int (*next)(void))
{
    int c;
    printf(" (Y/N)? ");
    fflush(stdout);
    do {
        c = toupper((*next)());
    } while (c != 'Y' && c != 'N' && c != KEY_ESC && c != EOF);
    puts(c == 'Y' ? "Y" : "N");
    return c == 'Y';
}

int ask_yes(const char *format, ...)
{
    va_list args;
    va_start(args, format);
    vprintf(format, args);
    va_end(args);
    return yes_or_no(answer_character);
}

int ask_keyboard(const char *question)
{
    fputs(question, stdout);
    return yes_or_no(typed_character);
}

int pause_for_key(void)
{
    printf("Press any key to continue . . . ");
    fflush(stdout);
    answer_character();
    putchar('\n');
    return !broken;
}

char *grouped(int number)
{
    static char texts[4][18];
    static int next;
    char *p;
    int digits = 0;
    int rest = abs(number);
    next = (next + 1) % 4;
    p = texts[next] + 17;
    do {
        if (digits && digits % 3 == 0) {
            *--p = ',';
        }
        *--p = '0' + rest % 10;
        rest /= 10;
        digits++;
    } while (rest);
    if (number < 0) {
        *--p = '-';
    }
    return p;
}

/* The codes DOS had: $P path, $G >, $L <, $B |, $N drive, $D date, $T time, $V version, $_ new line,
   $E escape, $H backspace, $Q =, $S space, $$ dollar. */
void show_prompt(void)
{
    char folder[PATH_MAX];
    struct datetime now;
    char *p = getenv("PROMPT");
    if (p == NULL) {
        p = "$P$G";
    }
    folder[0] = 0;
    dos_getcwd(folder);
    dos_gettime(&now);
    while (*p) {
        if (*p != '$' || p[1] == 0) {
            putchar(*p++);
            continue;
        }
        p++;
        switch (toupper(*p++)) {
        case 'P': fputs(folder, stdout); break;
        case 'G': putchar('>'); break;
        case 'L': putchar('<'); break;
        case 'B': putchar('|'); break;
        case 'N': putchar(folder[0]); break;
        case 'D': printf("%d-%02d-%02d", now.year, now.month, now.day); break;
        case 'T': printf("%02d:%02d:%02d", now.hour, now.minute, now.second); break;
        case 'V': fputs("TernDOS", stdout); break;
        case '_': putchar('\n'); break;
        case 'E': putchar('\e'); break;
        case 'H': putchar('\b'); break;
        case 'Q': putchar('='); break;
        case 'S': putchar(' '); break;
        case '$': putchar('$'); break;
        }
    }
    fflush(stdout);
}

/* A program may end in the middle of a line; the prompt looks better on a line of its own. */
static void finish_line(void)
{
    struct coninfo info;
    fflush(stdout);
    dos_consize(&info);
    if (info.col > 0) {
        putchar('\n');
    }
}

static void type_and_run(void)
{
    static char typed[LINE_SIZE];
    static char line[LINE_SIZE];
    while (!leaving) {
        finish_line();
        report_jobs();
        show_prompt();
        if (!read_line(typed, LINE_SIZE)) {
            break;
        }
        expand(typed, line, LINE_SIZE);
        broken = 0;
        run_line(line);
    }
}

/* The first shell of a screen is started by the kernel, without any environment. Only the very first one is told to
   run AUTOEXEC.BAT: when EXIT ends it, the next one goes on quietly. */
static void first_shell(int autoexec)
{
    struct coninfo info;
    dos_consize(&info);
    setenv("COMSPEC", "C:\\COMMAND.EXE");
    setenv("PATH", "C:\\BIN;C:\\SAMPLES;C:\\");
    setenv("PROMPT", "$P$G");
    if (autoexec) {
        if (path_exists("C:\\AUTOEXEC.BAT")) {
            run_batch("C:\\AUTOEXEC.BAT", "", 1);
            echo_on = 1;
        }
    } else if (info.console > 0) {
        printf("TernDOS, screen %d of 3. Alt+F1, Alt+F2 and Alt+F3 switch between them.\n\n", info.console + 1);
    }
}

int main(int argc, char **argv)
{
    static char line[LINE_SIZE];
    int option = argc > 1 && argv[1][0] == '/' ? toupper(argv[1][1]) : 0;
    int i;
    asm(".equ __stack, 19683");            /* batch files call each other inside this program */
    interactive = option != 'C';
    shown_there = option == 'T';
    __end_on_lost_output = !interactive;
    if (interactive) {
        dos_breakmode(0);                  /* Ctrl+C ends programs, not the shell that starts them */
    }
    if (getenv("COMSPEC") == NULL) {
        first_shell(option == 'P');
    }
    for (i = 2; i < argc; i++) {
        /* The shell before us has taken the quotes off. With one argument it is a whole line, else they go back. */
        char *quote = argc > 3 && (argv[i][0] == 0 || strpbrk(argv[i], " <>|&")) ? "\"" : "";
        snprintf(line + strlen(line), LINE_SIZE - strlen(line), "%s%s%s%s", i > 2 ? " " : "", quote, argv[i], quote);
    }
    if (line[0]) {
        run_line(line);
    }
    if (interactive) {
        type_and_run();
    }
    return last_code;
}
