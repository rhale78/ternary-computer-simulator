/* dialog.c - dialogs. A dialog is a table of controls; this file paints them and gives them their keys.

   In a window of DESK that is smaller than a dialog, all of the dialog is painted on a sheet that nobody sees, and the
   box on the screen shows a part of the sheet: always the one with the control that has the focus. */
#include "edit.h"

#define SHEET_COLS 80
#define SHEET_ROWS 25

static int sheet[SHEET_COLS * SHEET_ROWS];
static struct dialog *sheet_owner;     /* a message of a dialog takes the sheet away from it */
static int on_sheet;                   /* the con_ functions paint there now */
static int cursor[3];                  /* column, row and shape, on the sheet */

static void put_cursor(int col, int row, int shape)
{
    cursor[0] = col;
    cursor[1] = row;
    cursor[2] = shape;
    if (!on_sheet) {
        con_cursor(col, row, shape);
    }
}

static struct control *control(struct dialog *d, int index)
{
    return &d->controls[index];
}

/* --- painting --- */

static int field_col(struct dialog *d, struct control *c)
{
    return d->col + c->col + (c->label && *c->label ? label_width(c->label) + 1 : 0);
}

static void paint_field(struct dialog *d, struct control *c, int focused)
{
    int col = field_col(d, c);
    int row = d->row + c->row;
    int length = strlen(c->text);
    if (c->at > length) {
        c->at = length;
    }
    if (c->at < c->first) {
        c->first = c->at;
    }
    if (c->at >= c->first + c->width) {
        c->first = c->at - c->width + 1;
    }
    put_label(d->col + c->col, row, c->label, C_DIALOG, C_DIALOG_KEY);
    con_field(col, row, c->width, c->text + c->first, attr[C_FIELD]);
    if (focused && c->fresh && length) {
        con_paint(col, row, length < c->width ? length : c->width, 1, attr[C_SELECTED]);
    }
    if (focused) {
        put_cursor(col + c->at - c->first, row, CURSOR_LINE);
    }
}

static void paint_list(struct dialog *d, struct control *c, int focused)
{
    int col = d->col + c->col;
    int row = d->row + c->row;
    int most = c->count - c->height;
    if (c->value >= 0) {
        if (c->value < c->at) {
            c->at = c->value;
        }
        if (c->value >= c->at + c->height) {
            c->at = c->value - c->height + 1;
        }
    }
    if (c->at > most) {
        c->at = most;
    }
    if (c->at < 0) {
        c->at = 0;
    }
    put_label(col, row - 1, c->label, C_DIALOG, C_DIALOG_KEY);
    for (int i = 0; i < c->height; i++) {
        int index = c->at + i;
        int on = index == c->value;
        int a = attr[!on ? C_FIELD : focused ? C_BUTTON_ON : C_SELECTED];
        con_put(col, row + i, on ? '\u{BB}' : ' ', a);
        con_field(col + 1, row + i, c->width - 2, index < c->count ? (*c->item)(index) : "", a);
        con_put(col + c->width - 1, row + i, '\u{2591}', attr[C_SCROLL]);
    }
    if (c->count > c->height) {
        con_put(col + c->width - 1, row + c->at * (c->height - 1) / most, '\u{2588}', attr[C_SCROLL]);
    }
}

static void paint_button(struct dialog *d, struct control *c, int focused)
{
    int col = d->col + c->col;
    int row = d->row + c->row;
    int colour = focused ? C_BUTTON_ON : C_BUTTON;
    int end;
    con_text(col, row, "< ", attr[colour]);
    end = put_label(col + 2, row, c->label, colour, focused ? C_MENU_ON_KEY : C_DIALOG_KEY);
    con_text(end, row, " >", attr[colour]);
    if (focused) {
        put_cursor(col, row, CURSOR_HIDDEN);
    }
}

