/* files.c - COPY, DEL, REN, TYPE, MD, RD and CD. */
#include "shell.h"

#define COPY_BUFFER 7290                   /* ten sectors */
#define COPY_ALONE  (162 * 729)            /* what the disk copies by itself between two looks at Ctrl+C: 24 milliseconds */

static int is_folder(struct dirent *entry)
{
    return __trit(entry->attr, 0) == 1;
}

/* Makes a new name from an old one and a pattern: REN *.C *.BAK turns X.C into X.BAK. The part before the dot
   and the part after it are handled on their own; * takes the rest of a part, ? takes one character. */
static void fill_part(const char *from, int count, const char *pattern, int pattern_count, char *to)
{
    int i = 0;
    int end = strlen(to);
    while (pattern_count-- > 0) {
        int c = *pattern++;
        if (c == '*') {
            while (i < count) {
                to[end++] = from[i++];
            }
        } else if (c == '?') {
            if (i < count) {
                to[end++] = from[i++];
            }
        } else {
            to[end++] = c;
            i++;
        }
    }
    to[end] = 0;
}

static void fill_name(const char *from, const char *pattern, char *to)
{
    const char *from_dot = path_extension(from);
    const char *dot = path_extension(pattern);
    char work[2 * PATH_MAX];
    work[0] = 0;
    fill_part(from, from_dot - from, pattern, dot - pattern, work);
    if (*dot) {
        strcat(work, ".");
        fill_part(from_dot + (*from_dot == '.'), strlen(from_dot + (*from_dot == '.')), dot + 1, strlen(dot + 1), work);
    }
    strlcpy(to, work, PATH_MAX);
}

/* The same file, however it is written? COPY A.TXT A.TXT would empty it before reading it. */
static int same_place(const char *a, const char *b)
{
    char full_a[PATH_MAX];
    char full_b[PATH_MAX];
    path_full(full_a, a);
    path_full(full_b, b);
    return stricmp(full_a, full_b) == 0;
}

/* Is the folder there that a new file should go into? "NODIR\\" alone would make a file called NODIR. */
static int has_folder(const char *path)
{
    char folder[PATH_MAX];
    path_folder(path, folder);
    if (path_isdir(folder)) {
        return 1;
    }
    complain("Directory not found: %s", folder);
    return 0;
}

/* Copies until the end of `from`. Returns 1 when all went well. */
static int pour(int from, int to, const char *to_name)
{
    char *buffer = malloc(COPY_BUFFER);
    int result = E_NOMEM;
    int from_file = dos_seek(from, 0, SEEK_CUR) >= 0;       /* otherwise the keys belong to the copy */
    while (buffer) {
        int count = from_file ? dos_filecopy(from, to, COPY_ALONE) : 0;
        int done = count;
        if (count == 0) {
            count = dos_read(from, buffer, COPY_BUFFER);
        }
        result = count;
        while (done < count) {
            result = dos_write(to, buffer + done, count - done);
            if (result <= 0) {
                result = result ? result : E_DISKFULL;
                break;
            }
            done += result;
        }
        if (count <= 0 || result < 0) {
            break;
        }
        if (from_file && interrupted()) {
            result = E_INTR;
            break;
        }
    }
    free(buffer);
    if (result < 0) {
        explain(to_name, result);
    }
    if (result == E_UNFIT) {
        puts("COPY /T makes a .TRB file, which keeps every tryte");
    }
    return result >= 0;
}

static int finish_copy(int output, const char *to)
{
    int result = dos_close(output);
    if (result < 0) {
        explain(to, result);
    }
    return result >= 0;
}

static int form;                           /* COPY /A /B /T: O_TEXT, O_BYTES, O_TRITS, or 0 */

static int on_host(const char *path)
{
    char full[PATH_MAX];
    path_full(full, path);
    return toupper(full[0]) == 'H';
}

static int is_trits(const char *path)
{
    return stricmp(path_extension(path), ".TRB") == 0;
}

/* COPY /T gives every file on drive H the ending .TRB. Without it, or with a name cut to 16 characters, the way back
   would not work by itself. */
