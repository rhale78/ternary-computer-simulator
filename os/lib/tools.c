/* tools.c - what the small programs of the prompt have in common. */
#include <tools.h>
#include <conio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>

#define COPY_ROOM 7290                     /* ten sectors */
#define SWITCHES  27

int tool_number;
static char seen[SWITCHES];
static int seen_count;

/* The length of the switches in a word, 0 when it is an ordinary word. */
static int is_switch(const char *word, const char *known)
{
    const char *p = word;
    while (*p == '/') {
        p++;
        if (isdigit(*p) && strchr(known, '#') || *p == '+' && isdigit(p[1]) && strchr(known, '+')) {
            p++;
            while (isdigit(*p)) {
                p++;
            }
        } else if (isalpha(*p)) {
            p++;
        } else {
            return 0;
        }
    }
    return *p ? 0 : p - word;
}

int tool_switches(int argc, char **argv, const char *known, const char *program)
{
    for (int i = 1; i < argc; i++) {
        char *p = argv[i];
        if (is_switch(p, known) == 0) {
            continue;
        }
        while (*p) {
            int letter = toupper(*++p);
            if (isdigit(letter) || letter == '+') {
                tool_number = strtol(p + (letter == '+'), &p, 10);
                letter = letter == '+' ? '+' : '#';
            } else {
                p++;
            }
            if (strchr(known, letter) == NULL) {
                fprintf(stderr, "%s does not know the switch /%c. Try HELP %s\n", program, letter, program);
                return -1;
            }
            if (!tool_has(letter) && seen_count < SWITCHES) {
                seen[seen_count++] = letter;
            }
        }
        argv[i] = NULL;
    }
    return 0;
}

int tool_has(int letter)
{
    return memchr(seen, letter, seen_count) != NULL;
}

int __line(FILE *f, char *line, int room);                         /* stdio.c */

char *tool_line(FILE *f, int *length)
{
    static char *line;
    static int room;
    int count = 0;
    int part = 1;
    while (part && (count == 0 || line[count - 1] != '\n')) {
        if (count + 1 >= room) {
            char *larger = realloc(line, 3 * room + 729);
            if (larger == NULL) {
                *length = -1;
                return NULL;
            }
            line = larger;
            room = 3 * room + 729;
        }
        part = __line(f, line + count, room - 1 - count);
        count += part;
    }
    *length = count;
    if (count == 0) {
        return NULL;
    }
    line[count] = 0;
    return line;
}

void tool_error(const char *path, int error)
{
    fflush(stdout);
    fprintf(stderr, "%s: %s\n", path, strerror(error));
}

int tool_isfolder(const struct dirent *entry)
{
    return __trit(entry->attr, 0) == 1;
}

int tool_sameplace(const char *a, const char *b)
{
    char full_a[PATH_MAX];
    char full_b[PATH_MAX];
    path_full(full_a, a);
    path_full(full_b, b);
    return stricmp(full_a, full_b) == 0;
}

int tool_inside(const char *path, const char *folder)
{
    char full[PATH_MAX];
    char outer[PATH_MAX];
    int length;
    path_full(full, path);
    path_full(outer, folder);
    length = strlen(outer);
    if (outer[length - 1] == '\\') {       /* C:\ : everything on the drive */
        length--;
    }
    return strnicmp(full, outer, length) == 0 && (full[length] == 0 || full[length] == '\\');
}

static int pour(int input, int output)
{
    char *buffer = malloc(COPY_ROOM);
    int result = buffer ? 0 : E_NOMEM;
    while (result >= 0) {
        int count = dos_filecopy(input, output, 81 * COPY_ROOM);         /* the disk does it alone if it can */
        if (count > 0) {
            continue;
        }
        if (count == 0) {
            count = dos_read(input, buffer, COPY_ROOM);
        }
        if (count <= 0) {
            result = count;
            break;
        }
        result = dos_write(output, buffer, count);
        if (result >= 0 && result < count) {
            result = E_DISKFULL;
        }
    }
    free(buffer);
    return result;
}

int tool_copy(const char *from, const char *to)
{
    int input = dos_open(from, O_READ);
    int output;
    int result;
    if (input < 0) {
        return input;
    }
    output = dos_opencopy(to, O_CREATE, input);
    if (output < 0) {
        dos_close(input);
        return output;
    }
    result = pour(input, output);
    dos_close(input);
    if (result < 0) {
        dos_discard(output);
        return result;
    }
    result = dos_close(output);
    return result < 0 ? result : 0;
}

/* Reads until the buffer is full or the file ends. */
static int read_full(int handle, char *to)
{
    int done = 0;
    while (done < COPY_ROOM) {
        int count = dos_read(handle, to + done, COPY_ROOM - done);
        if (count < 0) {
            return count;
        }
        if (count == 0) {
            break;
        }
        done += count;
    }
    return done;
}

