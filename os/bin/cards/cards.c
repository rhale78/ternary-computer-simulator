/* cards.c - a box of cards. All cards have the same fields, up to eight. The file is a table as text (csv.h): the first
   line has the names of the fields, each other line is a card. So CHART, EDIT and other computers can read it. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>
#include <csv.h>
#include <gui.h>

#define NAME       "Cards"
#define MOST       600
#define FIELDS     8
#define SHORT      23                  /* letters of a field in the list: 600 rows of two must fit into it */
#define COLS       76
#define ROWS       21
#define SIDE       40
#define LONGEST    100000              /* a file */

enum { FIND_LABEL = 1, FIND, LIST, COUNTS, NEW, DELETE, LABELS = 20, VALUES = 30 };
enum { M_NEW = 1, M_OPEN, M_SAVE, M_SAVE_AS, M_LEAVE = 6, M_CARD = 8, M_DELETE, M_FIELD = 11, M_SORT = 13 };

struct card { char *value[FIELDS]; };

static char *names[FIELDS];
static int fields;
static struct card *cards[MOST];
static int count;
static int rows[MOST];                 /* the card in each row of the list */
static int row_count;
static int chosen = -1;                /* a card */
static char looked_for[GUI_MOST_TEXT + 1];
static char path[PATH_MAX] = "C:\\CARDS.CSV";          /* "": new, saving asks for a name */
static int changed;
static int stale;                      /* the list shows an old text of the chosen card */
static int window;

static const char *text_of(struct card *c, int field)
{
    return c->value[field] ? c->value[field] : "";
}

/* --- the window ------------------------------------------------------------------------------------------------------------- */

static void show_title(void)
{
    char title[40];
    snprintf(title, sizeof(title), "%s - %s%s", NAME, path[0] ? path_name(path) : "new", changed ? " *" : "");
    gui_title(window, title);
}

static void has_changed(void)
{
    if (!changed) {
        changed = 1;
        show_title();
    }
}

static int contains(const char *text, const char *part)
{
    int length = strlen(part);
    for (; *text; text++) {
        if (strnicmp(text, part, length) == 0) {
            return 1;
        }
    }
    return length == 0;
}

static int fits(struct card *c)
{
    for (int i = 0; i < fields; i++) {
        if (contains(text_of(c, i), looked_for)) {
            return 1;
        }
    }
    return 0;
}

static void show_card(void)
{
    for (int i = 0; i < fields; i++) {
        gui_text(window, VALUES + i, chosen < 0 ? "" : text_of(cards[chosen], i));
        gui_enable(window, VALUES + i, chosen >= 0);
    }
    gui_enable(window, DELETE, chosen >= 0);
}

/* What is chosen stays so when the list still has it; else the first one is. */
static void show_list(void)
{
    char *lines = malloc(row_count * (2 * SHORT + 2) + count * (2 * SHORT + 2) + 1);
    char *to = lines;
    char say[40];
    int row = -1;
    stale = 0;
    if (lines == NULL) {
        return;
    }
    row_count = 0;
    for (int i = 0; i < count; i++) {
        if (i != chosen && looked_for[0] && !fits(cards[i])) {
            continue;                  /* the chosen one stays while it is changed */
        }
        row = i == chosen ? row_count : row;
        rows[row_count++] = i;
        strlcpy(to, text_of(cards[i], 0), SHORT + 1);
        to += strlen(to);
        if (fields > 1) {
            *to++ = '\t';
            strlcpy(to, text_of(cards[i], 1), SHORT + 1);
            to += strlen(to);
        }
        *to++ = '\n';
    }
    *to = 0;
    gui_items(window, LIST, lines);
    free(lines);
    if (row < 0) {
        row = row_count ? 0 : -1;
        chosen = row_count ? rows[0] : -1;
    }
    gui_value(window, LIST, row);
    snprintf(say, sizeof(say), row_count == count ? "%d cards" : "%d of %d cards", row_count, count);
    gui_text(window, COUNTS, count == 1 && row_count == 1 ? "1 card" : say);
}

