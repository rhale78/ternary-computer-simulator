/* outline.c - F2: the parts of the program, and a way to each of them. */
#include "tide.h"

#define MOST_PARTS 500

static int parts[MOST_PARTS];          /* their lines */
static int part_count;

static char *part_item(int index)
{
    static char text[90];
    char line[TEXT_SIZE];
    int deep;
    copy_line(view->doc, parts[index], line);
    deep = strspn(line, " \t");
    snprintf(text, sizeof(text), "%5d  %s%.70s", parts[index] + 1, deep ? "    " : "", line + deep);
    return text;
}

static void add_part(int line)
{
    if (part_count < MOST_PARTS && (part_count == 0 || parts[part_count - 1] != line)) {
        parts[part_count++] = line;
    }
}

static int by_line(const void *a, const void *b)
{
    return *(int *)a - *(int *)b;
}

static int is_part(int kind)
{
    return is_class(kind) || kind == B_FUN || kind == B_TABLE || kind == B_TEST || kind == B_ON || kind == B_EVERY || kind == B_AFTER
        || kind == B_WHEN || kind == B_ONCE || kind == B_AT;
}

/* Functions, classes, watches and tests. Those of one line have a block of the kind B_LINE that knows what it is. */
static void find_parts(void)
{
    int kept = 0;
    part_count = 0;
    for (int i = 0; i < block_count; i++) {
        struct scope *b = &blocks[i];
        if (is_part(b->kind) || b->kind == B_LINE && b->arms && is_part(b->arms - 1)) {
            add_part(b->line);
        }
    }
    qsort(parts, part_count, sizeof(int), by_line);
    for (int i = 0; i < part_count; i++) {
        if (i == 0 || parts[i] != parts[i - 1]) {
            parts[kept++] = parts[i];
        }
    }
    part_count = kept;
}

void outline(void)
{
    static struct control controls[] = {
        { D_LIST, 3, 2, 66, 14, "&Parts of the program", NULL, 0, 0, 0, part_item },
        { D_BUTTON, 3, 17, 0, 0, "&Go there" },
        { D_BUTTON, 17, 17, 0, 0, "Cancel" },
    };
    static struct dialog dialog = { "Outline", 72, 19, controls, 3 };
    if (view->doc->language != LANG_TCT) {
        message("Outline", "This text is no program in Tercet.", "&OK");
        return;
    }
    view_place(view);
    know_program(1);
    find_parts();
    if (part_count == 0) {
        message("Outline", "There are no functions, classes, watches or tests yet.", "&OK");
        return;
    }
    controls[0].count = part_count;
    controls[0].value = 0;
    controls[0].at = 0;
    for (int i = 0; i < part_count && parts[i] <= view->line; i++) {
        controls[0].value = i;
    }
    dialog.focus = 0;
    if (dialog_run(&dialog) == 1 && controls[0].value >= 0) {
        go_line(parts[controls[0].value]);
        view_center(view);
    }
}

/* The line of the test with this name, or 0. */
int test_line(const char *name)
{
    char line[TEXT_SIZE];
    for (int i = 0; i < block_count; i++) {
        if (blocks[i].kind == B_TEST) {
            char *quote;
            copy_line(view->doc, blocks[i].line, line);
            quote = strchr(line, '"');
            if (quote && strncmp(quote + 1, name, strlen(name)) == 0 && quote[1 + strlen(name)] == '"') {
                return blocks[i].line;
            }
        }
    }
    return 0;
}