static void paint_control(struct dialog *d, int index)
{
    struct control *c = control(d, index);
    int focused = index == d->focus;
    int col = d->col + c->col;
    int row = d->row + c->row;
    switch (c->kind) {
    case D_TEXT:
        con_text(col, row, c->label, attr[C_DIALOG]);
        break;
    case D_FIELD:
        paint_field(d, c, focused);
        break;
    case D_LIST:
        paint_list(d, c, focused);
        if (focused) {
            put_cursor(col, row, CURSOR_HIDDEN);
        }
        break;
    case D_CHECK:
        con_text(col, row, c->value ? "[X] " : "[ ] ", attr[C_DIALOG]);
        put_label(col + 4, row, c->label, C_DIALOG, C_DIALOG_KEY);
        break;
    case D_RADIO:
        con_text(col, row, c->value ? "(\u{2022}) " : "( ) ", attr[C_DIALOG]);
        put_label(col + 4, row, c->label, C_DIALOG, C_DIALOG_KEY);
        break;
    case D_BUTTON:
        paint_button(d, c, focused);
    }
    if (focused && (c->kind == D_CHECK || c->kind == D_RADIO)) {
        put_cursor(col + 1, row, CURSOR_LINE);
    }
}

/* --- in a small window --- */

/* Moves a part of `size` places so that `from` to `to` are in it, or at least `from`. */
static int reach(int at, int from, int to, int size)
{
    if (to >= at + size) {
        at = to - size + 1;
    }
    return from < at ? from : at;
}

/* Shows the part of the sheet that begins at this place inside the frame. */
static void show_part(struct dialog *d, int left, int top)
{
    int col = d->box[0];
    int row = d->box[1];
    int width = d->box[2] - 2;
    int height = d->box[3] - 2;
    int most_left = d->width - 2 - width;
    int most_top = d->height - 2 - height;
    int a = attr[C_DIALOG];
    left = left > most_left ? most_left : left < 0 ? 0 : left;
    top = top > most_top ? most_top : top < 0 ? 0 : top;
    for (int i = 0; i < height; i++) {
        memcpy(con_cell(col + 1, row + 1 + i), &sheet[(top + 1 + i) * SHEET_COLS + left + 1], 2 * width);
    }
    con_put(col + width + 1, row + 1, top ? '\u{2191}' : '\u{2502}', a);
    con_put(col + width + 1, row + height, top < most_top ? '\u{2193}' : height > 1 || !top ? '\u{2502}' : '\u{2191}', a);
    con_put(col + 1, row + height + 1, left ? '\u{2190}' : '\u{2500}', a);
    con_put(col + width, row + height + 1, left < most_left ? '\u{2192}' : '\u{2500}', a);
    d->col = col - left;
    d->row = row - top;
    if (cursor[0] > left && cursor[0] <= left + width && cursor[1] > top && cursor[1] <= top + height) {
        con_cursor(d->col + cursor[0], d->row + cursor[1], cursor[2]);
    } else {
        con_cursor(0, 0, CURSOR_HIDDEN);
    }
}

static void move_part(struct dialog *d, int cols, int rows)
{
    show_part(d, d->box[0] - d->col + cols, d->box[1] - d->row + rows);
}

/* The part with the focus, and as near to the upper left corner as that allows. */
static void show_focus(struct dialog *d)
{
    struct control *c = control(d, d->focus);
    int width = d->box[2] - 2;
    int height = d->box[3] - 2;
    int end = c->col + label_width(c->label) + (c->kind == D_FIELD ? c->width + 1 : c->kind == D_LIST ? 0 : 4);
    int line = c->row;
    int left;
    int top;
    if (c->kind == D_LIST) {
        end = c->col + c->width;
        line += c->value > c->at ? c->value - c->at : 0;
    }
    left = reach(0, c->col - 1, end - 2, width);
    left = reach(left, cursor[0] - 1, cursor[0] - 1, width);
    top = reach(0, c->row - (c->kind == D_LIST ? 2 : 1), line - 1, height);
    show_part(d, left, reach(top, line - 1, line - 1, height));
}

