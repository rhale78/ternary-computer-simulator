/* guikey.c - the names of keys in menus: "Ctrl+O", "F3", "Shift+Del". */
#include <string.h>
#include <ctype.h>
#include <stdlib.h>
#include <gui.h>
#include <guishare.h>

static const char *names[] = { "Enter", "Esc", "Space", "Tab", "Del", "Ins", "Home", "End", "PgUp", "PgDn", "Left", "Right",
                               "Up", "Down", "Backspace" };
static const char codes[] = { KEY_ENTER, KEY_ESC, KEY_SPACE, KEY_TAB, KEY_DEL, KEY_INS, KEY_HOME, KEY_END, KEY_PGUP, KEY_PGDN,
                              KEY_LEFT, KEY_RIGHT, KEY_UP, KEY_DOWN, KEY_BACKSPACE };

int __gui_key(const char *name)
{
    int mods = 0;
    for (;;) {
        if (strnicmp(name, "Ctrl+", 5) == 0) {
            mods += MOD_CTRL;
            name += 5;
        } else if (strnicmp(name, "Alt+", 4) == 0) {
            mods += MOD_ALT;
            name += 4;
        } else if (strnicmp(name, "Shift+", 6) == 0) {
            mods += MOD_SHIFT;
            name += 6;
        } else {
            break;
        }
    }
    if (mods > MOD_SHIFT + MOD_CTRL + MOD_ALT) {
        return 0;                      /* the same one twice */
    }
    if (toupper(name[0]) == 'F' && isdigit(name[1])) {
        int number = atoi(name + 1);
        return number >= 1 && number <= 12 ? KEY_F1 + number - 1 + 243 * mods : 0;
    }
    for (int i = 0; i < sizeof(codes); i++) {
        if (stricmp(name, names[i]) == 0) {
            return codes[i] + 243 * mods;
        }
    }
    return isalnum(name[0]) && name[0] < 128 && name[1] == 0 ? toupper(name[0]) + 243 * mods : 0;
}
