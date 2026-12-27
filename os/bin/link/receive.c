/* receive.c - LINK RECEIVE: takes one file. Until all of it is there it is called LINKPART, so that a broken transfer
   never replaces a good file. It has the extension of the real one, which decides on drive H whether a file is text.
   It carries the system attribute meanwhile. That tells the next receiver that nobody needs it any more. */
#include "link.h"

#define PATIENCE 2000                      /* ticks without a word before we give up, once a file has begun */
#define UNFINISHED 27                      /* the system attribute */

static char data[BLOCK + 1];
static char part[PATH_MAX];                /* the unfinished file */
static char whole[PATH_MAX];
static FILE *out;
static int expected_size;

/* The next tryte of a block. A message after a pause means that the sender has given this block up: then *instead is
   that message, or DAMAGED, and the result is negative beyond any tryte. */
static int block_tryte(int *instead, int *number)
{
    int start = now();
    int tryte = line_get(PATIENT);
    if (tryte < -9841) {
        *instead = DAMAGED;
    } else if (tryte >= SAY_ASK && tryte <= SAY_BYE && now() - start > HOLD_ON) {
        *instead = line_second(tryte, number) ? tryte : DAMAGED;
        tryte = DAMAGED;
    }
    return tryte;
}

/* What follows an answer: a block (returns SAY_BLOCK), or a message, or nothing. */
static int next_thing(int *number, int *length)
{
    int check;
    int instead;
    int first;
    line_errors(NULL);
    first = line_get(SECOND);
    if (first < -9841) {
        return first;
    }
    if (first != SAY_BLOCK) {
        return line_second(first, number) ? first : DAMAGED;
    }
    first = block_tryte(&instead, number);
    if (first < -9841) {
        return instead;
    }
    *length = block_tryte(&instead, number);
    if (*length < -9841) {
        return instead;
    }
    if (*length < 0 || *length > BLOCK) {
        return DAMAGED;
    }
    *number = first;
    line_wanted = *length + 2;
    check = check_step(check_step(0, first), *length);
    for (int i = 0; i < *length; i++) {
        int tryte = block_tryte(&instead, number);
        if (tryte < -9841) {
            return instead;
        }
        data[i] = tryte;
        check = check_step(check, tryte);
    }
    for (int i = 0; i < 2; i++) {
        int tryte = block_tryte(&instead, number);
        if (tryte < -9841) {
            return instead;
        }
        if (tryte != (char)check) {
            return DAMAGED;
        }
        check >>= 9;
    }
    return SAY_BLOCK;
}

/* A receiver that was killed could not remove its unfinished file. One that is still in use cannot be deleted. */
static void tidy_up(const char *folder)
{
    struct find f;
    char pattern[PATH_MAX];
    path_join(pattern, folder, "LINKPAR?.*");
    for (int ok = find_first(&f, pattern); ok > 0; ok = find_next(&f)) {
        if (f.entry.attr == UNFINISHED && dos_delete(f.path) >= 0) {
            f.index--;                     /* the next one has moved up */
        }
    }
}

/* The first block is "size name". The name comes from another computer, so only the part behind the last \ counts. */
static int begin(int length, const char *folder)
{
    char *name;
    char unfinished[17];
    struct dirent old;
    data[length] = 0;
    expected_size = strtol(data, &name, 10);
    name = path_name(name + (*name == ' '));
    if (*name == 0 || strcmp(name, ".") == 0 || strcmp(name, "..") == 0 || path_haswild(name) || strlen(name) > 16 || strlen(path_extension(name)) > 8) {
        fprintf(stderr, "The other side sends a file without a usable name.\n");
        return 0;
    }
    path_join(whole, folder, name);
    if (path_isdir(whole)) {
        fprintf(stderr, "%s is a directory here.\n", whole);
        return 0;
    }
    if (dos_stat(whole, &old) >= 0 && __trit(old.attr, 1) == 1) {
        fprintf(stderr, "%s is read-only here.\n", whole);
        return 0;
    }
    strcpy(unfinished, "LINKPART");
    strcat(unfinished, path_extension(name));
    path_join(part, folder, unfinished);
    for (int i = '2'; i <= '9' && (stricmp(part, whole) == 0 || path_exists(part)); i++) {
        unfinished[7] = i;                 /* the user has a file of that name, or gets one */
        path_join(part, folder, unfinished);
    }
    out = fopen(part, "w");
    if (out == NULL) {
        perror(part);
        part[0] = 0;
        return 0;
    }
    dos_setattr(part, UNFINISHED);         /* drive H refuses this unless the host is Windows */
    return 1;
}

