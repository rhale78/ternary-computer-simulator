/* PACK - puts files into an archive, smaller than they are, and takes them out again.
   PACK A archive name [name ...]    PACK X archive [to] [/Y]    PACK L archive    PACK T archive */
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include "pack.h"

#define ATTRIBUTES 39                      /* 3 + 9 + 27 */

static char archive[PATH_MAX];
static int failed;

static void complain(const char *path, int error)
{
    if (error == E_SPOILED || error == E_LOST) {
        fflush(stdout);
        fprintf(stderr, "%s: damaged\n", path);
    } else {
        tool_error(path, error);
    }
    failed = 1;
}

static int percent(int part, int whole)
{
    return whole == 0 ? 100 : whole > 1000000 ? part / (whole / 100) : part * 100 / whole;
}

static void show_sizes(int size, int packed, const char *name)
{
    printf("%10d %9d %4d%%  %s\n", size, packed, percent(packed, size), name);
}

/* --- adding --- */

struct job { char *path; char *name; struct dirent entry; };

static struct job *jobs;
static int job_count;
static int skip;                           /* how much of a path does not belong into the archive */
static char prefix[18];

static int remember(const char *path, struct dirent *entry)
{
    char name[PATH_MAX + 18];
    if (job_count % 27 == 0) {
        struct job *more = realloc(jobs, (job_count + 27) * sizeof(struct job));
        if (more == NULL) {
            complain(path, E_NOMEM);
            return 1;
        }
        jobs = more;
    }
    sprintf(name, "%s%s", prefix, path + skip);
    if (tool_sameplace(path, archive)) {
        return 0;
    }
    if (strlen(name) >= PATH_MAX) {
        complain(path, E_INVALID);
        return 0;
    }
    jobs[job_count].path = strdup(path);
    jobs[job_count].name = strdup(name);
    jobs[job_count].entry = *entry;
    if (jobs[job_count].path == NULL || jobs[job_count].name == NULL) {
        complain(path, E_NOMEM);
        return 1;
    }
    job_count++;
    return 0;
}

/* A directory comes with its name and all that is below it, files only with the name behind the last \. */
static void collect(const char *word)
{
    char full[PATH_MAX];
    struct dirent entry;
    int found;
    prefix[0] = 0;
    if (*word && !path_haswild(path_name(word)) && path_isdir(word)) {
        path_full(full, word);
        skip = strlen(full) + (full[strlen(full) - 1] != '\\');
        if (strcmp(word, ".") != 0 && full[3]) {
            skip -= strlen(path_name(full)) + 1;
            if (dos_stat(full, &entry) >= 0 && remember(full, &entry)) {
                return;
            }
        }
        found = tool_walk(full, WALK_FOLDERS, remember);
        found += found == 0;               /* an empty one is something, too */
    } else {
        skip = path_name(word) - word;
        found = tool_walk(word, 0, remember);
    }
    if (found <= 0) {
        complain(word, found ? found : E_NOTFOUND);
    }
}

static int is_new(const char *name)
{
    for (int i = 0; i < job_count; i++) {
        if (stricmp(jobs[i].name, name) == 0) {
            return 1;
        }
    }
    return 0;
}

/* The members of the old archive that do not get a new content. Returns how many, or an error. */
static int keep_old(FILE *old, FILE *f)
{
    struct member m;
    int kept = 0;
    int result = archive_check(old) ? 0 : E_LOST;
    while (result == 0 && (result = member_read(old, &m)) == 0 && m.kind != 'E') {
        int size;
        int packed;
        if (is_new(m.name)) {
            result = m.kind == 'F' ? content_read(old, NULL, 0, &size, &packed) : 0;
            continue;
        }
        member_write(f, &m);
        result = m.kind == 'F' ? content_copy(old, f) : 0;
        kept++;
    }
    return result < 0 ? result : kept;
}

static int add_one(FILE *f, struct job *j, int *all, int *all_packed)
{
    struct member m;
    int size;
    int packed;
    int result;
    FILE *from = NULL;
    m.kind = tool_isfolder(&j->entry) ? 'D' : 'F';
    if (m.kind == 'F') {
        from = fopen(j->path, "r");
        if (from == NULL) {
            complain(j->path, errno);
            return 0;                      /* the others go in without it */
        }
    }
    strcpy(m.name, j->name);
    m.attr = j->entry.attr;
    m.date = j->entry.date;
    m.time = j->entry.time;
    member_write(f, &m);
    if (m.kind == 'D') {
        return 1;
    }
    result = content_write(f, from, &size, &packed);
    fclose(from);
    if (result < 0) {
        complain(j->path, result);
        return result;
    }
    show_sizes(size, packed, m.name);
    *all += size;
    *all_packed += packed;
    return 1;
}

