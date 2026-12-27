/* misc.c - the small commands. */
#include "shell.h"
#include <expr.h>

static const char day_names[] = "SunMonTueWedThuFriSat";

void do_cls(char *tail)
{
    fputs("\e[2J\e[1;1H", stdout);
}

/* DATE and TIME: show it, set it for the whole system, or go back to the clock of the host. */
static int set_clock(char *tail, int (*read)(const char *, struct datetime *), const char *example)
{
    struct datetime now;
    char *text = skip_blanks(tail);
    if (*text == 0) {
        return 1;
    }
    if (stricmp(text, "/HOST") == 0) {
        dos_settime(NULL);
        return 1;
    }
    dos_gettime(&now);
    if (read(text, &now) && dos_settime(&now) >= 0) {
        return 1;
    }
    complain(example);
    return 0;
}

void do_date(char *tail)
{
    struct datetime now;
    if (set_clock(tail, date_read, "Write it like DATE 12-26-2026, from 1980 to 2099")) {
        dos_gettime(&now);
        printf("Today is %.3s %d-%02d-%02d\n", day_names + 3 * now.weekday, now.year, now.month, now.day);
    }
}

void do_time(char *tail)
{
    struct datetime now;
    if (set_clock(tail, time_read, "Write it like TIME 13:45 or TIME 13:45:00")) {
        dos_gettime(&now);
        printf("The time is %02d:%02d:%02d\n", now.hour, now.minute, now.second);
    }
}

/* ECHO text, ECHO ON, ECHO OFF, ECHO. for an empty line */
void do_echo(char *tail)
{
    char word[6];
    char *text = isspace(*tail) ? tail + 1 : tail;          /* more spaces are part of the text */
    if (*tail == '.' || *tail == ':') {
        puts(tail + 1);
        return;
    }
    if (*next_word(tail, word, sizeof(word)) == 0) {
        if (stricmp(word, "ON") == 0 || stricmp(word, "OFF") == 0) {
            echo_on = stricmp(word, "ON") == 0;
            return;
        }
        if (word[0] == 0 && *skip_blanks(text) == 0) {
            printf("ECHO is %s\n", echo_on ? "on" : "off");
            return;
        }
    }
    puts(text);
}

void do_pause(char *tail)
{
    pause_for_key();                       /* Ctrl+C is noticed by run_simple */
}

void do_rem(char *tail)
{
}

static void set_or_show(const char *name, char *tail)
{
    tail = skip_blanks(tail);
    if (*tail == '=') {
        tail = skip_blanks(tail + 1);
    }
    if (*tail) {
        setenv(name, strcmp(tail, ";") == 0 ? "" : tail);
    } else {
        char *value = getenv(name);
        printf("%s=%s\n", name, value ? value : "");
    }
}

void do_path(char *tail)
{
    set_or_show("PATH", strupr(tail));
}

void do_prompt(char *tail)
{
    tail = skip_blanks(tail);
    setenv("PROMPT", *tail ? tail : "$P$G");
}

static int variable_value(const char *name, int *value)
{
    char *text = getenv(name);
    *value = text ? atoi(text) : 0;        /* as in other shells, a variable that is not set counts as 0 */
    return 1;
}

/* SET /A name=expression, and as in C: SET /A name+=expression, with + - * / or % */
static void set_number(char *text)
{
    char whole[LINE_SIZE];
    char number[12];
    char *name = skip_blanks(text);
    char *equals = strchr(name, '=');
    char *error = NULL;
    char *end;
    int length = 0;
    int operator;
    int value;
    while (isalnum(name[length]) || name[length] == '_') {
        length++;
    }
    end = skip_blanks(name + length);
    operator = strchr("+-*/%", *end) ? *end : 0;
    if (operator) {
        end++;
    }
    if (length == 0 || equals == NULL || end != equals) {
        complain("SET /A looks like this:  SET /A N=N*2+1  or  SET /A N+=1");
        return;
    }
    name[length] = 0;
    if (operator) {
        snprintf(whole, sizeof(whole), "%s%c(%s)", name, operator, equals + 1);
    } else {
        strlcpy(whole, equals + 1, sizeof(whole));
    }
    end = whole;
    value = expression((const char **)&end, &error, variable_value);
    if (error || *end) {
        complain("%s: %s", equals + 1, error ? error : "this is not a complete expression");
        return;
    }
    setenv(strupr(name), itoa(value, number, 10));
}

