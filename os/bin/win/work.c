/* work.c - reading, writing, copying and deleting files. The thread of jobs.c does the last two. A file is never half written: the system keeps the old one
   until the new one is complete and closed, and dos_discard() takes the new one back. */
#include "win.h"

#define COPY_BUFFER 7290               /* ten sectors */
#define COPY_ALONE (162 * 729) /* what the disk copies by itself between two looks at Esc: 24 milliseconds */

int save_file(const char *path, const char *from, int length)
{
    int file = dos_open(path, O_CREATE);
    int result = 0;
    if (file < 0) {
        return file;
    }
    while (length > 0 && result >= 0) {
        int part = length < COPY_BUFFER ? length : COPY_BUFFER;
        result = dos_write(file, from, part);
        if (result >= 0 && result != part) {
            result = E_DISKFULL;
        }
        from += part;
        length -= part;
    }
    if (result < 0) {
        dos_discard(file);
        return result;
    }
    return dos_close(file);
}

/* The text ends with a 0 that does not count. E_NOMEM also when it is longer than `most`. */
int load_file(const char *path, char **to, int most)
{
    int file = dos_open(path, O_READ);
    int length;
    int done = 0;
    int result;
    *to = NULL;
    if (file < 0) {
        return file;
    }
    length = dos_seek(file, 0, SEEK_END);
    result = length < 0 ? length : length > most ? E_NOMEM : dos_seek(file, 0, SEEK_SET);
    if (result >= 0 && (*to = malloc(length + 1)) == NULL) {
        result = E_NOMEM;
    }
    while (result >= 0 && done < length) {
        result = dos_read(file, *to + done, length - done);
        if (result <= 0) {
            break;
        }
        done += result;
    }
    dos_close(file);
    if (result < 0) {
        free(*to);
        *to = NULL;
        return result;
    }
    (*to)[done] = 0;
    return done;
}

static int pour(int input, int output)
{
    char *buffer = malloc(COPY_BUFFER);
    int result = buffer ? 0 : E_NOMEM;
    while (buffer) {
        int count = dos_filecopy(input, output, COPY_ALONE);
        int alone = count > 0;
        if (count == 0) {
            count = dos_read(input, buffer, COPY_BUFFER);
        }
        if (count <= 0) {
            result = count;
            break;
        }
        result = alone ? count : dos_write(output, buffer, count);
        if (result != count) {
            result = result < 0 ? result : E_DISKFULL;
            break;
        }
        if (!job_goes_on(count, 0)) {
            result = E_INTR;
            break;
        }
    }
    free(buffer);
    return result;
}

int copy_file(const char *from, const char *to)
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
    job_goes_on(0, 1);
    return dos_close(output);
}

/* path_join cuts what is too long, and what is left may be the path of another file. */
int join_path(char *path, const char *folder, const char *name)
{
    if (strlen(folder) + strlen(name) + 2 > PATH_MAX) {
        return E_INVALID;
    }
    path_join(path, folder, name);
    return 0;
}

int copy_tree(const char *from, const char *to)
{
    struct dirent entry;
    char name[17];
    char *inside = malloc(2 * PATH_MAX);
    char *target = inside + PATH_MAX;
    int result = inside ? dos_mkdir(to) : E_NOMEM;
    for (int i = 0; result >= 0 && (result = dos_readdir(from, i, &entry)) > 0; i++) {
        entry_name(&entry, name);
        if (join_path(inside, from, name) < 0 || join_path(target, to, name) < 0) {
            result = E_INVALID;
            break;
        }
        result = __trit(entry.attr, 0) == 1 ? copy_tree(inside, target) : copy_file(inside, target);
    }
    free(inside);
    return result;
}

int delete_tree(const char *path)
{
    struct dirent entry;
    char name[17];
    char *inside = malloc(PATH_MAX);
    int result = inside ? 1 : E_NOMEM;
    while (result >= 0 && (result = dos_readdir(path, 0, &entry)) > 0) {     /* the first one, until none is left */
        entry_name(&entry, name);
        result = join_path(inside, path, name);
        if (result >= 0) {
            result = !job_goes_on(0, 1) ? E_INTR : __trit(entry.attr, 0) == 1 ? delete_tree(inside) : dos_delete(inside);
        }
    }
    free(inside);
    return result < 0 ? result : dos_rmdir(path);
}

/* Is `to` the folder `from` itself, or a place in it? Then copying would never come to an end. */
int lies_inside(const char *to, const char *from)
{
    int length = strlen(from);
    return strnicmp(to, from, length) == 0 && (to[length] == 0 || to[length] == '\\');
}

/* --- folders ------------------------------------------------------------------------------------------------------------ */

static int compare_items(const void *a, const void *b)
{
    const struct item *x = a;
    const struct item *y = b;
    return x->folder != y->folder ? y->folder - x->folder : stricmp(x->name, y->name);
}

/* Folders first, and before them ".." when there is something above. The pattern is only for files. */
int folder_read(const char *folder, const char *pattern, struct item **items)
{
    struct dirent entry;
    int room = 0;
    int count = 0;
    int first = strlen(folder) > 3;
    int result = 1;
    *items = NULL;
    for (int i = -first; result > 0; i++) {
        struct item *it;
        if (count == room) {
            it = realloc(*items, (room + 81) * sizeof(struct item));
            if (it == NULL) {
                result = E_NOMEM;
                break;
            }
            *items = it;
            room += 81;
        }
        it = *items + count;
        memset(it, 0, sizeof(struct item));
        if (i < 0) {
            strcpy(it->name, "..");
            it->folder = 2;            /* stays in front of the others */
            count++;
            continue;
        }
        result = dos_readdir(folder, i, &entry);
        if (result <= 0) {
            break;
        }
        entry_name(&entry, it->name);
        it->folder = __trit(entry.attr, 0) == 1;
        it->read_only = __trit(entry.attr, 1) == 1;
        it->size = entry.size;
        it->date = entry.date;
        it->time = entry.time;
        count += it->folder || path_match(pattern, it->name);
    }
    if (result < 0) {
        free(*items);
        *items = NULL;
        return result;
    }
    if (count > 1) {
        qsort(*items, count, sizeof(struct item), compare_items);
    }
    return count;
}

void number_text(char *to, int number)
{
    if (number < 1000) {
        snprintf(to, 16, "%d", number);
    } else if (number < 1000000) {
        snprintf(to, 16, "%d,%03d", number / 1000, number % 1000);
    } else {
        snprintf(to, 16, "%d,%03d,%03d", number / 1000000, number / 1000 % 1000, number % 1000);
    }
}
