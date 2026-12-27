/* copy.c - NET DIR and NET COPY: files on a computer that has typed NET SHARE. A place there is written like a drive, with
   the number or the name of the station in front of the colon: 2:LETTER.TXT, ANNA:TEXTS\LETTER.TXT. */
#include "netcmd.h"

static struct stream server;
static char block[STREAM_BYTES];
static int plain;                          /* that station does not know PUTB */

/* Is that the name of a place on another computer? One letter is a drive. */
static int is_remote(const char *place)
{
    char *colon = strchr(place, ':');
    return colon && (colon - place > 1 || isdigit(*place));
}

/* Splits "ANNA:TEXTS\*.TXT" into the station and the path. Returns the station, or 0 after a message. */
static int split(const char *place, char *path)
{
    char who[17];
    char *colon = strchr(place, ':');
    int station = E_NOTFOUND;
    if (colon - place < 17) {
        strlcpy(who, place, colon - place + 1);
        station = net_find(who);
    }
    colon++;
    while (*colon == '\\' || *colon == '/') {
        colon++;
    }
    strlcpy(path, colon, PATH_MAX);
    for (char *p = path; *p; p++) {
        if (*p == '/') {
            *p = '\\';
        }
    }
    if (*path && path[strlen(path) - 1] == '\\') {
        path[strlen(path) - 1] = 0;
    }
    if (station < 0) {
        fprintf(stderr, "There is no station %.*s. NET shows who is there\n", strchr(place, ':') - place, place);
        return 0;
    }
    return station;
}

static int broken(int station)
{
    int error = server.error;
    fprintf(stderr, error == E_NOTFOUND ? "Station %d shares nothing. Somebody there has to type NET SHARE\n" :
            error == E_DENIED ? "Station %d is busy with somebody else\n" :
            error == E_DAMAGED ? "What station %d sends is damaged\n" : "Station %d does not answer\n", station);
    stream_abort(&server);
    stream_close(&server);
    return 0;
}

/* The first word of an answer: 1 for OK. A NO is shown, except when it only means that we should ask in the old way: -1. */
static int heard_ok(int station, char *line)
{
    if (stream_gets(&server, line, LINE) <= 0) {
        return broken(station);
    }
    if (strncmp(line, "OK\t", 3) == 0) {
        return 1;
    }
    if (plain == 0 && strcmp(line, "NO\t" STRANGE) == 0) {
        stream_close(&server);
        return -1;
    }
    fprintf(stderr, "Station %d says: %s\n", station, line[0] && line[1] && line[2] ? line + 3 : "?");
    stream_close(&server);
    return 0;
}

/* Opens a stream and asks for something. */
static int ask(int station, const char *what, const char *path, const char *name, char *line)
{
    int result = stream_open(&server, station, SHARE_PORT);
    if (result < 0) {
        server.error = result;
        return broken(station);
    }
    snprintf(line, LINE, name ? "%s\t%s\t%s\n" : "%s\t%s\n", what, path, name);
    if (stream_puts(&server, line) < 0) {
        return broken(station);
    }
    return heard_ok(station, line);
}

/* ---------------------------------------------------------------- NET DIR */

struct listed { char name[17]; int size; int date; int time; int folder; };

/* The next line of a directory: 1, or 0 at its end, or an error. */
static int next_file(struct listed *f, char *line)
{
    char *part[5];
    int result = stream_gets(&server, line, LINE);
    if (result <= 0) {
        return result;
    }
    for (int i = 0; i < 5; i++) {
        part[i] = line;
        line += strcspn(line, "\t");
        if (*line) {
            *line++ = 0;
        }
    }
    strlcpy(f->name, part[0], 17);
    for (char *p = f->name; *p; p++) {
        if (*p < ' ' || *p == 127) {
            *p = '?';                      /* it comes from another computer: no control characters on this screen */
        }
    }
    f->size = atoi(part[1]);
    f->date = atoi(part[2]);
    f->time = atoi(part[3]);
    f->folder = *part[4] == 'D';
    return 1;
}

