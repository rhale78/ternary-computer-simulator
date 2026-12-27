/* path.c - names, folders, wildcards and finding programs. */
#include <dos.h>
#include <string.h>
#include <stdlib.h>
#include <ctype.h>

static int is_separator(int c)
{
    return c == '\\' || c == '/' || c == ':';
}

char *path_name(const char *path)
{
    const char *name = path;
    while (*path) {
        if (is_separator(*path++)) {
            name = path;
        }
    }
    return (char *)name;
}

char *path_extension(const char *path)
{
    char *dot = strrchr(path_name(path), '.');
    return dot ? dot : (char *)path + strlen(path);
}

void path_folder(const char *path, char *folder)
{
    int length = path_name(path) - path;
    if (length > PATH_MAX - 1) {
        length = PATH_MAX - 1;
    }
    memcpy(folder, path, length);
    folder[length] = 0;
}

void path_join(char *to, const char *folder, const char *name)
{
    int length = strlen(folder);
    if (length > PATH_MAX - 2) {
        length = PATH_MAX - 2;
    }
    memmove(to, folder, length);
    if (length > 0 && !is_separator(to[length - 1])) {
        to[length++] = '\\';
    }
    strlcpy(to + length, name, PATH_MAX - length);
}

/* The same steps as in the kernel: drive, root, then one part after the other. */
void path_full(char *full, const char *path)
{
    dos_getcwd(full);
    if (path[0] && path[1] == ':') {
        if (toupper(path[0]) != toupper(full[0])) {
            full[0] = toupper(path[0]);
            full[3] = 0;                   /* the current directory is on the other drive */
        }
        path += 2;
    }
    if (is_separator(*path)) {
        full[3] = 0;
    }
    while (*path) {
        int count = strcspn(path, "\\/");
        int end = strlen(full);
        if (count == 2 && path[0] == '.' && path[1] == '.') {
            while (end > 3 && full[end - 1] != '\\') {
                end--;
            }
            full[end > 3 ? end - 1 : 3] = 0;
        } else if (count > 0 && !(count == 1 && *path == '.') && end + count + 2 <= PATH_MAX) {
            if (end > 3) {
                full[end++] = '\\';
            }
            memcpy(full + end, path, count);
            full[end + count] = 0;
        }
        path += count + (path[count] != 0);
    }
}

int path_haswild(const char *path)
{
    return strpbrk(path, "*?") != NULL;
}

/* A star may stand for any number of characters. When a later part does not fit, the star before it takes one
   character more and the rest is tried again. Remembering only the last star is enough. */
static int match(const char *pattern, const char *name)
{
    const char *star = NULL;
    const char *resume = NULL;
    while (*name) {
        if (*pattern == '*') {
            star = ++pattern;
            resume = name;
        } else if (*pattern == '?' || toupper(*pattern) == toupper(*name) && *pattern) {
            pattern++;
            name++;
        } else if (star) {
            pattern = star;
            name = ++resume;
        } else {
            return 0;
        }
    }
    while (*pattern == '*') {
        pattern++;
    }
    return *pattern == 0;
}

int path_match(const char *pattern, const char *name)
{
    int length = strlen(pattern);
    if (match(pattern, name)) {
        return 1;
    }
    /* As in DOS, *.* also means names without a dot, and "NAME." or "*." means names without an extension. */
    if (length > 1 && strchr(name, '.') == NULL) {
        char shorter[PATH_MAX];
        strlcpy(shorter, pattern, PATH_MAX);
        if (strcmp(pattern + length - 2, ".*") == 0) {
            shorter[length - 2] = 0;
            return match(shorter, name);
        }
        if (pattern[length - 1] == '.') {
            shorter[length - 1] = 0;
            return match(shorter, name);
        }
    }
    return 0;
}

int path_isdir(const char *path)
{
    struct dirent entry;
    if (*path == 0) {
        return 1;                          /* the current directory */
    }
    return dos_stat(path, &entry) >= 0 && __trit(entry.attr, 0) == 1;
}

int path_isdevice(const char *name, int length)
{
    static const char *devices[] = DEVICE_NAMES;
    for (int i = 0; i < NDEVICE; i++) {
        int size = strlen(devices[i]);
        if (strnicmp(name, devices[i], size) == 0 && (length == size || length > size && name[size] == 0)) {
            return 1;
        }
    }
    return 0;
}

/* Devices are in every folder that exists; IF EXIST C:\OLD\NUL is an old way to ask for the folder. */
static int is_device(const char *path)
{
    char folder[PATH_MAX];
    char *name = path_name(path);
    if (!path_isdevice(name, PATH_MAX)) {
        return 0;
    }
    path_folder(path, folder);
    return path_isdir(folder);
}

int path_exists(const char *path)
{
    struct dirent entry;
    if (is_device(path)) {
        return 1;
    }
    return dos_stat(path, &entry) >= 0;
}

/* Tries a name as it is when it already ends in .EXE or .BAT, else with each of them added. */
static int try_program(char *found)
{
    struct dirent entry;
    char *extension = path_extension(found);
    int length = strlen(found);
    if (stricmp(extension, ".EXE") == 0 || stricmp(extension, ".BAT") == 0) {
        return dos_stat(found, &entry) >= 0;
    }
    if (length > PATH_MAX - 5) {
        return 0;
    }
    strcpy(found + length, ".EXE");
    if (dos_stat(found, &entry) >= 0) {
        return 1;
    }
    strcpy(found + length, ".BAT");
    return dos_stat(found, &entry) >= 0;
}