static int add_trits(char *to)
{
    if (form != O_TRITS || !on_host(to) || is_trits(to)) {
        return 1;
    }
    if (strlen(path_name(to)) > 12 || strlen(to) + 5 > PATH_MAX) {
        complain("%s.TRB is too long: a name has at most 16 characters. Copy it to a shorter name", path_name(to));
        return 0;
    }
    strcat(to, ".TRB");
    return 1;
}

static int joined = -1;                    /* the file that several others go into, as long as it is open */

/* A file that did not get all of its content is not left behind: the old one comes back, or none. */
static int copy_one(const char *from, const char *to, int mode, int joining)
{
    int input;
    int output;
    int ok = 0;
    if (same_place(from, to)) {
        complain("%s cannot be copied onto itself", from);
        return 0;
    }
    input = dos_open(from, O_READ + (form == O_TRITS && on_host(to) ? 0 : form));       /* /T is about the new file then */
    if (input < 0) {
        explain(from, input);
        return 0;
    }
    output = joined >= 0 ? joined : form ? dos_open(to, mode + form) : dos_opencopy(to, mode, input);
    if (output < 0) {
        explain(to, output);
    } else {
        ok = pour(input, output, to);
        joined = joining && ok ? output : -1;
        if (!ok) {
            dos_discard(output);
        } else if (!joining) {
            ok = finish_copy(output, to);
        }
    }
    dos_close(input);
    return ok;
}

/* Copies every file that matches `source`. When joining, all of them go into one file. Afterwards *started is 1 when
   that file was begun, and -1 when it was given up. */
static int copy_group(char *source, const char *target, int into_folder, int joining, int *started)
{
    char name[PATH_MAX];
    char to[PATH_MAX];
    char inside[PATH_MAX];
    char *list;
    int copied = 0;
    int error;
    if (stricmp(source, "CON") == 0) {     /* the keyboard, until Ctrl+Z */
        strlcpy(to, target, PATH_MAX);
        copied = add_trits(to) && copy_one(source, to, *started && joining ? O_APPEND : O_CREATE, joining);
        *started = copied || !joining ? 1 : -1;
        return copied;
    }
    if (!path_haswild(source) && path_isdir(source)) {      /* a folder means all files in it */
        path_join(inside, source, "*");
        source = inside;
    }
    list = list_names(source, 0, &error);
    for (char *from = list; from && *from && !error; from += strlen(from) + 1) {
        if (into_folder) {
            path_join(to, target, path_name(from));
            /* What is unpacked on the way gets back the name it had before COPY /T. */
            if ((form == 0 || form == O_TRITS) && is_trits(to) && on_host(from) && !on_host(to) && path_extension(to) > path_name(to)) {
                to[strlen(to) - 4] = 0;
            }
        } else if (path_haswild(target)) {
            path_folder(target, to);
            fill_name(path_name(from), path_name(target), name);
            strlcat(to, name, PATH_MAX);
        } else {
            strlcpy(to, target, PATH_MAX);
        }
        if (!add_trits(to)) {
            *started = joining ? -1 : *started;
            break;
        }
        if (joining && same_place(from, to)) {
            continue;                      /* COPY *.TXT ALL.TXT must not read what it writes */
        }
        if (path_haswild(source)) {
            puts(from);
        }
        if (!copy_one(from, to, joining && *started ? O_APPEND : O_CREATE, joining)) {
            *started = joining ? -1 : *started;
            break;
        }
        *started = 1;
        copied++;
    }
    if (error) {
        explain(source, error);
    } else if (*list == 0) {
        complain("File not found: %s", source);
    }
    free(list);
    return copied;
}

/* Puts spaces around every + so that it becomes a word of its own. */
static void separate_plus(const char *from, char *to, int size)
{
    int quoted = 0;
    while (*from && size > 4) {
        if (*from == '"') {
            quoted = !quoted;
        }
        if (*from == '+' && !quoted) {
            *to++ = ' ';
            *to++ = '+';
            *to++ = ' ';
            size -= 3;
        } else {
            *to++ = *from;
            size--;
        }
        from++;
    }
    *to = 0;
}