/* "TEXTS\*.TXT" -> "TEXTS" and "*.TXT"; without a wildcard everything is wanted. */
static void split_pattern(char *path, char *pattern)
{
    char *name = path_name(path);
    strcpy(pattern, "*");
    if (path_haswild(name)) {
        strlcpy(pattern, name, PATH_MAX);
        *name = 0;
        if (name > path) {
            name[-1] = 0;
        }
    }
}

int net_dir(int argc, char **argv)
{
    char path[PATH_MAX];
    char pattern[PATH_MAX];
    char line[LINE];
    struct listed f;
    int station;
    int files = 0;
    int trytes = 0;
    int result;
    if (argc != 1 || !is_remote(argv[0])) {
        fprintf(stderr, "NET DIR needs a station with a colon, for example NET DIR 2: or NET DIR ANNA:TEXTS\n");
        return 2;
    }
    if (!net_plugged() || (station = split(argv[0], path)) == 0) {
        return 1;
    }
    split_pattern(path, pattern);
    if (ask(station, "DIR", path, NULL, line) <= 0) {
        return 1;
    }
    while ((result = next_file(&f, line)) > 0) {
        if (!path_match(pattern, f.name)) {
            continue;
        }
        printf("%-16s ", f.name);
        if (f.folder) {
            printf("     <DIR>");
        } else {
            printf("%10d", f.size);
            files++;
            trytes += f.size;
        }
        printf("  %04d-%02d-%02d  %02d:%02d\n", f.date / 10000, f.date / 100 % 100, f.date % 100, f.time / 10000, f.time / 100 % 100);
    }
    if (result < 0) {
        broken(station);
        return 1;
    }
    stream_close(&server);
    printf("%d files, %d trytes\n", files, trytes);
    return 0;
}

/* ---------------------------------------------------------------- NET COPY */

static void progress(const char *name, int done, int all, int last)
{
    static int shown;
    if (last) {
        printf("\r\e[K%s  %d trytes\n", name, done);
        shown = 0;
    } else if (isatty(1) && dos_millis() - shown > 200) {
        shown = dos_millis();
        printf("\r%s  %d of %d trytes", name, done, all);
        fflush(stdout);
    }
}

static int get(int station, const char *path, const char *target)
{
    static struct part part;
    char line[LINE];
    int size;
    int count;
    int bytes;
    if (ask(station, "GET", path, "B", line) <= 0) {
        return 0;
    }
    size = atoi(line + 3);
    line[LINE - 1] = 0;
    bytes = strcmp(line + 3 + strcspn(line + 3, "\t"), "\tB") == 0;
    if (!part_begin(&part, target, line)) {
        fprintf(stderr, "%s: %s\n", target, line);
        stream_abort(&server);
        stream_close(&server);
        return 0;
    }
    while ((count = bytes ? stream_read_bytes(&server, block, STREAM_BYTES) : stream_read(&server, block, STREAM_BLOCK)) > 0) {
        if (!part_write(&part, block, count)) {
            int error = errno;             /* the disk is full, or drive H cannot hold such a tryte */
            part_give_up(&part);
            fprintf(stderr, "\n%s: %s\n", target, strerror(error));
            stream_abort(&server);
            stream_close(&server);
            return 0;
        }
        progress(target, part.size, size, 0);
    }
    if (count < 0) {
        part_give_up(&part);
        printf("\n");
        return broken(station);
    }
    stream_close(&server);
    if (!part_finish(&part, line)) {
        fprintf(stderr, "\n%s: %s\n", target, line);
        return 0;
    }
    progress(target, part.size, size, 1);
    return 1;
}

