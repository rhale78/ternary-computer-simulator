/* part.c - a file that is not complete yet. It is called NETPART and has the extension of the real one, which decides on
   drive H whether a file is text. */
#include "netcmd.h"

int part_begin(struct part *p, const char *path, char *why)
{
    char folder[PATH_MAX];
    char name[17];
    struct dirent old;
    char *extension = path_extension(path);
    p->file = NULL;
    p->size = 0;
    if (strlen(extension) > 8 || strlen(path) > PATH_MAX - 17) {
        strcpy(why, "that name is too long");
        return 0;
    }
    if (path_isdir(path)) {
        strcpy(why, "there is a directory of that name");
        return 0;
    }
    if (dos_stat(path, &old) >= 0 && __trit(old.attr, 1) == 1) {
        strcpy(why, "the file there is read-only");
        return 0;
    }
    strcpy(p->whole, path);
    path_folder(path, folder);
    strcpy(name, "NETPART");
    strcat(name, extension);
    if (stricmp(name, path_name(path)) == 0) {
        name[6] = '2';                     /* the real one has that name itself */
    }
    path_join(p->unfinished, folder, name);
    p->file = fopen(p->unfinished, "w");
    if (p->file == NULL) {
        strlcpy(why, strerror(errno), LINE);
        return 0;
    }
    return 1;
}

int part_write(struct part *p, const char *data, int count)
{
    p->size += count;
    return fwrite(data, 1, count, p->file) == count;
}

int part_finish(struct part *p, char *why)
{
    int failed = fclose(p->file) != 0;
    p->file = NULL;
    if (failed || dos_replace(p->unfinished, p->whole) < 0) {   /* 2026-12-24: not dos_delete and dos_rename, see LINK */
        strcpy(why, failed ? "the disk is full" : "the old file cannot be replaced");
        dos_delete(p->unfinished);
        return 0;
    }
    return 1;
}

void part_give_up(struct part *p)
{
    if (p->file) {
        fclose(p->file);
        p->file = NULL;
        dos_delete(p->unfinished);
    }
}

/* Whole sectors go from the memory of the program to the disk without a stop on the way. */
int part_hear(struct stream *s, char *piece)
{
    int have = 0;
    int count = 1;
    while (have < PIECE && (count = stream_read(s, piece + have, PIECE - have)) > 0) {
        have += count;
    }
    return count < 0 ? count : have;
}
