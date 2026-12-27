/* TEXT1.C - three bytes of an old text, read in three ways */
#include <stdio.h>
#include <binary.h>

int main(void)
{
    static const char bytes[] = { 90, 129, 114 };
    static const char *const names[] = { "UTF-8", "UTF-16", "", "Latin-1", "CP437" };
    static const int codes[] = { TEXT_CP437, TEXT_LATIN1, TEXT_UTF8 };
    struct bintext job;
    char text[10];

    for (int i = 0; i < 3; i++) {
        int count;
        job.code = codes[i];
        job.replace = '?';
        job.last = 1;
        job.broken = job.foreign = 0;
        count = bin_read_text(text, 9, bytes, 3, &job);
        printf("%-8s", names[codes[i]]);
        for (int k = 0; k < count; k++) {
            printf(" %4d", text[k]);
        }
        printf("   broken places: %d\n", job.broken);
    }
    return 0;
}