static int put(int station, const char *source, const char *path)
{
    char line[LINE];
    char name[17];
    struct dirent entry;
    int sent = 0;
    int count;
    int answer = -1;
    FILE *f;
    if (path_isdir(source) || (f = fopen(source, "r")) == NULL || dos_stat(source, &entry) < 0) {
        fprintf(stderr, "%s cannot be read\n", source);
        return 0;
    }
    entry_name(&entry, name);
    if (!plain) {
        answer = ask(station, "PUTB", path, name, line);
        plain = answer < 0;
    }
    if (answer < 0) {
        answer = ask(station, "PUT", path, name, line);
    }
    if (answer <= 0) {
        fclose(f);
        return 0;
    }
    while ((count = fread(block, 1, plain ? STREAM_BLOCK : STREAM_BYTES, f)) > 0 &&
           (plain ? stream_write(&server, block, count) : stream_write_bytes(&server, block, count)) > 0) {
        sent += count;
        progress(name, sent, entry.size, 0);
    }
    if (ferror(f)) {
        fclose(f);
        fprintf(stderr, "\n%s cannot be read to its end\n", source);
        stream_abort(&server);
        stream_close(&server);
        return 0;
    }
    fclose(f);
    if (server.error) {
        printf("\n");
        return broken(station);
    }
    stream_end(&server);
    if (heard_ok(station, line) <= 0) {
        return 0;
    }
    stream_close(&server);
    progress(name, sent, sent, 1);
    return 1;
}

static int get_all(int station, char *path, const char *to)
{
    char pattern[PATH_MAX];
    char line[LINE];
    char target[PATH_MAX];
    char source[PATH_MAX];
    struct listed f;
    struct listed *all = NULL;
    int count = 0;
    int copied = 0;
    int into = path_isdir(to);
    int result;
    if (!path_haswild(path)) {
        if (into) {
            path_join(target, to, path_name(path));
            to = target;
        }
        return get(station, path, to);
    }
    if (!into) {
        fprintf(stderr, "%s is not a directory, so only one file can go there\n", to);
        return 0;
    }
    split_pattern(path, pattern);
    if (ask(station, "DIR", path, NULL, line) <= 0) {
        return 0;
    }
    while ((result = next_file(&f, line)) > 0) {
        if (!f.folder && path_match(pattern, f.name)) {
            struct listed *more = realloc(all, (count + 1) * sizeof(struct listed));
            if (more == NULL) {
                break;
            }
            all = more;
            all[count++] = f;
        }
    }
    if (result < 0) {
        return broken(station);
    }
    stream_close(&server);
    for (int i = 0; i < count; i++) {
        /* A name with a path in it would lead somewhere else on our disk. */
        if (path_name(all[i].name) != all[i].name || strcmp(all[i].name, "..") == 0 || strcmp(all[i].name, ".") == 0) {
            fprintf(stderr, "Left out, because it is no file name: %s\n", all[i].name);
            continue;
        }
        strcpy(source, path);
        if (*path) {
            path_join(source, path, all[i].name);
        } else {
            strcpy(source, all[i].name);
        }
        path_join(target, to, all[i].name);
        if (!get(station, source, target)) {
            break;
        }
        copied++;
    }
    free(all);
    if (count == 0) {
        fprintf(stderr, "Station %d has no such file\n", station);
    }
    return count > 0 && copied == count;
}

static int put_all(int station, const char *from, const char *path)
{
    struct find f;
    int found = 0;
    for (int ok = find_first(&f, from); ok > 0; ok = find_next(&f)) {
        if (path_haswild(from) && path_isdir(f.path)) {
            continue;
        }
        found++;
        if (!put(station, f.path, path)) {
            return 0;
        }
    }
    if (found == 0) {
        fprintf(stderr, "%s not found\n", from);
    }
    return found > 0;
}

int net_copy(int argc, char **argv)
{
    char path[PATH_MAX];
    int station;
    int fetch;
    if (argc < 1 || argc > 2 || is_remote(argv[0]) == (argc == 2 && is_remote(argv[1]))) {
        fprintf(stderr, "NET COPY needs a file here and a station, for example NET COPY 2:A.TXT C:\\T or NET COPY A.TXT ANNA:\n");
        return 2;
    }
    fetch = is_remote(argv[0]);
    if (!net_plugged() || (station = split(argv[fetch ? 0 : 1], path)) == 0) {
        return 1;
    }
    if (fetch && *path == 0) {
        fprintf(stderr, "Which file? NET COPY 2:*.* takes all of them\n");
        return 2;
    }
    return fetch ? !get_all(station, path, argc == 2 ? argv[1] : ".") : !put_all(station, argv[0], path);
}