/* COPY from [+ from ...] [to] */
void do_copy(char *tail)
{
    char *spaced = malloc(2 * LINE_SIZE);
    struct args *a = malloc(sizeof(struct args));
    char *target = ".";
    int copied = 0;
    int started = 0;
    int sources = 1;                       /* words that belong to the sources, + included */
    int joining;
    int into_folder;
    if (spaced == NULL || a == NULL) {
        explain("COPY", E_NOMEM);
        free(spaced);
        free(a);
        return;
    }
    separate_plus(tail, spaced, 2 * LINE_SIZE);
    split_args(a, spaced);
    while (sources + 1 < a->count && strcmp(a->item[sources], "+") == 0) {
        sources += 2;
    }
    if (a->count == 0 || a->count > sources + 1 || strcmp(a->item[a->count - 1], "+") == 0) {
        complain("COPY needs a file and a place to put it. Try HELP COPY");
        free(spaced);
        free(a);
        return;
    }
    /* The DOS switches Y and V (do not ask, verify) change nothing here. */
    form = has_switch(a, 'A') ? O_TEXT : has_switch(a, 'B') ? O_BYTES : has_switch(a, 'T') ? O_TRITS : 0;
    joining = sources > 1;
    if (has_switch(a, 'A') + has_switch(a, 'B') + has_switch(a, 'T') > 1) {
        complain("COPY takes only one of /A, /B and /T");
        sources = 0;
    } else if (form == O_TRITS && joining && a->count == sources) {
        complain("COPY /T needs a place to put the file");
        sources = 0;
    }
    if (sources == 0 || !check_switches(a, "YVABT", "COPY")) {
        free(spaced);
        free(a);
        return;
    }
    if (a->count > sources) {
        target = a->item[sources];
        into_folder = path_isdir(target);
        if (!into_folder && !has_folder(target)) {
            free(spaced);
            free(a);
            return;
        }
        /* Many files into one name that is not a folder: they are joined, too. */
        joining = !into_folder && (joining || !path_haswild(target) &&
                                   (path_haswild(a->item[0]) || path_isdir(a->item[0])));
        for (int i = 0; i < sources && started >= 0; i += 2) {
            copied += copy_group(a->item[i], target, into_folder, joining, &started);
        }
    } else if (joining) {                  /* COPY A+B : B is added to the end of A */
        target = a->item[0];
        started = 1;
        copied = 1;
        for (int i = 2; i < sources && started >= 0; i += 2) {
            copied += copy_group(a->item[i], target, 0, 1, &started);
        }
    } else {
        copied = copy_group(a->item[0], target, 1, 0, &started);
    }
    if (joined >= 0 && !finish_copy(joined, target)) {
        started = -1;
    }
    joined = -1;
    if (started < 0) {
        copied = 0;                        /* those that did fit are gone with the rest */
    }
    printf("%9d file%s %s\n", copied, copied == 1 ? "" : "s", joining ? "joined" : "copied");
    free(spaced);
    free(a);
}

/* DEL name ... [/Q] */
void do_del(char *tail)
{
    struct args *a = malloc(sizeof(struct args));
    char pattern[PATH_MAX];
    if (a == NULL) {
        explain("DEL", E_NOMEM);
        return;
    }
    split_args(a, tail);
    if (a->count == 0) {
        complain("DEL needs the name of a file. Try HELP DEL");
    }
    for (int i = 0; i < a->count && check_switches(a, "Q", "DEL"); i++) {
        char *list;
        int error;
        strlcpy(pattern, a->item[i], PATH_MAX);
        if (!path_haswild(pattern) && path_isdir(pattern)) {
            path_join(pattern, pattern, "*.*");             /* a folder means everything in it */
        }
        if ((strcmp(path_name(pattern), "*.*") == 0 || strcmp(path_name(pattern), "*") == 0) &&
            !has_switch(a, 'Q') && !ask_yes("Delete all files that match %s", pattern)) {
            continue;
        }
        list = list_names(pattern, 0, &error);
        if (error) {
            explain(pattern, error);       /* half a list is no reason to delete half the files */
        } else if (*list == 0) {
            complain("File not found: %s", a->item[i]);
        }
        for (char *name = list; !error && *name && !interrupted(); name += strlen(name) + 1) {
            int result = dos_delete(name);
            if (result < 0) {
                explain(name, result);
            }
        }
        free(list);
    }
    free(a);
}