/* The new archive is written beside the old one and takes its place when it is complete. */
static void add(char **words, int count)
{
    char spare[PATH_MAX];
    FILE *f;
    FILE *old;
    int members = 0;
    int added = 0;
    int all = 0;
    int all_packed = 0;
    int result = 0;
    for (int i = 0; i < count; i++) {
        collect(words[i]);
    }
    if (job_count == 0) {
        fprintf(stderr, "There is nothing to pack\n");
        failed = 1;
        return;
    }
    result = tool_sparename(archive, spare);
    f = result < 0 ? NULL : fopen(spare, "w");
    if (f == NULL) {
        complain(archive, result < 0 ? result : errno);
        return;
    }
    dos_temporary(spare);
    archive_begin(f);
    old = fopen(archive, "r");
    if (old) {
        members = keep_old(old, f);
        fclose(old);
        if (members < 0) {
            complain(archive, members);
            result = members;
        }
    } else if (path_exists(archive)) {
        complain(archive, errno);
        result = errno;
    }
    for (int i = 0; i < job_count && result >= 0; i++) {
        result = add_one(f, &jobs[i], &all, &all_packed);
        added += result > 0;
    }
    if (result >= 0) {
        archive_end(f, members + added);
        result = ferror(f) ? errno : 0;
    }
    if (fclose(f) < 0 && result >= 0) {
        complain(archive, errno);
        result = errno;
    }
    if (result >= 0) {
        result = dos_replace(spare, archive);
        if (result < 0) {
            complain(archive, result);
        }
    }
    if (result < 0) {
        dos_delete(spare);
        fprintf(stderr, "%s is as it was before\n", archive);
        return;
    }
    show_sizes(all, all_packed, "in all");
}

/* --- taking out --- */

/* May this name be used? It must lead to a place below the folder: no drive, no \ in front, no .. on the way. A name that
   PACK did not write is no accident, so there is no attempt to make a good one of it. */
static int is_safe(const char *name)
{
    if (strpbrk(name, ":/*?<>|\"")) {
        return 0;
    }
    while (*name) {
        int length = strcspn(name, "\\");
        if (length == 0 || name[0] == '.' && (length == 1 || length == 2 && name[1] == '.')) {
            return 0;
        }
        for (int i = 0; i < length; i++) {
            if (name[i] <= ' ') {
                return 0;
            }
        }
        if (path_isdevice(name, length)) {
            return 0;
        }
        name += length;
        if (*name == '\\') {
            name++;
            if (*name == 0) {
                return 0;
            }
        }
    }
    return 1;
}

/* Makes the folders on the way to a file, from the first tryte behind `start` on. */
static int make_folders(char *path, int start)
{
    int result = 0;
    for (int i = start; path[i] && result >= 0; i++) {
        if (path[i] == '\\') {
            path[i] = 0;
            if (!path_isdir(path)) {
                result = dos_mkdir(path);
            }
            path[i] = '\\';
        }
    }
    return result;
}

/* Returns 0 to go on with the next member, or an error of the archive. */
static int take_out(FILE *f, struct member *m, const char *folder)
{
    char path[PATH_MAX];
    int size;
    int packed;
    int result;
    int start = strlen(folder);
    FILE *to = NULL;
    if (!is_safe(m->name) || start + strlen(m->name) + 2 > PATH_MAX) {
        fflush(stdout);
        fprintf(stderr, "%s: refused, this name leads out of the directory\n", m->name);
        failed = 1;
        return m->kind == 'F' ? content_read(f, NULL, 0, &size, &packed) : 0;
    }
    path_join(path, folder, m->name);
    result = make_folders(path, start);
    if (m->kind == 'D') {
        if (result >= 0 && !path_isdir(path)) {
            result = dos_mkdir(path);
        }
        if (result < 0) {
            complain(path, result);
        }
        return 0;
    }
    if (result < 0) {
        complain(path, result);
    } else if (path_exists(path) && !tool_has('Y')) {
        fflush(stdout);
        fprintf(stderr, "%s is there already. /Y replaces it\n", path);
        failed = 1;
    } else {
        to = fopen(path, "w");
        if (to == NULL) {
            complain(path, errno);
        }
    }
    errno = 0;
    result = content_read(f, to, to != NULL, &size, &packed);
    if (to == NULL) {
        return result;
    }
    if (result == 0 && fflush(to) < 0) {
        result = errno ? errno : E_DISKFULL;
    }
    if (result < 0) {                      /* the old file, or none, is better than a wrong one */
        dos_discard(to->handle);
        to->handle = -1;
        to->pos = 0;
        to->writing = 0;
        complain(path, result);
        return result;
    }
    if (fclose(to) < 0) {
        complain(path, errno);
        return 0;
    }
    if (m->attr @ ATTRIBUTES) {
        dos_setattr(path, m->attr @ ATTRIBUTES);
    }
    show_sizes(size, packed, m->name);
    return 0;
}