static void show_menu(void)
{
    char menu[600];
    char *to = menu;
    to += sprintf(to, "&File\n &New\u{2026}\n &Open\u{2026}\tCtrl+O\n &Save\tCtrl+S\n Save &as\u{2026}\n -\n L&eave\n"
                      "&Cards\n &New card\tCtrl+N\n &Delete this card\tCtrl+D\n -\n &Add a field\u{2026}\n&Sort\n");
    for (int i = 0; i < fields; i++) {
        to += sprintf(to, " by %.20s\n", names[i]);
    }
    strcpy(to, "&Help\n &Help\tF1\n");
    gui_menu(window, menu);
}

/* After another file was read, or a field was added */
static void show_fields(void)
{
    char label[16];
    for (int i = 0; i < FIELDS; i++) {
        int there = i < fields;
        snprintf(label, sizeof(label), "%s", there ? names[i] : "");
        gui_control(window, LABELS + i, GUI_LABEL, SIDE, 3 + 2 * i, there ? 11 : 0, 1, label);
        gui_control(window, VALUES + i, GUI_FIELD, SIDE + 12, 3 + 2 * i, there ? COLS - SIDE - 13 : 0, 1, "");
    }
    show_menu();
}

static void show_all(void)
{
    show_title();
    show_fields();
    show_list();
    show_card();
}

static void build(void)
{
    window = gui_window(NAME, COLS, ROWS);
    gui_control(window, FIND_LABEL, GUI_LABEL, 1, 1, 5, 1, "F&ind");
    gui_control(window, FIND, GUI_FIELD, 7, 1, 31, 1, "");
    gui_control(window, COUNTS, GUI_LABEL, SIDE, 1, 20, 1, "");
    gui_control(window, LIST, GUI_LIST, 1, 3, 37, 15, "");
    gui_control(window, NEW, GUI_BUTTON, 1, 19, 14, 1, "&New card");
    gui_control(window, DELETE, GUI_BUTTON, 17, 19, 14, 1, "&Delete");
}

/* --- the cards --------------------------------------------------------------------------------------------------------------------- */

static void free_card(struct card *c)
{
    for (int i = 0; i < FIELDS; i++) {
        free(c->value[i]);
    }
    free(c);
}

static void throw_away(void)
{
    while (count) {
        free_card(cards[--count]);
    }
    while (fields) {
        free(names[--fields]);
    }
    chosen = -1;
    looked_for[0] = 0;
    gui_text(window, FIND, "");
}

static void choose(int card)
{
    chosen = card;
    show_card();
}

static void new_card(void)
{
    struct card *c = count < MOST ? calloc(1, sizeof(struct card)) : NULL;
    if (c == NULL) {
        gui_message(NAME, "There is no room for more cards.", "&OK");
        return;
    }
    looked_for[0] = 0;
    gui_text(window, FIND, "");
    cards[count] = c;
    chosen = count++;
    has_changed();
    show_list();
    show_card();
    gui_focus(window, VALUES);
}

static void delete_card(void)
{
    char say[60];
    if (chosen < 0) {
        return;
    }
    snprintf(say, sizeof(say), "Delete the card '%.30s'?", text_of(cards[chosen], 0));
    if (gui_message(NAME, say, "&Delete|&Keep") != 0) {
        return;
    }
    free_card(cards[chosen]);
    count--;
    memmove(&cards[chosen], &cards[chosen + 1], (count - chosen) * sizeof(struct card *));
    chosen = chosen < count ? chosen : count - 1;
    has_changed();
    show_list();
    show_card();
}

static int sort_field;

/* Numbers by their value, everything else by the letters; cards without a text come last. */
static int compare(const void *a, const void *b)
{
    const char *first = text_of(*(struct card **)a, sort_field);
    const char *second = text_of(*(struct card **)b, sort_field);
    char *end1;
    char *end2;
    float x;
    float y;
    if (*first == 0 || *second == 0) {
        return (*first == 0) - (*second == 0);
    }
    x = strtod(first, &end1);
    y = strtod(second, &end2);
    if (*end1 == 0 && *end2 == 0 && x != y) {
        return x < y ? -1 : 1;
    }
    return stricmp(first, second);
}

static void sort(int field)
{
    struct card *kept = chosen >= 0 ? cards[chosen] : NULL;
    if (count < 2) {
        return;
    }
    sort_field = field;
    qsort(cards, count, sizeof(struct card *), compare);
    for (int i = 0; i < count; i++) {
        chosen = cards[i] == kept ? i : chosen;
    }
    has_changed();
    show_list();
}

