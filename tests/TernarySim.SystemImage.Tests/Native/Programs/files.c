#include <stdio.h>
#include <string.h>
int main(int argc, char **argv)
{
    char line[40];
    int count = 0;
    FILE *f = fopen("TEST.TXT", "w");
    if (f == NULL) {
        puts("no file");
        return 1;
    }
    for (int i = 0; i < 5; i++) {
        fprintf(f, "line %d of %s\n", i, "five");
    }
    fclose(f);
    f = fopen("TEST.TXT", "r");
    while (fgets(line, sizeof line, f)) {
        line[strcspn(line, "\n")] = 0;
        printf("<%s>", line);
        count++;
    }
    fclose(f);
    printf("\n%d %d %s\n", count, argc, argv[argc] ? "?" : "end");
    remove("TEST.TXT");
    return fopen("TEST.TXT", "r") != NULL;
}