static void paint_on_sheet(struct dialog *d, int index)
{
    struct coninfo screen = con;
    con.page = (int)sheet;
    con.cols = SHEET_COLS;
    con.rows = SHEET_ROWS;
    d->col = 0;
    d->row = 0;
    on_sheet = 1;
    if (sheet_owner != d) {
        sheet_owner = d;
        con_fill(0, 0, SHEET_COLS, SHEET_ROWS, ' ', attr[C_DIALOG]);
        for (int i = 0; i < d->count; i++) {
            paint_control(d, i);
        }
    }
    paint_control(d, index);
    on_sheet = 0;
    con = screen;
}

void dialog_paint(struct dialog *d, int index)
{
    int col = d->col;
    int row = d->row;
    if (!d->small) {
        paint_control(d, index);
        return;
    }
    paint_on_sheet(d, index);
    d->col = col;
    d->row = row;
    if (index == d->focus) {
        show_focus(d);
    } else {
        move_part(d, 0, 0);
    }
}

/* --- focus --- */

static void set_focus(struct dialog *d, int index)
{
    int old = d->focus;
    d->focus = index;
    if (old != index) {
        control(d, old)->fresh = 0;
        dialog_paint(d, old);
        if (control(d, index)->kind == D_FIELD) {
            control(d, index)->fresh = 1;
            control(d, index)->at = strlen(control(d, index)->text);
        }
    }
    dialog_paint(d, index);
}

static void choose_radio(struct dialog *d, int index)
{
    int first = index;
    while (first > 0 && control(d, first - 1)->kind == D_RADIO) {
        first--;
    }
    for (int i = first; i < d->count && control(d, i)->kind == D_RADIO; i++) {
        control(d, i)->value = i == index;
        dialog_paint(d, i);
    }
    set_focus(d, index);
}

/* The next control that can have the focus. A group of radio buttons counts as one stop: the chosen one. */
static void step_focus(struct dialog *d, int step)
{
    int i = d->focus;
    int group = control(d, i)->kind == D_RADIO;
    for (;;) {
        struct control *c;
        i += step;
        if (i < 0) {
            i = d->count - 1;
        }
        if (i >= d->count) {
            i = 0;
        }
        c = control(d, i);
        if (group && c->kind == D_RADIO) {
            continue;
        }
        group = 0;
        if (c->kind != D_TEXT && (c->kind != D_RADIO || c->value)) {
            break;
        }
    }
    set_focus(d, i);
}

/* --- keys --- */

static void field_insert(struct control *c, int ch)
{
    int length = strlen(c->text);
    if (c->fresh) {
        length = 0;
        c->at = 0;
        c->text[0] = 0;
    }
    if (length < c->size - 1) {
        memmove(c->text + c->at + 1, c->text + c->at, length - c->at + 1);
        c->text[c->at++] = ch;
    }
}

static int field_key(struct control *c, struct event *e)
{
    int length = strlen(c->text);
    int code = e->code;
    if (e->ctrl && code == 'V' || e->shift && code == KEY_INS) {
        for (int i = 0; i < clip_size && clip[i] != '\n'; i++) {
            field_insert(c, clip[i]);
            c->fresh = 0;
        }
        return 1;
    }
    if (c->fresh && (code == KEY_BACKSPACE || code == KEY_DEL)) {
        c->text[0] = 0;
        c->fresh = 0;
        return 1;
    }
    switch (code) {
    case KEY_LEFT:
        c->at -= c->at > 0;
        break;
    case KEY_RIGHT:
        c->at += c->at < length;
        break;
    case KEY_HOME:
        c->at = 0;
        break;
    case KEY_END:
        c->at = length;
        break;
    case KEY_BACKSPACE:
        if (c->at > 0) {
            c->at--;
            memmove(c->text + c->at, c->text + c->at + 1, length - c->at);
        }
        break;
    case KEY_DEL:
        if (c->at < length) {
            memmove(c->text + c->at, c->text + c->at + 1, length - c->at);
        }
        break;
    default:
        if (e->ctrl || e->alt || e->ch < ' ') {
            return 0;
        }
        field_insert(c, e->ch);
    }
    c->fresh = 0;
    return 1;
}