/* REN old new : the new name has no folder. */
void do_ren(char *tail)
{
    struct args *a = malloc(sizeof(struct args));
    char name[PATH_MAX];
    char to[PATH_MAX];
    char *list;
    int error;
    if (a == NULL) {
        explain("REN", E_NOMEM);
        return;
    }
    split_args(a, tail);
    if (a->count != 2 || path_name(a->item[1]) != a->item[1]) {
        complain("REN needs the old name and the new name, the new one without a folder. Try HELP REN");
        free(a);
        return;
    }
    list = list_names(a->item[0], 1, &error);
    if (error) {
        explain(a->item[0], error);
    } else if (*list == 0) {
        complain("File not found: %s", a->item[0]);
    }
    for (char *from = list; !error && *from; from += strlen(from) + 1) {
        int result;
        fill_name(path_name(from), a->item[1], name);
        path_folder(from, to);
        strlcat(to, name, PATH_MAX);
        result = strcmp(from, to) == 0 ? 0 : dos_rename(from, to);
        if (result < 0) {
            explain(to, result);
            break;
        }
    }
    free(list);
    free(a);
}

/* TYPE name ... */
void do_type(char *tail)
{
    struct args *a = malloc(sizeof(struct args));
    struct find *f = malloc(sizeof(struct find));
    char *buffer = malloc(BUFSIZ);
    if (a && f && buffer) {
        split_args(a, tail);
        if (a->count == 0) {
            complain("TYPE needs the name of a file. Try HELP TYPE");
        }
        for (int i = 0; i < a->count && !broken; i++) {
            int seen = 0;
            for (int ok = find_first(f, a->item[i]); ok > 0 && !broken; ok = find_next(f)) {
                int handle;
                int count;
                if (is_folder(&f->entry)) {
                    continue;
                }
                seen++;
                if (path_haswild(a->item[i])) {
                    printf("\n--- %s ---\n", f->path);
                }
                handle = dos_open(f->path, O_READ);
                if (handle < 0) {
                    explain(f->path, handle);
                    continue;
                }
                while ((count = dos_read(handle, buffer, BUFSIZ)) > 0 && !interrupted()) {
                    fwrite(buffer, 1, count, stdout);
                }
                dos_close(handle);
            }
            if (seen == 0) {
                complain(path_isdir(a->item[i]) ? "%s is a directory. DIR shows what is in it" : "File not found: %s",
                         a->item[i]);
            }
        }
    }
    free(a);
    free(f);
    free(buffer);
}

/* MD path : makes the folders on the way, too. */
void do_md(char *tail)
{
    struct args a;
    char path[PATH_MAX];
    split_args(&a, tail);
    if (a.count == 0) {
        complain("MD needs a name for the new directory. Try HELP MD");
    }
    for (int i = 0; i < a.count; i++) {
        int result;
        strlcpy(path, a.item[i], PATH_MAX);
        for (char *p = path + 1; *p; p++) {
            if ((*p == '\\' || *p == '/') && p[-1] != ':' && p[1]) {
                int separator = *p;
                *p = 0;
                if (!path_isdir(path)) {
                    dos_mkdir(path);
                }
                *p = separator;
            }
        }
        result = dos_mkdir(path);
        if (result < 0) {
            explain(path, result);
        }
    }
}