int tool_equal(const char *a, const char *b)
{
    char *buffer = malloc(2 * COPY_ROOM);
    int x = dos_open(a, O_READ);
    int y = dos_open(b, O_READ);
    int result = buffer == NULL ? E_NOMEM : x < 0 ? x : y < 0 ? y : 1;
    while (result == 1) {
        int count = read_full(x, buffer);
        int other = read_full(y, buffer + COPY_ROOM);
        if (count < 0 || other < 0) {
            result = count < 0 ? count : other;
        } else if (count != other || memcmp(buffer, buffer + COPY_ROOM, count) != 0) {
            result = 0;
        } else if (count < COPY_ROOM) {
            break;
        }
    }
    if (x >= 0) {
        dos_close(x);
    }
    if (y >= 0) {
        dos_close(y);
    }
    free(buffer);
    return result;
}

/* A name beside `to` that nobody has, with the same ending, because on H the ending says how the content is kept. */
int tool_sparename(const char *to, char *spare)
{
    char name[30];
    char *ending = path_extension(to);
    int room = 16 - strlen(ending);
    path_folder(to, spare);
    if (room < 3) {
        return E_INVALID;
    }
    for (int i = 0; i < 81; i++) {
        char path[PATH_MAX];
        sprintf(name, "M%d$$$$$$", i);
        strcpy(name + (room < 8 ? room : 8), ending);
        if (strlen(spare) + strlen(name) + 2 > PATH_MAX) {
            return E_INVALID;
        }
        path_join(path, spare, name);
        if (spare[0] == 0) {
            strcpy(path, name);
        }
        if (!path_exists(path)) {
            strcpy(spare, path);
            return 0;
        }
    }
    return E_EXISTS;
}

static int visited;
static int stopped;
static int (*visitor)(const char *path, struct dirent *entry);

/* The files of one folder first, then its folders. A struct find is large, so it does not go on the stack. */
static int walk(const char *folder, const char *pattern, int deep)
{
    struct find *f = malloc(sizeof(struct find));
    char *path = malloc(PATH_MAX);
    int result = f && path ? 0 : E_NOMEM;
    int ok;
    if (strlen(folder) + strlen(pattern) + 2 > PATH_MAX) {
        result = E_INVALID;
    }
    if (result == 0) {
        path_join(path, folder, pattern);
        if (folder[0] == 0) {
            strlcpy(path, pattern, PATH_MAX);
        }
        for (ok = find_first(f, path); ok > 0 && !stopped; ok = find_next(f)) {
            if (!tool_isfolder(&f->entry)) {
                visited++;
                stopped = visitor(f->path, &f->entry) != 0;
            }
        }
        if (ok < 0 && ok != E_NOTFOUND) {
            result = ok;
        }
    }
    if (result == 0 && deep && !stopped) {
        path_join(path, folder, "*");
        if (folder[0] == 0) {
            strcpy(path, "*");
        }
        for (ok = find_first(f, path); ok > 0 && !stopped && result >= 0; ok = find_next(f)) {
            if (tool_isfolder(&f->entry)) {
                stopped = deep == WALK_FOLDERS && visitor(f->path, &f->entry) != 0;
                result = strlen(f->path) + 18 < PATH_MAX ? walk(f->path, pattern, deep) : E_INVALID;
            }
        }
    }
    free(path);
    free(f);
    return result;
}

int tool_walk(const char *pattern, int deep, int (*visit)(const char *path, struct dirent *entry))
{
    char folder[PATH_MAX];
    int result;
    visited = 0;
    stopped = 0;
    visitor = visit;
    if (*pattern == 0) {
        return E_NOTFOUND;                 /* path_isdir() takes it for the current folder */
    }
    if (!path_haswild(path_name(pattern)) && path_isdir(pattern)) {
        result = walk(pattern, "*", deep);
    } else {
        path_folder(pattern, folder);
        if (!path_isdir(folder)) {
            return E_NOTFOUND;
        }
        result = walk(folder, path_name(pattern), deep);
    }
    return result < 0 ? result : visited;
}

void tool_helpwindow(const char *name)
{
    char path[PATH_MAX];
    int length;
    char *line;
    struct window *w;
    int width = con.cols < 80 ? con.cols : 80;
    int row = 1;
    FILE *f;
    snprintf(path, PATH_MAX, "C:\\HELP\\%s.TXT", name);
    f = fopen(path, "r");
    w = con_window(0, 0, width, con.rows, BOX_NONE, ATTR(BLACK, GREY), NULL);
    if (f == NULL) {
        con_field(1, row, width - 1, "There is no help file for this program", ATTR(BLACK, GREY));
    }
    while (f && row < con.rows - 1 && (line = tool_line(f, &length)) != NULL) {
        line[strcspn(line, "\n")] = 0;
        con_field(1, row - 1, width - 1, line, ATTR(BLACK, GREY));
        row++;
    }
    if (f) {
        fclose(f);
    }
    con_field(0, con.rows - 1, width, " Any key goes on", ATTR(BLACK, CYAN));
    dos_cursor(CURSOR_HIDDEN);
    con_key();
    con_endwindow(w);
}
