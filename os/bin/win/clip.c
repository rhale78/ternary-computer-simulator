/* clip.c - the clipboard: one piece of text that all windows share. */
#include "win.h"

char *clip_text;
int clip_length;

int clip_set(const char *text, int length)
{
    char *copy = malloc(length + 1);
    if (copy == NULL) {
        message(I_PROBLEM, "Clipboard", "There is not enough memory to copy that.", "&OK");
        return 0;
    }
    memcpy(copy, text, length);
    copy[length] = 0;
    free(clip_text);
    clip_text = copy;
    clip_length = length;
    return 1;
}
