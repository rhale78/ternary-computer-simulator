#include <stdio.h>
#include <string.h>
#include <stdlib.h>
#include <ctype.h>
static int by_name(const void *a, const void *b)
{
    return strcmp(*(char **)a, *(char **)b);
}

static char *reverse(char *s)
{
    for (int i = 0, j = strlen(s) - 1; i < j; i++, j--) {
        char c = s[i];
        s[i] = s[j];
        s[j] = c;
    }
    return s;
}

int main(void)
{
    char *words[] = { "pear", "apple", "fig", "orange", "plum", "banana" };
    char line[80];
    int count = sizeof words / sizeof words[0];
    qsort(words, count, sizeof(char *), by_name);
    line[0] = 0;
    for (int i = 0; i < count; i++) {
        strcat(line, words[i]);
        strcat(line, i + 1 < count ? "," : ".");
    }
    puts(line);
    for (char *p = line; *p; p++) {
        *p = toupper(*p);
    }
    puts(line);
    for (char *w = strtok(line, ",."); w; w = strtok(NULL, ",.")) {
        printf("%s ", reverse(w));
    }
    printf("\n%d %d\n", atoi("-12345") + 1, (int)strtol("77", NULL, 8));
    printf("[%5d|%-5d|%05d|%x|%c|%s|%%]\n", 42, 42, 42, 255, 'c', "s");
    puts("tab\there \"quoted\" \\ \u{2550}");
    return strlen("0123456789");
}