static void list_choose(struct dialog *d, int index, int line)
{
    struct control *c = control(d, index);
    if (line >= c->count) {
        line = c->count - 1;
    }
    if (line < 0) {
        line = c->count ? 0 : -1;
    }
    if (line != c->value) {
        c->value = line;
        if (d->moved) {
            (*d->moved)(d, index);
        }
    }
    dialog_paint(d, index);
}

static int list_key(struct dialog *d, struct event *e)
{
    struct control *c = control(d, d->focus);
    switch (e->code) {
    case KEY_UP:
        list_choose(d, d->focus, c->value - 1);
        return 1;
    case KEY_DOWN:
        list_choose(d, d->focus, c->value + 1);
        return 1;
    case KEY_PGUP:
        list_choose(d, d->focus, c->value - c->height + 1);
        return 1;
    case KEY_PGDN:
        list_choose(d, d->focus, c->value + c->height - 1);
        return 1;
    case KEY_HOME:
        list_choose(d, d->focus, 0);
        return 1;
    case KEY_END:
        list_choose(d, d->focus, c->count - 1);
        return 1;
    }
    if (e->ch > ' ' && !e->alt && !e->ctrl) {              /* the next line that begins with this letter */
        for (int i = 1; i <= c->count; i++) {
            int line = (c->value + i) % c->count;
            if (toupper((*c->item)(line)[0]) == toupper(e->ch)) {
                list_choose(d, d->focus, line);
                return 1;
            }
        }
    }
    return 0;
}

/* --- running --- */

static int first_button(struct dialog *d)
{
    int i = 0;
    while (control(d, i)->kind != D_BUTTON) {
        i++;
    }
    return i;
}

/* 1 when the dialog may close with this button. */
static int press(struct dialog *d, int index)
{
    if (d->pressed == NULL || !(*d->pressed)(d, index)) {
        return 1;
    }
    dialog_paint(d, d->focus);         /* a message in between has taken the cursor away */
    return 0;
}

/* Uses a control as its hot key or a click does. Returns 1 when that closes the dialog. */
static int activate(struct dialog *d, int index)
{
    struct control *c = control(d, index);
    if (c->kind == D_RADIO) {
        choose_radio(d, index);
        return 0;
    }
    if (c->kind == D_CHECK) {
        c->value = !c->value;
    }
    set_focus(d, index);
    return c->kind == D_BUTTON && press(d, index);
}

static int hot_control(struct dialog *d, int letter)
{
    for (int i = 0; letter && i < d->count; i++) {
        struct control *c = control(d, i);
        if (c->kind != D_TEXT && label_key(c->label) == letter) {
            return i;
        }
    }
    return -1;
}

static int control_at(struct dialog *d, int col, int row)
{
    if (col <= d->box[0] || col >= d->box[0] + d->box[2] - 1 || row <= d->box[1] || row >= d->box[1] + d->box[3] - 1) {
        return -1;
    }
    for (int i = 0; i < d->count; i++) {
        struct control *c = control(d, i);
        int left = d->col + c->col;
        int top = d->row + c->row;
        int width = c->kind == D_LIST ? c->width : c->width + label_width(c->label) + 5;
        int height = c->kind == D_LIST ? c->height : 1;
        if (c->kind != D_TEXT && row >= top && row < top + height && col >= left && col < left + width) {
            return i;
        }
    }
    return -1;
}

