/* PACKED.C - the same text with one, two, three and more characters in a tryte.

   PACKED           packs "TERNARY"
   PACKED some text packs what you type

   A tryte has 19,683 values, and a letter needs only a few of them. The
   program waits at the end, so that you can look: open Registers and memory,
   choose Text and the packing, and go to one of the addresses. */

#include <stdio.h>
#include <string.h>
#include <conio.h>
#include <pack.h>

#define MOST 80
#define KINDS 10

const char *names[KINDS] = {
    "base 64, seven in three trytes", "base 64, two", "small letters, three",
    "capitals, three", "ASCII, two", "Unicode, one", "bytes, seven in four",
    "digits, four", "digits and signs, three", "Unicode, one per word"
};

/* A place of its own for each packing. None needs more than a word for a
   character. */
char packed[KINDS][2 * MOST + 8];

int main(int argc, char **argv)
{
    char text[MOST + 1];
    char back[MOST + 1];
    char self[MOST + 8];
    int kind, i;

    strcpy(text, "TERNARY");
    if (argc > 1) {
        text[0] = 0;
        for (i = 1; i < argc; i++) {
            if (strlen(text) + strlen(argv[i]) + 2 > MOST) {
                break;
            }
            strcat(text, i > 1 ? " " : "");
            strcat(text, argv[i]);
        }
    }
    printf("\"%s\" has %d characters.\n\n", text, strlen(text));
    printf("Characters per tryte              Trytes   Address  Read again\n");
    for (kind = 0; kind < KINDS; kind++) {
        int size = pack(packed[kind], text, strlen(text), kind, 0);
        printf("%-32s", names[kind]);
        if (size < 0) {
            printf("  does not have '%c'\n", text[-1 - size]);
            continue;
        }
        unpack(back, sizeof back, packed[kind], size, kind, NULL);
        printf("%8d %9d  %s\n", size, (int)packed[kind], back);
    }

    /* Here a mark at the beginning tells the reader how the text is packed. */
    i = pack(self, "CAPITALS", 8, PACK_UPPER, PACK_SELF);
    unpack(back, sizeof back, self, i, PACK_SELF_NAMED, NULL);
    printf("\nA text that names its packing begins with a mark: %d %d.\n",
           self[0], self[1]);
    printf("It has %d trytes and says \"%s\".\n", i, back);

    printf("\nPress a key to end.");
    getch();
    putchar('\n');
    return 0;
}