int path_program(const char *name, char *found)
{
    char folder[PATH_MAX];
    char *path;
    strlcpy(found, name, PATH_MAX);
    if (try_program(found)) {
        return 1;
    }
    if (path_name(name) != name) {         /* it names a folder, so PATH does not count */
        return 0;
    }
    path = getenv("PATH");
    while (path && *path) {
        int length = strcspn(path, ";");
        strlcpy(folder, path, length + 1 < PATH_MAX ? length + 1 : PATH_MAX);
        if (length) {
            path_join(found, folder, name);
            if (try_program(found)) {
                return 1;
            }
        }
        path += length + (path[length] == ';');
    }
    return 0;
}

void entry_name(const struct dirent *entry, char *name)
{
    memcpy(name, entry->name, 16);
    name[16] = 0;
}

/* --- walking through a folder --- */

static void find_accept(struct find *f)
{
    entry_name(&f->entry, f->name);
    if (f->folder[0]) {
        path_join(f->path, f->folder, f->name);
    } else {
        strcpy(f->path, f->name);
    }
}

int find_next(struct find *f)
{
    char *folder = f->folder[0] ? f->folder : ".";
    if (f->index < 0) {
        return 0;
    }
    for (;;) {
        int result = dos_readdir(folder, f->index++, &f->entry);
        if (result <= 0) {
            f->index = -1;
            return result;
        }
        entry_name(&f->entry, f->name);
        if (path_match(f->pattern, f->name)) {
            find_accept(f);
            return 1;
        }
    }
}

int find_first(struct find *f, const char *pattern)
{
    char *name = path_name(pattern);
    path_folder(pattern, f->folder);
    strlcpy(f->pattern, name, sizeof(f->pattern));
    f->index = 0;
    if (!path_haswild(name)) {             /* one certain name: ask for it directly */
        int result = dos_stat(pattern, &f->entry);
        f->index = -1;
        if (result < 0 && is_device(pattern)) {
            memset(&f->entry, 0, sizeof(struct dirent));
            strcpy(f->entry.name, name);
            result = 0;
        }
        if (result < 0) {
            return result == E_NOTFOUND ? 0 : result;
        }
        find_accept(f);
        return 1;
    }
    return find_next(f);
}

/* ---------------------------------------------------------------- what others may reach */

/* Devices are no files, and drive H would hand such names on to Windows, which knows some more of them. */
static int leads_to_device(const char *name, int length)
{
    static const char *devices[] = { "CON", "NUL", "PRN", "AUX", "COM", "LPT", NULL };
    int stem = 0;
    if (path_isdevice(name, length)) {
        return 1;
    }
    while (stem < length && name[stem] != '.') {
        stem++;
    }
    for (int i = 0; devices[i]; i++) {
        if (strnicmp(name, devices[i], 3) == 0 && (stem == 3 || i > 3 && stem == 4 && (isdigit(name[3])
            || name[3] == 178 || name[3] == 179 || name[3] == 185))) {      /* Windows takes a small raised 1, 2, 3 for digits */
            return 1;
        }
    }
    return stem == 6 && strnicmp(name, "CONIN$", 6) == 0 || stem == 7 && strnicmp(name, "CONOUT$", 7) == 0;
}

/* The one place that decides what the client of a server may reach. A path is names with \ between them, and every name must
   be an ordinary one: not empty, not . or .., no drive, no wildcard, no device. What passes can only lead downwards. */
int path_inside(const char *root, const char *path, char *full)
{
    const char *p = path;
    if (strlen(root) + strlen(path) > PATH_MAX - 20) {
        return 0;
    }
    while (*p) {
        int length = 0;
        while (p[length] && p[length] != '\\') {
            int c = p[length];
            if (c <= ' ' || c == 127 || c == ':' || c == '/' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>' || c == '|') {
                return 0;
            }
            length++;
        }
        if (length == 0 || length > 16 || p[length - 1] == '.' || leads_to_device(p, length)) {
            return 0;
        }
        p += length;
        if (*p && *++p == 0) {
            return 0;                      /* a \ at the end */
        }
    }
    strcpy(full, root);
    if (*path) {
        path_join(full, root, path);
    }
    return 1;
}

/* 1 when a path that has passed path_inside(), or any directory on the way to it from root, is hidden. A server answers
   then as if there were nothing. That root itself is hidden does not count: somebody has shared it on purpose. */
int path_hidden(const char *root, const char *path)
{
    char part[PATH_MAX];
    char full[PATH_MAX];
    struct dirent entry;
    for (int i = 0; *path; i++) {
        if (path[i] == '\\' || path[i] == 0) {
            memcpy(part, path, i);
            part[i] = 0;
            path_join(full, root, part);
            if (dos_stat(full, &entry) >= 0 && __trit(entry.attr, 2) == 1) {
                return 1;
            }
            if (path[i] == 0) {
                break;
            }
        }
    }
    return 0;
}
