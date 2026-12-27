/* BROWSE - a browser for pages of HTML in the text mode of TernDOS.

       BROWSE                     its start page
       BROWSE ANNA/index.htm      a page of another computer
       BROWSE C:\WEB\INDEX.HTM    a file                          */
#include <tools.h>
#include "ui.h"

int leaving;
char *clip;                            /* what a dialog has cut or copied */
int clip_size;
int field_at;
int field_first;
static char field[FIELD_MOST + 1];     /* what the chosen field contains */

/* The rules of files.c for a name without its folder */
void full_path(const char *name, char *path)
{
    char full[PATH_MAX];
    path_full(full, name);
    strcpy(path, full);
}

int idle_work(void)
{
    return 0;
}

static void begin_field(void);

/* --- while a page is loaded --- */

static int waiting_since;
static int told_at;

void ui_wait(const char *what, int bytes, int all)
{
    static char last[81];
    char text[161];
    if (strcmp(last, what) == 0 && bytes > 0 && dos_millis() - told_at < 250) {
        return;
    }
    strlcpy(last, what, sizeof(last));
    told_at = dos_millis();
    if (bytes >= 1000 && all > 0) {
        snprintf(text, sizeof(text), "%s: %d of %d KB. Esc stops it", what, bytes / 1000, (all + 999) / 1000);
    } else if (bytes >= 1000) {
        snprintf(text, sizeof(text), "%s: %d KB. Esc stops it", what, bytes / 1000);
    } else {
        snprintf(text, sizeof(text), "%s. Esc stops it", what);
    }
    status(text);
}

/* Only Esc counts now. Other keys were pressed for a page that is about to go. */
int ui_stop(void)
{
    while (con_keyready()) {
        if (KEY_CODE(con_key()) == KEY_ESC) {
            return 1;
        }
    }
    return 0;
}

void ui_early(void)
{
    marked_length = 0;
    show_all();
}

void changed(int another)
{
    if (another) {
        marked_length = 0;
        begin_field();
    }
    status("");
    show_all();
}

/* --- fields --- */

int is_field(int spot)
{
    return spot >= 0 && spot < page.spot_count && (page.spots[spot].kind == SPOT_FIELD || page.spots[spot].kind == SPOT_SECRET);
}

static void field_view(void)
{
    int width = page.spots[chosen].width - 2;
    field_first = field_at < field_first ? field_at : field_first;
    field_first = field_at >= field_first + width ? field_at - width + 1 : field_first;
}

void choose(int spot)
{
    int old = chosen;
    chosen = spot;
    begin_field();
    chosen = old;                      /* show_choice() wants to know which one it was */
    show_choice(spot);
}

/* `field`, field_at and field_first belong to the chosen spot. This is called whenever that is another one, or has another width. */
static void begin_field(void)
{
    field_first = 0;
    field_at = 0;
    field[0] = 0;
    if (is_field(chosen)) {
        spot_value(&page, chosen, field, sizeof(field));
        field_at = strlen(field);
        field_view();
    }
}

/* 1 when the field has used the key. */
static int field_key(struct event *e)
{
    int length = strlen(field);
    int c = e->ch;
    int write = 0;
    field_at = field_at < 0 ? 0 : field_at > length ? length : field_at;
    if (e->ctrl && !e->alt || e->alt && !e->ctrl) {
        return 0;
    }
    switch (e->code) {
    case KEY_LEFT:
        field_at -= field_at > 0;
        break;
    case KEY_RIGHT:
        field_at += field_at < length;
        break;
    case KEY_HOME:
        field_at = 0;
        break;
    case KEY_END:
        field_at = length;
        break;
    case KEY_BACKSPACE:
        if (field_at > 0) {
            field_at--;
            memmove(field + field_at, field + field_at + 1, length - field_at);
            write = 1;
        }
        break;
    case KEY_DEL:
        if (field_at < length) {
            memmove(field + field_at, field + field_at + 1, length - field_at);
            write = 1;
        }
        break;
    case KEY_ENTER:
        if (!spot_long(&page, chosen)) {
            changed(visit_submit(page.spots[chosen].form, -1));
            return 1;
        }
        c = '\n';
    default:
        if (c < ' ' && c != '\n') {
            return 0;
        }
        if (length >= FIELD_MOST - 1) {
            status("There is no more room in this field.");
            return 1;
        }
        memmove(field + field_at + 1, field + field_at, length - field_at + 1);
        field[field_at++] = c;
        write = 1;
    }
    if (write && !spot_set(&page, chosen, field)) {
        status("There is not enough memory.");
    }
    field_view();
    show_choice(chosen);
    return 1;
}

