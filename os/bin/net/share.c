/* share.c - NET SHARE: other computers may list, get and, with /W, put files in one directory and those below it. */
#include "netcmd.h"

#define NO_DIRECTORY "there is no such directory"      /* also said of what is hidden */
#define NO_FILE      "there is no such file"

static char root[PATH_MAX];                /* complete, without \ at the end unless it is C:\ */
static int  writable;
static struct stream client;
static char block[STREAM_BYTES];

static int answer(const char *word, const char *text)
{
    char line[LINE];
    snprintf(line, LINE, "%s\t%s\n", word, text);
    return stream_puts(&client, line);
}

/* 2026-12-25: is_device() and allowed() are path_inside() in os/lib/path.c now, because FTPD and HTTPD need the same. */
static int allowed(char *path, char *full)
{
    return path_inside(root, path, full);
}

static void serve_dir(const char *full)
{
    struct dirent entry;
    char name[17];
    int index = 0;
    if (!path_isdir(full)) {
        answer("NO", NO_DIRECTORY);
        return;
    }
    answer("OK", "");
    while (dos_readdir(full, index++, &entry) > 0) {
        if (__trit(entry.attr, 2) != 1) {  /* hidden files stay hidden */
            char line[LINE];
            entry_name(&entry, name);
            snprintf(line, LINE, "%s\t%d\t%d\t%d\t%s\n", name, entry.size, entry.date, entry.time, __trit(entry.attr, 0) == 1 ? "D" : "");
            if (stream_puts(&client, line) < 0) {
                return;
            }
        }
    }
    stream_end(&client);
}

static void serve_get(const char *path, const char *full, int bytes)
{
    struct dirent entry;
    char size[24];
    int count;
    int sent = 0;
    FILE *f = path_isdir(full) || dos_stat(full, &entry) < 0 ? NULL : fopen(full, "r");
    if (f == NULL) {
        answer("NO", NO_FILE);
        return;
    }
    snprintf(size, sizeof(size), bytes ? "%d\tB" : "%d", entry.size);
    answer("OK", size);
    while ((count = fread(block, 1, bytes ? STREAM_BYTES : STREAM_BLOCK, f)) > 0 &&
           (bytes ? stream_write_bytes(&client, block, count) : stream_write(&client, block, count)) > 0) {
        sent += count;
    }
    if (ferror(f)) {
        stream_abort(&client);             /* an end would say that this was all */
        printf("%s cannot be read\n", full);
    } else if (client.error == 0 && stream_end(&client) == 0) {
        printf("Station %d has got %s, %d trytes\n", client.station, path, sent);
    }
    fclose(f);
}

static void serve_put(char *path, char *name, int bytes)
{
    static struct part part;
    char full[PATH_MAX];
    char inside[PATH_MAX];
    char why[LINE];
    int count;
    if (!writable) {
        answer("NO", "this directory is shared for reading only");
        return;
    }
    if (!allowed(path, full) || path_hidden(root, path)) {
        answer("NO", "that path is not allowed");
        return;
    }
    if (path_isdir(full)) {                /* then the file keeps its name */
        if (strlen(path) + strlen(name) > PATH_MAX - 20) {
            answer("NO", "that path is too long");
            return;
        }
        strcpy(inside, path);
        if (*path) {
            strcat(inside, "\\");
        }
        strcat(inside, name);
        if (!allowed(inside, full) || *name == 0 || path_hidden(root, inside)) {
            answer("NO", "that name is not allowed");
            return;
        }
        path = inside;
    }
    if (!part_begin(&part, full, why)) {
        answer("NO", why);
        return;
    }
    answer("OK", "");
    while ((count = bytes ? stream_read_bytes(&client, block, STREAM_BYTES) : stream_read(&client, block, STREAM_BLOCK)) > 0) {
        if (!part_write(&part, block, count)) {
            int error = errno;
            part_give_up(&part);
            stream_abort(&client);
            printf("%s: %s\n", path, strerror(error));
            return;
        }
    }
    if (count < 0) {
        part_give_up(&part);
        printf("Station %d has stopped in the middle of %s\n", client.station, path);
    } else if (part_finish(&part, why)) {
        answer("OK", "");
        printf("Station %d has put %s, %d trytes\n", client.station, path, part.size);
    } else {
        answer("NO", why);
    }
}

static void serve(void)
{
    char line[LINE];
    char full[PATH_MAX];
    char *path;
    char *name;
    if (stream_gets(&client, line, LINE) <= 0) {
        return;
    }
    path = strchr(line, '\t');
    if (path == NULL) {
        answer("NO", STRANGE);
        return;
    }
    *path++ = 0;
    name = strchr(path, '\t');
    if (name) {
        *name++ = 0;
    }
    if (strcmp(line, "PUT") == 0 && name) {
        serve_put(path, name, 0);
    } else if (strcmp(line, "PUTB") == 0 && name) {
        serve_put(path, name, 1);
    } else if (!allowed(path, full)) {
        answer("NO", "that path is not allowed");
    } else if (strcmp(line, "DIR") == 0) {
        if (path_hidden(root, path)) {
            answer("NO", NO_DIRECTORY);
        } else {
            serve_dir(full);
        }
    } else if (strcmp(line, "GET") == 0) {
        if (path_hidden(root, path)) {
            answer("NO", NO_FILE);
        } else {
            serve_get(path, full, name && strcmp(name, "B") == 0);
        }
    } else {
        answer("NO", STRANGE);
    }
}

int net_share(int argc, char **argv)
{
    int handle;
    int station;
    char *folder = NULL;
    for (int i = 0; i < argc; i++) {
        if (stricmp(argv[i], "/W") == 0) {
            writable = 1;
        } else if (folder == NULL) {
            folder = argv[i];
        } else {
            folder = "";
        }
    }
    if (folder == NULL || *folder == 0) {
        fprintf(stderr, "NET SHARE needs one directory, and /W if others may write there\n");
        return 2;
    }
    if (!path_isdir(folder)) {
        fprintf(stderr, "%s is not a directory\n", folder);
        return 1;
    }
    path_full(root, folder);
    station = net_plugged();
    if (station == 0) {
        return 1;
    }
    handle = dos_netopen(SHARE_PORT);
    if (handle < 0) {
        fprintf(stderr, handle == E_EXISTS ? "This computer shares a directory already\n" : "NET SHARE: %s\n", strerror(handle));
        return 1;
    }
    printf("Station %d shares %s, for reading%s. Ctrl+C ends it.\n", station, root, writable ? " and writing" : " only");
    while (stream_accept(&client, handle, -1) == 1) {
        serve();
        stream_close(&client);
    }
    dos_close(handle);
    return 0;
}
