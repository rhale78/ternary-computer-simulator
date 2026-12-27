/* tools.h - what the small programs of the prompt have in common: switches, lines of any length, copies that are
   whole or not there, and a walk through folders. */
#ifndef TOOLS_H
#define TOOLS_H

#include <stdio.h>
#include <dos.h>

/* Takes the switches out of argv: /I, /I/N, and /20 or /+20 when `known` has a '#' or a '+'. Their places in argv are
   NULL afterwards. Returns 0, or -1 after a message about a switch that is not in `known`. A path such as /T/LIST.TXT
   is no switch. */
int   tool_switches(int argc, char **argv, const char *known, const char *program);
int   tool_has(int letter);                      /* was this switch there? A capital letter, '#' or '+' */
extern int tool_number;                          /* what stood behind the slash of /20 or /+20 */

/* The next line with its \n, however long it is, or NULL at the end. *length counts it, because a file may have a 0 in
   it. NULL and *length -1: no memory. The text is good until the next call. */
char *tool_line(FILE *f, int *length);

/* "path: why" on stderr, behind what was printed before. */
void  tool_error(const char *path, int error);

int   tool_isfolder(const struct dirent *entry);
int   tool_sameplace(const char *a, const char *b);      /* one file, however it is written? */
int   tool_inside(const char *path, const char *folder); /* in this folder, or the folder itself? */

/* Copies one file. The old file `to` stays as it was when that does not work out. 0 or an error */
int   tool_copy(const char *from, const char *to);
/* 1 when both files have the same content, 0 when not, or an error. Drive H keeps one byte for each tryte of some
   files, so a copy there can be another one than what was written. */
int   tool_equal(const char *a, const char *b);

/* A name beside `to` that nobody has, with the same ending, because on H the ending says how the content is kept. For a
   file that is put in the place of `to` with dos_replace() when it is complete. 0 or an error */
int   tool_sparename(const char *to, char *spare);

/* Calls visit(path, entry) for every file that matches the pattern, and with `deep` also for those in the folders below.
   With WALK_FOLDERS it is called for those folders as well, before their files.
   The name of a folder means all that is in it. visit returns 0 to go on. Returns the number of files, or an error. */
#define WALK_FOLDERS 2
int   tool_walk(const char *pattern, int deep, int (*visit)(const char *path, struct dirent *entry));

/* For programs that have opened the screen with con_open(): shows C:\HELP\name.TXT in a window until a key comes. */
void  tool_helpwindow(const char *name);

#endif
