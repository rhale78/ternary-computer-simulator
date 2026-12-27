/* CAL - a calendar.   CAL [month] [year] [/S] */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <tools.h>

#define WIDTH 20                           /* of a month: seven days with two places each */
#define FIRST_YEAR 1583                    /* the first whole year of the calendar we have */

static char *months[] = { "January", "February", "March", "April", "May", "June", "July", "August", "September",
                          "October", "November", "December" };
static struct datetime now;
static int marking;                        /* today stands out, when this goes to the screen */

static int is_leap(int year)
{
    return year % 4 == 0 && (year % 100 != 0 || year % 400 == 0);
}

static int days_in(int month, int year)
{
    return month == 2 ? 28 + is_leap(year) : 30 + (month + month / 8) % 2;
}

/* The place of the first day in its week: 0 is the day a week begins with. */
static int first_place(int month, int year)
{
    int before = year - 1;
    int days = before * 365 + before / 4 - before / 100 + before / 400;      /* 1 January of year 1 was a Monday */
    for (int i = 1; i < month; i++) {
        days += days_in(i, year);
    }
    return (days + tool_has('S')) % 7;
}

/* One of the six rows of a month, always WIDTH wide. */
static void week(int month, int year, int row)
{
    int day = row * 7 - first_place(month, year) + 1;
    for (int i = 0; i < 7; i++, day++) {
        int today = marking && day == now.day && month == now.month && year == now.year;
        if (i) {
            putchar(' ');
        }
        if (day < 1 || day > days_in(month, year)) {
            printf("  ");
        } else {
            printf(today ? "\e[30;102m%2d\e[0m" : "%2d", day);
        }
    }
}

static void centre(const char *text)
{
    int left = (WIDTH - strlen(text)) / 2;
    printf("%*s%-*s", left, "", WIDTH - left, text);
}

static char *head(void)
{
    return tool_has('S') ? "Su Mo Tu We Th Fr Sa" : "Mo Tu We Th Fr Sa Su";
}

static void show_month(int month, int year)
{
    char title[30];
    sprintf(title, "%s %d", months[month - 1], year);
    centre(title);
    printf("\n%s\n", head());
    for (int row = 0; row < 6; row++) {
        week(month, year, row);
        putchar('\n');
    }
}

static void show_year(int year)
{
    printf("%34d\n", year);
    for (int month = 1; month <= 12; month += 3) {
        putchar('\n');
        for (int i = 0; i < 3; i++) {
            centre(months[month + i - 1]);
            printf(i < 2 ? "    " : "\n");
        }
        printf("%s    %s    %s\n", head(), head(), head());
        for (int row = 0; row < 6; row++) {
            for (int i = 0; i < 3; i++) {
                week(month + i, year, row);
                printf(i < 2 ? "    " : "\n");
            }
        }
    }
}

/* A month by number or by at least three letters of its name, or 0. */
static int read_month(const char *word)
{
    char *end;
    int number = strtol(word, &end, 10);
    if (*word && *end == 0) {
        return number >= 1 && number <= 12 ? number : 0;
    }
    for (int i = 0; i < 12 && strlen(word) >= 3; i++) {
        if (strnicmp(word, months[i], strlen(word)) == 0) {
            return i + 1;
        }
    }
    return 0;
}

int main(int argc, char **argv)
{
    char *words[2];
    int count = 0;
    int month = 0;
    int year;
    if (help_wanted(argc, argv, "CAL")) {
        return 0;
    }
    if (tool_switches(argc, argv, "S", "CAL") < 0) {
        return 2;
    }
    dos_gettime(&now);
    marking = isatty(1);
    year = now.year;
    for (int i = 1; i < argc; i++) {
        if (argv[i] && count == 2) {
            fprintf(stderr, "CAL takes a month and a year. Try HELP CAL\n");
            return 2;
        }
        if (argv[i]) {
            words[count++] = argv[i];
        }
    }
    if (count == 0) {
        month = now.month;
    } else {
        month = read_month(words[0]);
        if (count == 2 || month == 0) {
            char *end;
            year = strtol(words[count - 1], &end, 10);
            if (*end || count == 2 && month == 0 || year < FIRST_YEAR || year > 9999) {
                fprintf(stderr, count == 2 && month == 0 ? "%s is no month\n" : "%s is no month, and no year from 1583 to 9999\n",
                        words[count == 2 && month == 0 ? 0 : count - 1]);
                return 2;
            }
        }
    }
    if (month) {
        show_month(month, year);
    } else {
        show_year(year);
    }
    return 0;
}
