/* AT - waits for a time and then runs a command, once.   AT [month-day-year] hour:minute[:second] command */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>

static char command[PATH_MAX * 2];

/* A word with blanks had quotes around it, and needs them again. */
static int add_word(const char *word)
{
    int quoted = strchr(word, ' ') != NULL || *word == 0;
    if (strlen(command) + strlen(word) + 4 > sizeof(command)) {
        return 0;
    }
    if (*command) {
        strcat(command, " ");
    }
    strcat(command, quoted ? "\"" : "");
    strcat(command, word);
    strcat(command, quoted ? "\"" : "");
    return 1;
}

static int is_date(const struct datetime *t)
{
    static const char days[] = { 31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31 };
    return t->year >= 1980 && t->year <= 2099 && t->month >= 1 && t->month <= 12 && t->day >= 1
        && t->day <= days[t->month - 1] + (t->month == 2 && t->year % 4 == 0);
}

static void next_day(struct datetime *t)
{
    t->day++;
    if (!is_date(t)) {
        t->day = 1;
        t->month++;
    }
    if (t->month > 12) {
        t->month = 1;
        t->year++;
    }
}

/* Is a at or before b? */
static int has_come(const struct datetime *a, const struct datetime *b)
{
    int days = ((a->year - b->year) * 12 + a->month - b->month) * 31 + a->day - b->day;
    int seconds = ((a->hour - b->hour) * 60 + a->minute - b->minute) * 60 + a->second - b->second;
    return days < 0 || (days == 0 && seconds <= 0);
}

int main(int argc, char **argv)
{
    struct datetime now;
    struct datetime when;
    int next = 1;
    int dated;
    int result;
    if (help_wanted(argc > 2 ? 2 : argc, argv, "AT")) {        /* a later /? belongs to the command */
        return 0;
    }
    dos_gettime(&now);
    when = now;
    dated = argc > 1 && date_read(argv[1], &when);
    next += dated;
    if (argc < next + 2 || !time_read(argv[next], &when) || !is_date(&when) || when.hour > 23 || when.minute > 59 || when.second > 59) {
        fputs("Write it like AT 13:45 command or AT 12-26-2026 13:45 command\n", stderr);
        return 2;
    }
    while (++next < argc) {
        if (!add_word(argv[next])) {
            fputs("AT: the command is too long\n", stderr);
            return 2;
        }
    }
    if (has_come(&when, &now)) {
        if (dated) {
            fputs("AT: that time has passed\n", stderr);
            return 1;
        }
        next_day(&when);
    }
    fprintf(stderr, "Waiting until %d-%02d-%02d %02d:%02d:%02d. Ctrl+C ends it.\n", when.year, when.month, when.day, when.hour, when.minute, when.second);
    result = dos_wait_until(&when);
    return result < 0 ? 1 : system(command);
}