static void set_value(int field, const char *text)
{
    char *copy;
    if (chosen < 0 || field < 0 || field >= fields || (copy = strdup(text)) == NULL) {
        return;
    }
    free(cards[chosen]->value[field]);
    cards[chosen]->value[field] = copy;
    has_changed();
    stale |= field < 2;
}

static void add_field(void)
{
    char name[20] = "";
    if (fields == FIELDS) {
        gui_message(NAME, "A card has at most eight fields.", "&OK");
        return;
    }
    if (gui_ask(NAME, "The name of the new field:", name, sizeof(name)) == 1 && (names[fields] = strdup(name)) != NULL) {
        fields++;
        has_changed();
        show_fields();
        show_card();
    }
}

/* --- files -------------------------------------------------------------------------------------------------------------------------------- */

static int refuse(int line, const char *why)
{
    char say[PATH_MAX + 80];
    snprintf(say, sizeof(say), "%s\nLine %d %s", path, line, why);
    gui_message(NAME, say, "&OK");
    return 0;
}

/* Returns 1, or 0 when nothing can be taken: saving would lose something. -1: there are more cards than room, and the first
   ones are here. */
static int parse(const char *text)
{
    static char word[GUI_MOST_TEXT + 3];
    const char *at = text;
    int line = 1;
    int field = 0;
    int more;
    while ((more = csv_read(&at, word, sizeof(word))) >= 0) {
        char *copy;
        if (strlen(word) > GUI_MOST_TEXT || strpbrk(word, "\n\t")) {
            return refuse(line, "has a text that does not fit into a field.");
        }
        if (field == (line == 1 ? FIELDS : fields)) {
            return refuse(line, line == 1 ? "has more than eight names." : "has more columns than the first line.");
        }
        if (line > 1 && field == 0) {
            if (!more && word[0] == 0) {
                line++;                /* an empty line */
                continue;
            }
            struct card *c;
            if (count == MOST) {
                refuse(line, "is one card too many.\nThe first 600 are shown. Saving asks for a new name.");
                return -1;
            }
            c = calloc(1, sizeof(struct card));
            if (c == NULL) {
                return refuse(line, "does not fit into the memory.");
            }
            cards[count++] = c;
        }
        copy = strdup(word);
        if (copy == NULL) {
            return refuse(line, "does not fit into the memory.");
        }
        if (line == 1) {
            names[fields++] = copy;
        } else {
            cards[count - 1]->value[field] = copy;
        }
        field = more ? field + 1 : 0;
        line += !more;
    }
    return 1;
}

static void standard_fields(void)
{
    static const char *standard[] = { "Name", "Phone", "Mail", "Street", "City", "Birthday", "Note" };
    for (fields = 0; fields < 7; fields++) {
        names[fields] = strdup(standard[fields]);
    }
}

static int open_file(void)
{
    char *text = gui_load(NAME, path, LONGEST, NULL);
    int fine;
    if (text == NULL) {
        return 0;
    }
    throw_away();
    fine = parse(text);
    free(text);
    if (!fine || fields == 0) {
        throw_away();
        standard_fields();
    }
    if (fine != 1) {
        path[0] = 0;                   /* never over a file that is not here completely */
    }
    changed = 0;
    chosen = count ? 0 : -1;
    show_all();
    return fine;
}

static int save_as(void);

static int save(void)
{
    int length = 1;
    int result;
    char *text;
    char *to;
    if (path[0] == 0) {
        return save_as();
    }
    for (int i = 0; i < fields; i++) {
        length += 2 * strlen(names[i]) + 3;
        for (int j = 0; j < count; j++) {
            length += 2 * strlen(text_of(cards[j], i)) + 3;
        }
    }
    text = malloc(length);
    if (text == NULL) {
        gui_message(NAME, "There is not enough memory to save.", "&OK");
        return 0;
    }
    to = text;
    for (int j = -1; j < count; j++) {
        for (int i = 0; i < fields; i++) {
            to += csv_write(to, j < 0 ? names[i] : text_of(cards[j], i));
            *to++ = i == fields - 1 ? '\n' : ',';
        }
    }
    result = gui_save(NAME, path, text, to - text);
    free(text);
    if (result) {
        changed = 0;
        show_title();
    }
    return result;
}

