/* dialog.c - questions. A dialog is a window that lies on top until it has its answer. While it waits, dialog_run()
   does what the main loop does otherwise, so clocks and terminals go on. */
#include "win.h"

int dialog_run(struct window *w)
{
    int result;
    while (!w->over && !leaving) {
        struct event e;
        next_event(&e);
        if (!leaving) {
            dispatch(&e);
        }
    }
    result = w->over ? w->result : -1;
    window_drop(w);
    return result;
}

void dialog_end(struct window *w, int result)
{
    w->over = 1;
    w->result = result;
}

/* --- a message ---------------------------------------------------------------------------------------------------------- */

#define MOST_BUTTONS 3
#define MOST_LINES 8
#define TEXT_WIDTH 330

struct note {
    int icon;
    int lines;
    int buttons;
    char *line[MOST_LINES];
    char text[400];
    char labels[60];
    struct control controls[MOST_BUTTONS];
};

static int message_run(struct window *w, int what, int a, int b)
{
    struct note *n = w->data;
    switch (what) {
    case W_PAINT:
        d_picture(15, 14, &win_icons[n->icon]);
        for (int i = 0; i < n->lines; i++) {
            d_text(66, 16 + (n->lines == 1 ? 8 : n->lines == 2 ? 2 : 0) + i * 14, n->line[i], C_INK);
        }
        break;
    case W_COMMAND:
        dialog_end(w, a);
        break;
    case W_CLOSE:
        dialog_end(w, n->buttons - 1);
        return 1;
    }
    return 0;
}

/* Breaks the text into lines that fit. Returns the width of the widest one. */
static int break_lines(struct note *n)
{
    char *p = n->text;
    int widest = 0;
    while (*p && n->lines < MOST_LINES) {
        char *space = NULL;
        char *start = p;
        int width;
        for (;;) {
            char end = *p;
            if (end == 0 || end == '\n' || end == ' ') {
                *p = 0;
                width = text_width(start);
                *p = end;
                if (width > TEXT_WIDTH && space) {
                    p = space;
                    break;
                }
                space = p;
                if (end != ' ') {
                    break;
                }
            }
            p++;
        }
        if (*p) {
            *p++ = 0;
        }
        n->line[n->lines++] = start;
        width = text_width(start);
        widest = width > widest ? width : widest;
    }
    return widest;
}

int message(int icon, const char *title, const char *text, const char *buttons)
{
    struct note *n = calloc(1, sizeof(struct note));
    struct window *w;
    int width;
    int x;
    int height;
    int result;
    char *label;
    if (n == NULL) {
        return -1;
    }
    n->icon = icon;
    strlcpy(n->text, text, sizeof(n->text));
    strlcpy(n->labels, buttons, sizeof(n->labels));
    width = break_lines(n) + 66 + 24;
    label = n->labels;
    while (label && n->buttons < MOST_BUTTONS) {
        struct control *c = &n->controls[n->buttons];
        char *end = strchr(label, '|');
        if (end) {
            *end++ = 0;
        }
        c->kind = C_BUTTON;
        c->id = n->buttons++;
        c->text = label;
        c->width = label_width(label) + 24 < 78 ? 78 : label_width(label) + 24;
        c->height = 22;
        label = end;
    }
    n->controls[0].value = 1;
    x = 12;
    for (int i = 0; i < n->buttons; i++) {
        x += n->controls[i].width + 12;
    }
    width = width < x ? x : width;
    width = width < bold_width(title) + 48 ? bold_width(title) + 48 : width;
    height = 16 + (n->lines < 3 ? 32 : n->lines * 14) + 14;
    x = (width - x + 24) / 2;
    for (int i = 0; i < n->buttons; i++) {
        n->controls[i].x = x;
        n->controls[i].y = height;
        x += n->controls[i].width + 12;
    }
    w = window_open(title, icon, F_DIALOG, width, height + 34, message_run, n);
    if (w == NULL) {
        result = n->buttons - 1;
        free(n);
        return result;
    }
    window_controls(w, n->controls, n->buttons);
    window_center(w);
    if (settings.bell && icon >= I_WARNING) {
        dos_beep(440, 60);
    }
    result = dialog_run(w);
    free(n);
    return result;
}

void problem(const char *what, int error)
{
    char text[PATH_MAX + 80];
    snprintf(text, sizeof(text), "%.100s\n%s.", what, error == E_NOMEM ? "There is not enough memory" : strerror(error));
    message(I_PROBLEM, "That did not work", text, "&OK");
}

/* --- one line of text -------------------------------------------------------------------------------------------------------- */

enum { A_LABEL, A_FIELD, A_OK, A_CANCEL, ANSWERS };

static int ask_run(struct window *w, int what, int a, int b)
{
    if (what == W_COMMAND && a >= A_OK) {
        dialog_end(w, a == A_OK);
    } else if (what == W_CLOSE) {
        dialog_end(w, 0);
        return 1;
    }
    return 0;
}

int ask_text(const char *title, const char *text, char *answer, int size)
{
    struct control c[ANSWERS];
    char typed[PATH_MAX];
    struct window *w;
    int width = text_width(text) + 24 < 300 ? 300 : text_width(text) + 24;
    memset(c, 0, sizeof(c));
    strlcpy(typed, answer, sizeof(typed));
    for (int i = 0; i < ANSWERS; i++) {
        c[i].kind = i == A_LABEL ? C_LABEL : i == A_FIELD ? C_FIELD : C_BUTTON;
        c[i].id = i;
        c[i].x = 12;
        c[i].y = i == A_LABEL ? 12 : i == A_FIELD ? 30 : 62;
        c[i].width = i < A_OK ? width - 24 : 78;
        c[i].height = i == A_LABEL ? LINE : i == A_FIELD ? 20 : 22;
    }
    c[A_LABEL].text = (char *)text;
    c[A_FIELD].text = typed;
    c[A_FIELD].count = size < PATH_MAX ? size : PATH_MAX;
    c[A_OK].text = "&OK";
    c[A_OK].value = 1;
    c[A_OK].x = width - 180;
    c[A_CANCEL].text = "&Cancel";
    c[A_CANCEL].x = width - 90;
    w = window_open(title, I_QUESTION, F_DIALOG, width, 96, ask_run, NULL);
    if (w == NULL) {
        return 0;
    }
    window_controls(w, c, ANSWERS);
    field_set(w, &c[A_FIELD], typed);
    window_center(w);
    if (dialog_run(w) != 1 || typed[0] == 0) {
        return 0;
    }
    strlcpy(answer, typed, size);
    return 1;
}

/* --- about ---------------------------------------------------------------------------------------------------------------------- */

void about(void)
{
    message(I_PROGRAMS, "About WIN", "WIN " VERSION "\nA graphical desktop for TernDOS on the TERN-1.\n \n"
            "648 x 486 pixels, three to a tryte. 27 colours, because a colour is three trits: red, green and blue, "
            "each off, half or full.", "&OK");
}
