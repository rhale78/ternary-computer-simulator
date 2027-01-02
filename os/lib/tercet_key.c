/* tercet_key.c - the names of keys in Tercet, and whether one is down. */
#include <tercet.h>
#include <string.h>
#include <stdlib.h>
#include <dos.h>

static const struct { int code; char *name; } names[] = {
    { KEY_BACKSPACE, "backspace" }, { KEY_TAB, "tab" }, { KEY_ENTER, "enter" }, { KEY_ESC, "esc" }, { KEY_PGUP, "pgup" },
    { KEY_PGDN, "pgdn" }, { KEY_END, "end" }, { KEY_HOME, "home" }, { KEY_LEFT, "left" }, { KEY_UP, "up" }, { KEY_RIGHT, "right" },
    { KEY_DOWN, "down" }, { KEY_INS, "ins" }, { KEY_DEL, "del" },
};

/* a, B, up, f1, ctrl+s, alt+x; 0 for Shift alone and the like */
int __t_key_name(int key)
{
    char text[27];
    int code = KEY_CODE(key);
    int letter = KEY_CHAR(key);
    char *name = NULL;
    text[0] = 0;
    for (int i = 0; i < sizeof(names) / sizeof(names[0]); i++) {
        if (names[i].code == code) {
            name = names[i].name;
        }
    }
    if (HAS_CTRL(key) && !(HAS_ALT(key) && letter >= ' ')) {
        strcpy(text, "ctrl+");
    } else if (HAS_ALT(key) && !HAS_CTRL(key)) {
        strcpy(text, "alt+");
    } else if (name == NULL && letter >= ' ') {
        text[0] = letter;
        return t_text(text, 1);
    }
    if (name) {
        strcat(text, name);
    } else if (code >= KEY_F1 && code < KEY_F1 + 12) {
        strcat(text, "f");
        itoa(code - KEY_F1 + 1, text + strlen(text), 10);
    } else if (code >= '0' && code <= 'Z') {
        int length = strlen(text);
        text[length] = code >= 'A' ? code + 32 : code;
        text[length + 1] = 0;
    } else {
        return 0;
    }
    return t_textz(text);
}

/* held("left"), held("a"): 1 while the key is down, otherwise -1 */
int t_held(int text, int line)
{
    static const struct { int code; char *name; } more[] = {
        { KEY_SPACE, "space" }, { KEY_SPACE, " " }, { 16, "shift" }, { 17, "ctrl" }, { 18, "alt" }
    };
    struct t_text *t = (struct t_text *)text;
    int first = t->at[0];
    int code = -1;
    int number;
    for (int i = 0; i < sizeof(names) / sizeof(names[0]); i++) {
        if (strcmp(names[i].name, t->at) == 0) {
            code = names[i].code;
        }
    }
    for (int i = 0; i < sizeof(more) / sizeof(more[0]); i++) {
        if (strcmp(more[i].name, t->at) == 0) {
            code = more[i].code;
        }
    }
    if (t->length == 1 && (first >= '0' && first <= '9' || first >= 'A' && first <= 'Z')) {
        code = first;
    } else if (t->length == 1 && first >= 'a' && first <= 'z') {
        code = first - 32;
    } else if (first == 'f' && t->length > 1) {
        number = atoi(t->at + 1);
        code = number >= 1 && number <= 12 ? KEY_F1 + number - 1 : -1;
    }
    if (code < 0) {
        int mark = t_open(line);
        t_puts("there is no key \"", 17);
        t_put(text);
        t_putc('"');
        t_fail(t_close(mark), line);
    }
    return dos_held(code) ? 1 : -1;
}
