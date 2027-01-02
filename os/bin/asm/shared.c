/* shared.c - names that live in a shared library: docs/spec/14-shared-libraries.md. With /SHARED a name that the sources do not define is looked up
   here first, and only what no shared library has comes out of LIBC.ASM. Beside LIBC.ASM stand
       SHARED.IDX   a sorted list  name number offset  of every label; the number is 2 * library, and one more for a variable
       SHARED.REF   how many libraries there are, and for each what a program says about it and which others it needs
       SHARED.ASM   the start code for such programs */
#include "asm.h"

#define MOST 9

struct reference {
    char id[12];                       /* name and version */
    int  checksum;
    int  variables;
    int  counts[3];                    /* 0 in the file, and filled in for the program */
    char digest[16];
    char needs[MOST];
};

#define RECORD (sizeof(struct reference) - MOST)

int sharing;
int shared_count;                      /* libraries that the program needs */
int shared_variables;                  /* trytes of variables of all of them */

static char *index;
static int index_size;
static struct reference *libraries;
static int library_count;
static struct list places[MOST][3];    /* calls, addresses and variables: offsets in the image */
static char needed[MOST];

void shared_open(void)
{
    char path[PATH_MAX];
    int file;
    path_join(path, library_path, "SHARED.IDX");
    index = load_index(path, &index_size);
    path_join(path, library_path, "SHARED.REF");
    file = dos_open(path, O_READ);
    if (index == NULL || file < 0 || dos_read(file, &library_count, 2) != 2 || library_count < 1 || library_count > MOST) {
        fatal("There are no shared libraries in %s. Leave out /SHARED.", library_path);
    }
    libraries = get_memory(library_count * sizeof(struct reference));
    if (dos_read(file, libraries, library_count * sizeof(struct reference)) != library_count * sizeof(struct reference)) {
        fatal("%s is damaged.", path);
    }
    dos_close(file);
    for (int i = 0; i < library_count; i++) {
        for (int k = 0; k < 3; k++) {
            list_start(&places[i][k], sizeof(int), 27);
        }
    }
}

/* The number behind a name in SHARED.IDX, or -1 when no library has it. */
static int number_of(struct name *name, char **more)
{
    int number;
    *more = find_line(index, index_size, name);
    if (*more == NULL) {
        return -1;
    }
    number = strtol(*more, more, 10);
    if (number < 0 || number >= 2 * library_count) {
        fatal("SHARED.IDX and SHARED.REF in %s do not belong together.", library_path);
    }
    return number;
}

int shared_find(struct sym *s)
{
    char *p;
    int number = number_of(s->name, &p);
    if (number < 0) {
        return 0;
    }
    s->kind = S_IMPORT;
    s->section = number;
    s->value = strtol(p + 1, &p, 10);
    return 1;
}

/* The C library would go on with its own function, and only the program would use the new one: memory from one malloc would come back to the other
   free. CC and ProgramBuilder on the host say the same. Names of the other libraries do not count: there it is the same name by chance. To be called
   when all sources were read and nothing out of LIBC.ASM. */
void shared_check(void)
{
    for (int i = -NAME_HALF; i <= NAME_HALF; i++) {
        for (struct name *n = names[i]; n; n = n->next) {
            struct sym *s = n->sym;
            char *more;
            if (s == NULL || s->kind == S_UNDEFINED) {
                continue;
            }
            int number = number_of(n, &more);
            if (number == 0 || number == 1) {
                error_at(s->file, s->line, "'%s' is in a shared library, too, which cannot use the one of a program in place of its own. Leave out /SHARED.", n->text);
            }
        }
    }
}

/* A word of the program at this address waits for a library. from is the number in SHARED.IDX. */
void shared_place(int from, int address, int is_call)
{
    int kind = from % 2 ? 2 : !is_call;
    *(int *)add_item(&places[from / 2][kind]) = address;
    needed[from / 2] = 1;
}

/* Each library stands behind those that it needs itself. So from the last one on, all that are missing come along. */
void shared_settle(void)
{
    for (int i = library_count - 1; i >= 0; i--) {
        if (!needed[i]) {
            continue;
        }
        shared_count++;
        shared_variables += libraries[i].variables;
        for (int k = 0; k < i; k++) {
            needed[k] |= libraries[i].needs[k];
        }
    }
}

/* The part of the .EXE behind the relocations. */
void shared_write(void (*put)(const char *from, int count))
{
    for (int i = 0; i < library_count; i++) {
        struct reference *r = &libraries[i];
        if (!needed[i]) {
            continue;
        }
        for (int k = 0; k < 3; k++) {
            r->counts[k] = places[i][k].count;
        }
        (*put)((char *)r, RECORD);
        for (int k = 0; k < 3; k++) {
            (*put)(places[i][k].items, 2 * places[i][k].count);
        }
    }
}
