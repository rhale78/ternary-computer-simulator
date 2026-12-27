/* list.c - the list of one folder: folders first, then files, both by name. */
#include "files.h"

struct item *items;
int item_count;
int chosen;
char here[PATH_MAX];

static int room;                       /* items that fit into the memory we have */
static int top;                        /* the first one on the screen */

#define NARROW    50                   /* columns; below this the time is left out */

/* The row of the first item. Above it: the path and, when there is room, the names of the columns. */
static int first_row(void)
{
    return con.rows < 6 ? 1 : 2;
}

static int compare_items(const void *a, const void *b)
{
    const struct item *x = a;
    const struct item *y = b;
    if (x->folder != y->folder) {
        return y->folder - x->folder;
    }
    return stricmp(x->name, y->name);
}

static struct item *new_item(void)
{
    if (item_count == room) {
        struct item *more = realloc(items, (room + 81) * sizeof(struct item));
        if (more == NULL) {
            return NULL;
        }
        items = more;
        room += 81;
    }
    memset(&items[item_count], 0, sizeof(struct item));
    return &items[item_count++];
}

int list_read(const char *select)
{
    struct dirent entry;
    char name[17];                     /* a copy: select may point into the list that is replaced now */
    int result = 0;
    int first = 0;
    strlcpy(name, select ? select : "", sizeof(name));
    item_count = 0;
    if (strlen(here) > 3) {
        struct item *up = new_item();
        if (up) {
            strcpy(up->name, "..");
            up->folder = 1;
            first = 1;
        }
    }
    for (int i = 0; (result = dos_readdir(here, i, &entry)) > 0; i++) {
        struct item *it = new_item();
        if (it == NULL) {
            result = E_NOMEM;
            break;
        }
        entry_name(&entry, it->name);
        it->folder = __trit(entry.attr, 0) == 1;
        it->size = entry.size;
        it->date = entry.date;
        it->time = entry.time;
    }
    if (item_count > first + 1) {
        qsort(items + first, item_count - first, sizeof(struct item), compare_items);
    }
    for (int i = 0; name[0] && i < item_count; i++) {
        if (stricmp(items[i].name, name) == 0) {
            chosen = i;
        }
    }
    if (chosen >= item_count) {
        chosen = item_count ? item_count - 1 : 0;
    }
    return result;
}

int list_rows(void)
{
    int rows = con.rows - first_row() - 1;
    return rows > 0 ? rows : 1;
}

/* Digits in groups of three, as DIR writes them. */
static void number(char *to, int n)
{
    char digits[16];
    int count;
    snprintf(digits, sizeof(digits), "%d", n);
    count = strlen(digits);
    for (int i = 0; i < count; i++) {
        *to++ = digits[i];
        if ((count - i) % 3 == 1 && i < count - 1) {
            *to++ = ',';
        }
    }
    *to = 0;
}

static int item_attr(const struct item *it)
{
    const char *extension = path_extension(it->name);
    if (it->folder) {
        return A_FOLDER;
    }
    return stricmp(extension, ".EXE") == 0 || stricmp(extension, ".BAT") == 0 ? A_PROGRAM : A_TEXT;
}

/* A narrow window has no room for the time, a very narrow one none for the date. */
static void paint_item(int row, const struct item *it, int on)
{
    char text[100];
    char size[20];
    char when[24];
    if (it->folder) {
        strcpy(size, strcmp(it->name, "..") == 0 ? "up" : "folder");
    } else {
        number(size, it->size);
    }
    when[0] = 0;
    if (it->date) {
        snprintf(when, sizeof(when), "%04d-%02d-%02d  %02d:%02d", it->date / 10000, it->date / 100 % 100, it->date % 100,
                 it->time / 10000, it->time / 100 % 100);
    }
    if (con.cols < NARROW) {
        when[10] = 0;
        snprintf(text, sizeof(text), " %-16s%10s %s", it->name, size, when);
    } else {
        snprintf(text, sizeof(text), " %-17s%12s   %s", it->name, size, when);
    }
    con_field(0, row, con.cols, text, on ? A_CHOSEN : item_attr(it));
}

static void paint_head(void)
{
    struct diskinfo disk;
    char free_space[20];
    char text[60];
    int width;
    int length = strlen(here);
    int hidden = length > con.cols - 2 ? length - con.cols + 5 : 0;     /* of a long path the end counts */
    con_field(0, 0, con.cols, "", A_HEAD);
    con_text(con_text(1, 0, hidden ? "..." : "", A_HEAD), 0, here + hidden, A_HEAD);
    if (dos_diskinfo(toupper(here[0]), &disk) >= 0) {
        number(free_space, disk.free * disk.sector);
        width = snprintf(text, sizeof(text), " %s trytes free ", free_space);
        if (length + width + 1 < con.cols) {
            con_text(con.cols - width, 0, text, A_HEAD);
        }
    }
    if (first_row() < 2) {
        return;
    }
    con_field(0, 1, con.cols, con.cols < NARROW ? " Name                  Size Changed" : " Name                     Size   Changed", A_COLUMN);
}

void list_paint(void)
{
    int rows = list_rows();
    if (chosen < top) {
        top = chosen;
    }
    if (chosen >= top + rows) {
        top = chosen - rows + 1;
    }
    if (top > item_count - rows) {
        top = item_count > rows ? item_count - rows : 0;
    }
    paint_head();
    for (int i = 0; i < rows; i++) {
        int index = top + i;
        if (index < item_count) {
            paint_item(first_row() + i, &items[index], index == chosen);
        } else {
            con_field(0, first_row() + i, con.cols, index == 0 ? " This folder is empty." : "", A_TEXT);
        }
    }
}

/* Only two rows change as long as the list does not scroll. */
void list_choose(int index)
{
    int old = chosen;
    if (index >= item_count) {
        index = item_count - 1;
    }
    if (index < 0) {
        index = 0;
    }
    chosen = index;
    if (item_count == 0 || chosen < top || chosen >= top + list_rows()) {
        list_paint();
        return;
    }
    if (old >= top && old < top + list_rows() && old < item_count) {
        paint_item(first_row() + old - top, &items[old], 0);
    }
    paint_item(first_row() + chosen - top, &items[chosen], 1);
}

int list_at(int row)
{
    int index = top + row - first_row();
    return row < first_row() || row >= first_row() + list_rows() || index >= item_count ? -1 : index;
}

/* The wheel moves the list and takes the bar along when it would leave the screen. */
void list_scroll(int lines)
{
    int rows = list_rows();
    top += lines;
    if (top > item_count - rows) {
        top = item_count - rows;
    }
    if (top < 0) {
        top = 0;
    }
    if (chosen < top) {
        chosen = top;
    }
    if (chosen >= top + rows) {
        chosen = top + rows - 1;
    }
    if (chosen >= item_count) {
        chosen = item_count ? item_count - 1 : 0;
    }
    list_paint();
}

void hint_paint(const char *text)
{
    int row = con.rows - 1;
    int attr = A_HINT;
    for (int col = 0; col < con.cols; col++) {
        if (*text == '&') {
            attr = A_HINT_KEY;
            text++;
        } else if (*text == ' ') {
            attr = A_HINT;
        }
        con_put(col, row, *text ? *text++ : ' ', attr);
    }
}