static int save_as(void)
{
    char other[PATH_MAX];
    char old[PATH_MAX];
    strcpy(other, path);
    strcpy(old, path);
    if (gui_file("Save the cards", other, "*.CSV", 1) != 1) {
        return 0;
    }
    strcpy(path, other);
    if (!save()) {
        strcpy(path, old);
        return 0;
    }
    show_title();
    return 1;
}

static int may_go(void)
{
    int answer;
    if (!changed) {
        return 1;
    }
    answer = gui_message(NAME, "The cards were changed. Save them?", "&Save|&Don't save|&Cancel");
    return answer == 0 ? save() : answer == 1;
}

static void open_other(void)
{
    char other[PATH_MAX];
    char old[PATH_MAX];
    strcpy(other, path);
    strcpy(old, path);
    if (may_go() && gui_file("Open cards", other, "*.CSV", 0) == 1) {
        strcpy(path, other);
        if (!open_file() && path[0]) {
            strcpy(path, old);
        }
    }
}

static void new_box(void)
{
    char list[GUI_MOST_TEXT + 1] = "Name, Phone, City, Note";
    char *word;
    if (!may_go() || gui_ask(NAME, "The names of the fields, with commas:", list, sizeof(list)) != 1) {
        return;
    }
    throw_away();
    for (word = strtok(list, ","); word && fields < FIELDS; word = strtok(NULL, ",")) {
        while (*word == ' ') {
            word++;
        }
        if (*word) {
            names[fields++] = strdup(word);
        }
    }
    if (fields == 0) {
        standard_fields();
    }
    path[0] = 0;
    changed = 0;
    show_all();
}

/* --- what the user does ------------------------------------------------------------------------------------------------------------ */

static void take_menu(int line)
{
    switch (line) {
    case M_NEW:     new_box(); break;
    case M_OPEN:    open_other(); break;
    case M_SAVE:    save(); break;
    case M_SAVE_AS: save_as(); break;
    case M_CARD:    new_card(); break;
    case M_DELETE:  delete_card(); break;
    case M_FIELD:   add_field(); break;
    default:
        if (line >= M_SORT && line < M_SORT + fields) {
            sort(line - M_SORT);
        } else if (line == M_SORT + fields + 1) {
            gui_help("CARDS");
        }
    }
}

int main(int argc, char **argv)
{
    struct gui_event e;
    int result;
    if (help_wanted(argc, argv, "CARDS")) {
        return 0;
    }
    if (argc > 1) {
        path_full(path, argv[1]);
    }
    if (gui_start() < 0) {
        return 1;
    }
    build();
    if (!path_exists(path) || !open_file()) {
        if (fields == 0) {
            standard_fields();
            path[path_exists(path) ? 0 : strlen(path)] = 0;
        }
        show_all();
    }
    for (;;) {
        result = gui_wait(&e, stale ? 500 : -1);
        if (result < 0) {
            break;
        }
        if (stale && (result == 0 || e.kind != GUI_CHANGE || e.id < VALUES)) {
            int before = chosen;       /* a click in the list counts in the rows as they were */
            if (result && e.kind == GUI_CHANGE && e.id == LIST && e.a >= 0 && e.a < row_count) {
                chosen = rows[e.a];
            }
            if (before == chosen || !looked_for[0]) {
                show_list();
            } else {
                stale = 0;
            }
            if (before != chosen) {
                show_card();
                continue;
            }
        }
        if (result == 0) {
            continue;
        }
        if ((e.kind == GUI_CLOSE || e.kind == GUI_MENU && e.a == M_LEAVE)) {
            if (may_go()) {
                break;
            }
        } else if (e.kind == GUI_MENU) {
            take_menu(e.a);
        } else if (e.kind == GUI_CLICK) {
            take_menu(e.id == NEW ? M_CARD : M_DELETE);
        } else if (e.kind == GUI_CHANGE && e.id == LIST && e.a >= 0 && e.a < row_count) {
            choose(rows[e.a]);
        } else if (e.kind == GUI_CHANGE && e.id == FIND) {
            strcpy(looked_for, e.text);
            chosen = -1;
            show_list();
            show_card();
        } else if (e.kind == GUI_CHANGE && e.id >= VALUES) {
            set_value(e.id - VALUES, e.text);
        } else if (e.kind == GUI_KEY && KEY_CODE(e.a) == KEY_DEL && e.id == LIST) {
            delete_card();
        }
    }
    gui_end();
    return 0;
}