static int mouse_press(struct dialog *d, struct event *e, int *held)
{
    int index = control_at(d, e->col, e->row);
    struct control *c;
    if (index < 0) {
        if (d->small && e->col == d->box[0] + d->box[2] - 1) {         /* the frame works as scroll bars */
            move_part(d, 0, e->row < d->box[1] + d->box[3] / 2 ? 2 - d->box[3] : d->box[3] - 2);
        } else if (d->small && e->row == d->box[1] + d->box[3] - 1) {
            move_part(d, e->col < d->box[0] + d->box[2] / 2 ? 2 - d->box[2] : d->box[2] - 2, 0);
        }
        return -1;
    }
    c = control(d, index);
    if (c->kind == D_LIST) {
        int line = e->row - d->row - c->row;
        set_focus(d, index);
        *held = index;
        if (e->col == d->col + c->col + c->width - 1) {
            int step = line < c->height / 2 ? -c->height + 1 : c->height - 1;
            list_choose(d, index, c->value + step);
        } else if (c->at + line < c->count) {
            list_choose(d, index, c->at + line);
            if (e->kind == E_DOUBLE && press(d, first_button(d))) {
                return first_button(d);
            }
        }
        return -1;
    }
    if (c->kind == D_FIELD) {
        int at = e->col - field_col(d, c) + c->first;
        set_focus(d, index);
        c->fresh = 0;
        c->at = at > 0 ? at : 0;
        dialog_paint(d, index);
        return -1;
    }
    return activate(d, index) ? index : -1;
}

static int dialog_loop(struct dialog *d)
{
    int held = -1;                     /* the list that the mouse is dragged in */
    for (;;) {
        struct event e;
        struct control *c;
        int hot;
        next_event(&e);
        c = control(d, d->focus);
        if (e.kind == E_DOWN || e.kind == E_DOUBLE) {
            int button;
            held = -1;
            button = mouse_press(d, &e, &held);
            if (button >= 0) {
                return button;
            }
            continue;
        }
        if (e.kind == E_DRAG && held >= 0) {
            struct control *list = control(d, held);
            if (e.col < d->col + list->col + list->width - 1) {
                list_choose(d, held, list->at + e.row - d->row - list->row);
            }
            continue;
        }
        if (e.kind == E_WHEEL && c->kind == D_LIST) {
            list_choose(d, d->focus, c->value + (e.wheel > 0 ? 3 : -3));
            continue;
        }
        if (e.kind == E_WHEEL && d->small) {
            move_part(d, 0, e.wheel > 0 ? 3 : -3);
        }
        if (e.kind != E_KEY) {
            continue;
        }
        if (e.code == KEY_ESC) {
            return -1;
        }
        if (d->small && c->kind != D_LIST && (e.code == KEY_PGUP || e.code == KEY_PGDN)) {
            move_part(d, 0, e.code == KEY_PGUP ? 3 - d->box[3] : d->box[3] - 3);
            continue;
        }
        if (e.code == KEY_TAB) {
            step_focus(d, e.shift ? -1 : 1);
            continue;
        }
        if (e.code == KEY_ENTER) {
            int button = c->kind == D_BUTTON ? d->focus : first_button(d);
            if (press(d, button)) {
                return button;
            }
            continue;
        }
        if (e.alt) {
            hot = hot_control(d, e.code <= 'Z' ? e.code : 0);
            if (hot >= 0 && activate(d, hot)) {
                return hot;
            }
            continue;
        }
        if (c->kind == D_FIELD) {
            if (field_key(c, &e)) {
                dialog_paint(d, d->focus);
            } else if (e.code == KEY_UP || e.code == KEY_DOWN) {
                step_focus(d, e.code == KEY_UP ? -1 : 1);
            }
            continue;
        }
        if (c->kind == D_LIST) {
            list_key(d, &e);
            continue;
        }
        if (e.code == KEY_SPACE) {
            if (activate(d, d->focus)) {
                return d->focus;
            }
            continue;
        }
        if (e.code == KEY_UP || e.code == KEY_LEFT || e.code == KEY_DOWN || e.code == KEY_RIGHT) {
            int step = e.code == KEY_UP || e.code == KEY_LEFT ? -1 : 1;
            int next = d->focus + step;
            if (c->kind == D_RADIO) {
                if (next >= 0 && next < d->count && control(d, next)->kind == D_RADIO) {
                    choose_radio(d, next);
                }
            } else {
                step_focus(d, step);
            }
            continue;
        }
        hot = hot_control(d, toupper(e.ch));
        if (hot >= 0 && activate(d, hot)) {
            return hot;
        }
    }
}