/* Would removing this folder take the ground from under our feet? Must be known before anything is deleted. */
static int may_remove(const char *path)
{
    char full[PATH_MAX];
    char here[PATH_MAX];
    int length;
    path_full(full, path);
    length = strlen(full);
    if (length == 3) {
        complain("%s is the whole disk, and RD does not remove that", full);
        return 0;
    }
    dos_getcwd(here);
    if (strnicmp(here, full, length) == 0 && (here[length] == 0 || here[length] == '\\')) {
        complain("You are in %s. Go somewhere else with CD before you remove it", here);
        return 0;
    }
    return 1;
}

/* On drive H: the system only says "failed" when a folder is not empty, so we look for ourselves. */
static int remove_empty(const char *path)
{
    struct dirent entry;
    int result = dos_rmdir(path);
    return result == E_FAILED && dos_readdir(path, 0, &entry) > 0 ? E_NOTEMPTY : result;
}

/* Deletes a folder and all that is in it. The first entry is taken until none is left. */
static int remove_tree(const char *path)
{
    struct dirent entry;
    char name[17];
    char *inside;
    int result = remove_empty(path);
    if (result != E_NOTEMPTY) {
        return result;                     /* it was empty, or somebody is using it: then nothing is deleted */
    }
    inside = malloc(PATH_MAX);
    result = inside ? 1 : E_NOMEM;
    while (result >= 0 && (result = dos_readdir(path, 0, &entry)) > 0) {
        entry_name(&entry, name);
        path_join(inside, path, name);
        result = is_folder(&entry) ? remove_tree(inside) : dos_delete(inside);
        if (result < 0) {
            explain(inside, result);
        }
    }
    free(inside);
    return result < 0 ? result : dos_rmdir(path);
}

/* RD path [/S] [/Q] */
void do_rd(char *tail)
{
    struct args *a = malloc(sizeof(struct args));
    if (a == NULL) {
        return;
    }
    split_args(a, tail);
    if (a->count == 0) {
        complain("RD needs the name of a directory. Try HELP RD");
    }
    for (int i = 0; i < a->count && check_switches(a, "SQ", "RD"); i++) {
        char *path = a->item[i];
        int result;
        if (!may_remove(path)) {
            continue;
        }
        if (!has_switch(a, 'S')) {
            result = remove_empty(path);
            if (result == E_NOTEMPTY) {
                complain("%s is not empty. RD /S removes it with everything in it", path);
                continue;
            }
        } else if (!path_isdir(path)) {
            result = E_NOTFOUND;
        } else if (has_switch(a, 'Q') || ask_yes("Remove %s and everything in it", path)) {
            result = remove_tree(path);
        } else {
            continue;
        }
        if (result < 0) {
            explain(path, result);
        }
    }
    free(a);
}

/* Names match without regard to capitals, and the system remembers a path as it was typed. For the prompt the
   real spelling looks better, so each part is replaced by the name on the disk, which has the same length. */
static void spell_folder(void)
{
    struct dirent entry;
    char path[PATH_MAX];
    char name[17];
    int start = 3;                         /* behind "C:\" */
    dos_getcwd(path);
    while (path[start]) {
        int end = start + strcspn(path + start, "\\");
        int separator = path[end];
        path[end] = 0;
        if (dos_stat(path, &entry) >= 0) {
            entry_name(&entry, name);
            if (strlen(name) == end - start) {
                memcpy(path + start, name, end - start);
            }
        }
        path[end] = separator;
        start = end + (separator != 0);
    }
    dos_chdir(path);
}

/* CD [path], and "H:" */
void do_cd(char *tail)
{
    char path[PATH_MAX];
    next_word(tail, path, sizeof(path));   /* no switches here, so /BIN is a path */
    if (path[0] == 0) {
        dos_getcwd(path);
        puts(path);
    } else {
        int result = dos_chdir(path);
        int drive = path[1] == ':' ? toupper(path[0]) : 'C';
        if (result < 0 && drive != 'C' && drive != 'H') {
            no_drive(drive);
        } else if (result == E_NOTFOUND) {
            complain("Directory not found: %s", path);
        } else if (result < 0) {
            explain(path, result);
        } else {
            spell_folder();
        }
    }
}
