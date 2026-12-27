/* The scanner of TIDE without its screen: scan_test FILE... prints what it finds wrong, or with -s its blocks and names. */
#include "../../../os/bin/tide/tide.h"

const char help_file[] = "C:\\HELP\\TIDE.HLP";
char line_text[LONGEST + 2];

int event_waiting(void)
{
    return 0;
}

int fetch_line(struct doc *d, int offset)
{
    int count = text_end(d->text, offset) - offset;
    return text_copy(d->text, offset, line_text, count > LONGEST ? LONGEST : count);
}

static struct doc doc;

static int load(const char *name)
{
    char buffer[243];
    int count;
    FILE *f = fopen(name, "r");
    if (f == NULL) {
        return 0;
    }
    doc.text = text_new();
    while ((count = fread(buffer, 1, sizeof(buffer), f)) > 0) {
        text_insert(doc.text, doc.text->length, buffer, count);
    }
    fclose(f);
    return 1;
}

static void look(const char *name)
{
    int column;
    int line;
    int found;
    if (!scan_all(&doc, 1)) {
        printf("%s: not complete\n", name);
    }
    for (int i = 0; i < mistake_count; i++) {
        printf("%s(%d): %d %s\n", name, mistakes[i].line + 1, mistakes[i].what, mistakes[i].what == X_NO_END ? block_name(blocks[mistakes[i].other].kind) : "");
    }
    for (int i = unknown_use(0, &found, &line, &column); i >= 0 && !outside_file; i = unknown_use(i + 1, &found, &line, &column)) {
        int near = near_name(found);
        printf("%s(%d,%d): unknown %s%s%s\n", name, line + 1, column, name_text(found), near >= 0 ? " like " : "", near >= 0 ? name_text(near) : "");
    }
}

static void show(void)
{
    for (int i = 0; i < block_count; i++) {
        struct scope *b = &blocks[i];
        printf("%d: %s %d-%d in %d\n", i, b->kind == B_LINE ? "line" : block_name(b->kind), b->line + 1, b->last + 1, b->parent);
    }
    for (int i = 0; i < symbol_count; i++) {
        struct symbol *s = &symbols[i];
        printf("%s kind %d line %d block %d\n", name_text(s->name), s->kind, s->line + 1, s->block);
    }
}

int main(int argc, char **argv)
{
    int first = 1;
    asm(".equ __stack, 19683");
    if (!words_load()) {
        printf("no words\n");
        return 1;
    }
    for (int i = first; i < argc; i++) {
        if (strcmp(argv[i], "-s") == 0) {
            show();
        } else if (strcmp(argv[i], "-t") == 0) {
            printf("%d lines, %d cycles\n", doc.text->lines, 0);
        } else if (load(argv[i])) {
            look(argv[i]);
            scan_forget();
        }
    }
    return 0;
}