int dialog_run(struct dialog *d)
{
    int result;
    d->box[2] = d->width < seen_cols ? d->width : seen_cols;
    d->box[3] = d->height < seen_rows ? d->height : seen_rows;
    d->small = d->box[2] < d->width || d->box[3] < d->height;
    open_box(d->box[2], d->box[3], d->title, &d->box[0], &d->box[1]);
    d->col = d->box[0];
    d->row = d->box[1];
    sheet_owner = NULL;
    for (int i = 0; i < d->count; i++) {
        struct control *c = control(d, i);
        c->first = 0;
        c->fresh = 0;
        c->at = 0;
        if (c->kind == D_FIELD) {
            c->at = strlen(c->text);
            c->fresh = i == d->focus;
        }
        if (i != d->focus) {
            dialog_paint(d, i);
        }
    }
    dialog_paint(d, d->focus);
    if (d->small && control(d, 0)->kind == D_TEXT) {
        show_part(d, 0, 0);            /* a message begins with its text, not with its button */
    }
    result = dialog_loop(d);
    sheet_owner = NULL;
    uncover();
    con_cursor(0, 0, CURSOR_HIDDEN);
    return result;
}

/* --- messages --- */

#define MOST_LINES 16

/* How much of the text goes into a line of this width: a word is not cut unless it is longer than the line. */
static int line_length(const char *text, int width)
{
    int length = strcspn(text, "\n");
    int cut = width;
    if (length <= width) {
        return length;
    }
    while (cut > 0 && text[cut] != ' ') {
        cut--;
    }
    return cut ? cut : width;
}

int message(const char *title, const char *text, const char *buttons)
{
    struct control controls[MOST_LINES + 5];
    struct dialog d;
    char lines[MOST_LINES][74];
    char labels[4][20];
    int count = 0;
    int width = strlen(title) + 6;
    int buttons_width = 0;
    int button_count = 0;
    int text_count;
    int room = seen_cols < 78 ? seen_cols - 6 : 72;
    memset(controls, 0, sizeof(controls));
    memset(&d, 0, sizeof(d));
    while (*text && count < MOST_LINES) {
        int length = line_length(text, room < 10 ? 10 : room);
        strlcpy(lines[count], text, length + 1);
        text += length + (text[length] == '\n' || text[length] == ' ');
        controls[count].label = lines[count];
        controls[count].col = 3;
        controls[count].row = count + 2;
        if (strlen(lines[count]) + 6 > width) {
            width = strlen(lines[count]) + 6;
        }
        count++;
    }
    text_count = count;
    while (*buttons && button_count < 4) {
        int length = strcspn(buttons, "|");
        strlcpy(labels[button_count], buttons, length + 1);
        buttons += length + (buttons[length] == '|');
        controls[count].kind = D_BUTTON;
        controls[count].label = labels[button_count];
        controls[count].row = text_count + 3;
        controls[count].col = buttons_width;
        buttons_width += label_width(labels[button_count]) + 6;
        button_count++;
        count++;
    }
    if (width < buttons_width + 4) {
        width = buttons_width + 4;
    }
    for (int i = text_count; i < count; i++) {
        controls[i].col += (width - buttons_width + 2) / 2;
    }
    d.title = title;
    d.width = width;
    d.height = text_count + 5;
    d.controls = controls;
    d.count = count;
    d.focus = text_count;
    count = dialog_run(&d);
    return count < 0 ? -1 : count - text_count;
}

int complain(const char *what, int error)
{
    char text[240];
    snprintf(text, sizeof(text), "%.70s\n%s.", what, strerror(error));
    message("Problem", text, "&OK");
    return 0;
}