/* SET, SET name, SET name=value, SET name= */
void do_set(char *tail)
{
    char *text = skip_blanks(tail);
    char *equals;
    int shown = 0;
    if (strnicmp(text, "/A", 2) == 0) {
        set_number(text + 2);
        return;
    }
    equals = strchr(text, '=');
    if (equals) {
        *equals = 0;
        if (*text == 0 || setenv(strupr(text), equals + 1) < 0) {
            complain("SET needs a name in front of the =");
        }
        return;
    }
    text[strcspn(text, " ")] = 0;
    for (int i = 0; envstring(i); i++) {
        if (strnicmp(envstring(i), text, strlen(text)) == 0) {
            puts(envstring(i));
            shown++;
        }
    }
    if (shown == 0) {
        complain("There is no variable %s", text);
    }
}

void do_ver(char *tail)
{
    int version[2];
    dos_version(version);
    printf("TernDOS %d.%d on a TERN-1: T18 processor, 18-trit words, balanced ternary\n", version[0], version[1]);
}

void no_drive(int letter)
{
    complain("There is no drive %c. TernDOS has C: (its own disk) and H: (a shared folder)", letter);
}

void do_vol(char *tail)
{
    struct diskinfo disk;
    char full[PATH_MAX];
    char word[4];
    next_word(tail, word, sizeof(word));
    dos_getcwd(full);
    if (word[0]) {
        full[0] = toupper(word[0]);
    }
    memset(&disk, 0, sizeof(disk));
    if (dos_diskinfo(full[0], &disk) < 0) {
        if (full[0] == 'H') {
            puts("Drive H is a folder on the computer that runs this simulation");
        } else {
            no_drive(full[0]);
        }
        return;
    }
    if (disk.label[0]) {
        printf("Volume in drive %c is %s\n", full[0], disk.label);
    } else {
        printf("Volume in drive %c has no name\n", full[0]);
    }
}

/* --- KILL --- */

static void kill_failed(const char *name, int result)
{
    complain("%s: %s", name, result == E_NOTFOUND ? "there is no such program, KILL alone lists them" :
             result == E_DENIED ? "that is part of the system" : strerror(result));
}

static void kill_by_name(const char *name)
{
    struct procinfo p;
    int pids[27];                          /* as many as there can be */
    int count = 0;
    int me = dos_getpid();
    /* All are found before the first one is killed. The list gets shorter when one ends, and the next would be skipped. */
    for (int i = 0; count < 27 && dos_procinfo(i, &p) > 0; i++) {
        if (p.pid != me && p.state != PROC_ENDED && stricmp(p.name, name) == 0) {
            pids[count++] = p.pid;
        }
    }
    for (int i = 0; i < count; i++) {
        int result = dos_kill(pids[i]);
        if (result < 0 && result != E_NOTFOUND) {      /* that one has ended by itself */
            kill_failed(name, result);
        }
    }
    if (count == 0) {
        complain("%s: no such program is running, KILL alone lists them", name);
    }
}

/* KILL pid|name ...  It is part of the shell and takes no memory, because it must work when a program has taken all of it. */
void do_kill(char *tail)
{
    struct procinfo p;
    char word[18];
    tail = skip_blanks(tail);
    if (*tail == 0) {
        complain("KILL needs the number or the name of a program. These are running:");
        for (int i = 0; dos_procinfo(i, &p) > 0; i++) {
            if (p.base && p.state != PROC_ENDED) {          /* the system itself has no address */
                printf("%5d  %-17s screen %d, %s trytes\n", p.pid, p.name, p.console + 1, grouped(p.size));
            }
        }
        return;
    }
    while (*tail) {
        char *end;
        int pid;
        tail = next_word(tail, word, sizeof(word));
        pid = strtol(word, &end, 10);
        if (end > word && *end == 0) {
            int result = dos_kill(pid);
            if (result < 0) {
                kill_failed(word, result);
            }
        } else {
            kill_by_name(word);
        }
    }
}

/* HELP shows C:\HELP\HELP.TXT, HELP name the file for that command. */
void do_help(char *tail)
{
    static char *same[] = { "CHDIR", "CD", "ERASE", "DEL", "MKDIR", "MD", "RENAME", "REN", "RMDIR", "RD", NULL };
    char word[17];
    char path[PATH_MAX];
    char text[90];
    FILE *f;
    next_word(tail, word, sizeof(word));
    for (int i = 0; same[i]; i += 2) {
        if (stricmp(word, same[i]) == 0) {
            strcpy(word, same[i + 1]);
        }
    }
    snprintf(path, sizeof(path), "C:\\HELP\\%s.TXT", word[0] ? word : "HELP");
    f = fopen(path, "r");
    if (f == NULL) {
        complain("There is no help for %s. HELP alone lists all commands", strupr(word));
        return;
    }
    while (fgets(text, sizeof(text), f)) {
        fputs(text, stdout);
    }
    fclose(f);
}