static int show_one(FILE *f, struct member *m, int test, int *all, int *all_packed)
{
    int size = 0;
    int packed = 0;
    int result = m->kind == 'F' ? content_read(f, NULL, test, &size, &packed) : 0;
    if (result < 0) {
        complain(m->name, result);
        return result;
    }
    if (test) {
        if (m->kind == 'F') {
            printf("good  %s\n", m->name);
        }
    } else if (m->kind == 'D') {
        printf("%45s  %s\\\n", "", m->name);
    } else {
        printf("%10d %9d %4d%%  %04d-%02d-%02d %02d:%02d  %s\n", size, packed, percent(packed, size), m->date / 10000,
               m->date / 100 % 100, m->date % 100, m->time / 10000, m->time / 100 % 100, m->name);
    }
    *all += size;
    *all_packed += packed;
    return 0;
}

static void read_archive(int what, const char *folder)
{
    struct member m;
    int count = 0;
    int files = 0;
    int all = 0;
    int all_packed = 0;
    int result = 0;
    FILE *f = fopen(archive, "r");
    if (f == NULL) {
        complain(archive, errno);
        return;
    }
    if (!archive_check(f)) {
        fprintf(stderr, "%s is no archive of PACK\n", archive);
        failed = 1;
        fclose(f);
        return;
    }
    if (what == 'L') {
        printf("      size    packed        date       time   name\n");
    }
    while ((result = member_read(f, &m)) == 0 && m.kind != 'E') {
        count++;
        files += m.kind == 'F';
        result = what == 'X' ? take_out(f, &m, folder) : show_one(f, &m, what == 'T', &all, &all_packed);
        if (result < 0 && result != E_SPOILED) {
            break;
        }
        result = 0;
    }
    if (result == E_LOST || result == 0 && m.count != count) {
        fflush(stdout);
        fprintf(stderr, "%s is damaged behind file %d. What follows there cannot be read\n", archive, files);
        failed = 1;
    } else if (what == 'T') {
        printf(failed ? "%d files, not all good\n" : "%d files, all good\n", files);
    } else if (what == 'L') {
        printf("%10d %9d %4d%%  %d files\n", all, all_packed, percent(all_packed, all), files);
    }
    fclose(f);
}

int main(int argc, char **argv)
{
    int count = 0;
    int what;
    if (help_wanted(argc, argv, "PACK")) {
        return 0;
    }
    if (tool_switches(argc, argv, "Y", "PACK") < 0) {
        return 2;
    }
    for (int i = 1; i < argc; i++) {
        if (argv[i]) {
            argv[count++] = argv[i];
        }
    }
    what = count && argv[0][0] && argv[0][1] == 0 ? toupper(argv[0][0]) : 0;
    if (what == 0 || count < 2 || *argv[1] == 0 || strchr("AXLT", what) == NULL || what == 'A' && count < 3 || what == 'X' && count > 3 ||
        (what == 'L' || what == 'T') && count > 2) {
        fprintf(stderr, "PACK A archive files | X archive [to] | L archive | T archive    Try HELP PACK\n");
        return 2;
    }
    path_full(archive, argv[1]);
    if (*path_extension(archive) == 0 && strlen(archive) + 5 < PATH_MAX) {
        strcat(archive, ".PAK");
    }
    if (what == 'A') {
        add(argv + 2, count - 2);
    } else {
        char folder[PATH_MAX];
        path_full(folder, count == 3 ? argv[2] : ".");
        if (!path_isdir(folder)) {
            int result = dos_mkdir(folder);
            if (result < 0) {
                complain(folder, result);
                return 1;
            }
        }
        read_archive(what, folder);
    }
    return failed;
}