static int finish(void)
{
    int size = ftell(out);
    int failed = fclose(out) != 0;
    out = NULL;
    if (failed || size != expected_size) {
        fprintf(stderr, "\nThe file is not complete: %d of %d trytes.\n", size, expected_size);
        return 0;
    }
    dos_setattr(part, 0);                  /* first of all: from here on it may be the only copy */
    if (dos_replace(part, whole) < 0) {    /* 2026-12-24: not dos_delete and dos_rename, which leave a moment without either */
        fprintf(stderr, "\n%s cannot be replaced.\n", whole);
        return 0;
    }
    return 1;
}

static int give_up(void)
{
    if (out) {
        fclose(out);
        out = NULL;
    }
    if (part[0]) {
        dos_delete(part);
        part[0] = 0;
    }
    return 1;
}

/* The sender may not have heard our last OK. It asks again until it has, and says goodbye when it has. */
static void part_company(int number)
{
    int about;
    int word;
    do {
        word = line_hear(&about, 500);
        if (word == SAY_ASK && about == number) {
            line_say(SAY_OK, number);
        }
    } while (word == SAY_ASK);
}

int link_receive(const char *folder)
{
    int wanted = 0;                        /* number of the block that comes next */
    int last = -1;
    int listening = 0;                     /* the sender may start a block at any moment: stay awake */
    int silence = 0;
    int quiet = 0;                         /* seconds without a word while listening */
    int received = 0;
    int repeats = 0;
    int number;
    int length;
    if (!path_isdir(folder)) {
        fprintf(stderr, "%s is not a directory\n", folder);
        return 1;
    }
    if (!line_ready("RECEIVE") || !line_open(0)) {
        return 1;
    }
    tidy_up(folder);
    printf("Waiting for LINK SEND on the other computer. Esc stops.");
    fflush(stdout);
    while (1) {
        int word;
        if (listening) {
            word = next_thing(&number, &length);
        } else {
            word = line_hear(&number, 100);
        }
        if (word == CANCELLED || cancelled()) {
            line_say(SAY_STOP, 0);
            fprintf(stderr, "\nStopped.\n");
            return give_up();
        }
        if (word == SILENT) {
            silence += 100;
            listening = listening && ++quiet < 8;
            if (out && silence > PATIENCE) {
                fprintf(stderr, line_cable() == CONNECTED ? "\nThe other side does not send any more.\n" : "\nThe connection is gone.\n");
                return give_up();
            }
            continue;
        }
        silence = 0;
        quiet = 0;
        if (word == DAMAGED) {
            line_flush();
            line_say(SAY_AGAIN, wanted);
            repeats++;
        } else if (word == SAY_ASK && number == 0 && out && wanted > 0 && (last > 0 || received == 0)) {
            /* The sender begins anew, perhaps with another file: its computer was switched off, or it never heard our OK
               for block 0. Only in very long files is this number a later block. */
            give_up();
            wanted = 0;
            last = -1;
            received = 0;
            line_say(SAY_GO, 0);
            listening = 1;
        } else if (word == SAY_ASK && number == wanted) {
            line_say(SAY_GO, wanted);
            listening = 1;
        } else if (word == SAY_STOP) {
            if (out) {
                fprintf(stderr, "\nThe other side has stopped.\n");
                return give_up();
            }
        } else if (number == last) {
            line_say(SAY_OK, last);        /* our OK got lost */
            listening = 1;
        } else if (word == SAY_BLOCK && number == wanted) {
            if (out == NULL) {
                printf("\r\e[K");
                if (!begin(length, folder)) {
                    line_say(SAY_STOP, 0);
                    return give_up();
                }
            } else if (length == 0) {
                if (!finish()) {
                    line_say(SAY_STOP, 0);
                    return give_up();
                }
                line_say(SAY_OK, wanted);
                printf("\nReceived");
                if (repeats) {
                    printf(", %d blocks repeated", repeats);
                }
                printf("\n");
                part_company(wanted);
                return 0;
            } else if (fwrite(data, 1, length, out) != length || fflush(out) != 0) {
                printf("\n");
                perror(part);
                line_say(SAY_STOP, 0);
                return give_up();
            } else {
                received += length;
            }
            printf("\r%s  %d of %d trytes", whole, received, expected_size);
            fflush(stdout);
            line_say(SAY_OK, wanted);
            last = wanted;
            wanted = (wanted + 1) % NUMBERS;
        }
    }
}