/* --- keys --- */

/* The next spot that can be seen, from the chosen one, or from the top of the screen. */
static void step(int by)
{
    int spot = chosen_kind() < 0 ? -1 : chosen;
    int count = page.spot_count;
    if (spot < 0 || page.spots[spot].line < top || page.spots[spot].line >= top + rows) {
        spot = by > 0 ? -1 : count;
        if (by > 0) {
            while (spot + 1 < count && page.spots[spot + 1].line < top) {
                spot++;
            }
        } else {
            while (spot - 1 >= 0 && (page.spots[spot - 1].line < 0 || page.spots[spot - 1].line >= top + rows)) {
                spot--;
            }
        }
    }
    for (int i = 0; i <= count; i++) {
        spot += by;
        spot = spot < 0 ? count - 1 : spot >= count ? 0 : spot;
        if (count > 0 && page.spots[spot].line >= 0) {
            choose(spot);
            return;
        }
    }
    status("The page has no links.");
}

/* Letters have no place for pictures: one is shown alone until a key comes. */
static void show_picture(const struct image *im)
{
    int result = image_show(im);
    if (result != 1) {
        snprintf(say, SAY_MOST, "It cannot be shown: %s", image_error(result));
    }
    screen_lost = 1;
}

static void use(int spot)
{
    int kind = page.spots[spot].kind;
    if (kind >= SPOT_CHECK) {
        visit_spot(spot);
        show_all();
        return;
    }
    if (!is_field(spot)) {
        changed(visit_spot(spot));
    }
}

struct shortcut { int code; int ctrl; int alt; int command; };
static const struct shortcut shortcuts[] = {
    { KEY_F1,        0, 0, B_HELP },
    { KEY_F1 + 2,    0, 0, B_NEXT },
    { KEY_F1 + 4,    0, 0, B_AGAIN },
    { 'R',           1, 0, B_AGAIN },
    { 'L',           1, 0, B_ADDRESS },
    { 'O',           1, 0, B_FILE },
    { 'S',           1, 0, B_SAVE },
    { 'T',           1, 0, B_SAVE_TARGET },
    { 'B',           1, 0, B_MARKS },
    { 'D',           1, 0, B_MARK },
    { 'F',           1, 0, B_FIND },
    { 'U',           1, 0, B_SOURCE },
    { KEY_BACKSPACE, 0, 0, B_BACK },
    { KEY_LEFT,      0, 1, B_BACK },
    { KEY_RIGHT,     0, 1, B_ON },
    { KEY_HOME,      0, 1, B_HOME },
    { 'X',           0, 1, B_EXIT },
};

static void open_menu(int menu, int by_mouse)
{
    int what;
    status("");
    what = menu_run(menu, by_mouse);
    show_all();
    if (what) {
        command(what);
    }
}

static void key(struct event *e)
{
    int menu;
    if (say[0]) {
        say[0] = 0;
    }
    status("");
    if (is_field(chosen) && field_key(e)) {
        return;
    }
    if (e->code == KEY_F1 + 9) {
        open_menu(0, -1);
        return;
    }
    if (e->code == KEY_F1 + 2 && e->shift) {
        command(B_BEFORE);
        return;
    }
    for (int i = 0; i < sizeof(shortcuts) / sizeof(struct shortcut); i++) {
        const struct shortcut *s = &shortcuts[i];
        if (s->code == e->code && s->ctrl == e->ctrl && s->alt == e->alt) {
            command(s->command);
            return;
        }
    }
    if (e->alt && !e->ctrl) {
        menu = menu_for_key(e->code);
        if (menu >= 0) {
            open_menu(menu, 0);
        }
        return;
    }
    switch (e->code) {
    case KEY_TAB:
        step(e->shift ? -1 : 1);
        return;
    case KEY_ENTER:
        if (chosen_kind() >= 0) {
            use(chosen);
        }
        return;
    case KEY_SPACE:
        if (chosen_kind() >= SPOT_CHECK) {
            use(chosen);
            return;
        }
    case KEY_PGDN:
        show_scroll(top + rows - 1);
        break;
    case KEY_PGUP:
        show_scroll(top - rows + 1);
        break;
    case KEY_UP:
        show_scroll(top - 1);
        break;
    case KEY_DOWN:
        show_scroll(top + 1);
        break;
    case KEY_HOME:
        show_scroll(0);
        break;
    case KEY_END:
        show_scroll(page.count);
        break;
    case KEY_ESC:
        if (chosen >= 0) {
            choose(-1);
        }
        break;
    }
    show_status();
}

