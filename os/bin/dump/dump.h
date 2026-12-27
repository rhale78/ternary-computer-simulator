/* dump.h - the two parts of DUMP. */
#ifndef DUMP_H
#define DUMP_H

struct view {
    const char *name;                  /* the switch */
    int size;                          /* bytes of one number */
    int how;                           /* BIN_SIGNED or 0 */
    int many;                          /* in a row */
    int width;                         /* characters for each */
};

const struct view *view_named(const char *name);           /* NULL: that is none */
/* how: BIN_BIG or 0. Returns the exit code. */
int show_bytes(const char *name, const struct view *v, int how, int start, int left);

#endif