/* --- mouse --- */

static int dragging;                   /* the block in the scroll bar */

static void drag_to(int row)
{
    int track = rows - 3;
    int most = page.count - rows;
    row -= first_row + 1;
    row = row < 0 ? 0 : row > track ? track : row;
    if (most > 0) {
        show_scroll((row * most + track / 2) / track);
        show_status();
    }
}

static void press(struct event *e)
{
    int spot;
    say[0] = 0;
    status("");
    if (e->row == 0) {
        int menu = menu_at(e->col);
        if (menu >= 0) {
            open_menu(menu, 1);
        }
    } else if (e->row == 1) {
        command(e->col < 3 ? B_BACK : e->col < 5 ? B_ON : B_ADDRESS);
    } else if (e->col == con.cols - 1 && e->row >= first_row && e->row < first_row + rows) {
        if (e->row == first_row) {
            show_scroll(top - 1);
        } else if (e->row == first_row + rows - 1) {
            show_scroll(top + 1);
        } else {
            dragging = 1;
            drag_to(e->row);
        }
        show_status();
    } else if ((spot = spot_at(e->col, e->row)) >= 0) {
        choose(spot);
        if (is_field(spot)) {
            field_at = field_first + e->col - page.spots[spot].col - 2;
            field_at = field_at < 0 ? 0 : field_at > strlen(field) ? strlen(field) : field_at;
            show_field();
        } else {
            use(spot);
        }
    }
}

static void mouse(struct event *e)
{
    if (e->kind == E_WHEEL) {
        show_scroll(top + 3 * e->wheel);
        show_status();
    } else if (e->kind == E_DOWN || e->kind == E_DOUBLE) {
        press(e);
    } else if (e->kind == E_UP) {
        dragging = 0;
    } else if (e->kind == E_DRAG && dragging) {
        drag_to(e->row);
    }
}

static void begin(int argc, char **argv)
{
    if (argc > 1) {
        changed(visit_typed(argv[1]));
    }
    if (page.source == NULL && path_exists("C:\\HELP\\BROWSE.HTM")) {
        char why[SAY_MOST];
        strcpy(why, say);
        visit("C:\\HELP\\BROWSE.HTM", "", NULL);
        strcpy(say, why);
    }
    changed(1);
}

int main(int argc, char **argv)
{
    int old_break;
    asm(".equ __stack, 19683");
    if (help_wanted(argc, argv, "BROWSE")) {
        return 0;
    }
    if (argc > 2) {
        fprintf(stderr, "BROWSE [address | file], for example BROWSE ANNA/index.htm\n");
        return 2;
    }
    con_open();
    follow_size();
    old_break = dos_breakmode(0);
    set_scheme(0);
    file_pattern = "*.HTM";
    page_width = con.cols - 3;
    page_early = con.rows;
    page.pictures = PICTURES_TEXT;
    visit_show = show_picture;
    ui_wait("Loading", 0, -1);
    show_all();
    begin(argc, argv);
    while (!leaving) {
        struct event e;
        next_event(&e);
        if (e.kind == E_KEY) {
            key(&e);
        } else if (e.kind == E_ALT) {
            open_menu(0, -1);
        } else if (e.kind == E_SIZE) {
            page_early = con.rows;
            visit_layout(con.cols - 3);
            marked_length = 0;         /* what was found is in another line now */
            begin_field();
            show_all();
        } else {
            mouse(&e);
        }
        if (screen_lost) {
            screen_lost = 0;
            show_all();
        }
    }
    visit_end();
    con_close();
    dos_breakmode(old_break);
    return 0;
}
