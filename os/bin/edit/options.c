/* options.c - tab width, indent and colours: the dialogs and the file that remembers them. */
#include "edit.h"

struct options options = { 4, 1, 1, 0, 1, 1 };

void load_options(void)
{
    char line[82];
    int value;
    FILE *f = fopen(options_file, "r");
    if (f == NULL) {
        return;
    }
    while (fgets(line, sizeof(line), f)) {
        char *equals = strchr(line, '=');
        if (equals == NULL) {
            continue;
        }
        value = atoi(equals + 1);
        *equals = 0;
        if (strcmp(line, "tab") == 0 && value >= 1 && value <= 16) {
            options.tab = value;
        } else if (strcmp(line, "indent") == 0) {
            options.indent = value != 0;
        } else if (strcmp(line, "colours") == 0) {
            options.colours = value != 0;
        } else if (strcmp(line, "scheme") == 0 && value >= 0 && value <= 3) {
            options.scheme = value;
        } else if (strcmp(line, "check") == 0) {
            options.check = value != 0;
        } else if (strcmp(line, "tidy") == 0) {
            options.tidy = value != 0;
        }
    }
    fclose(f);
}

void save_options(void)
{
    FILE *f = fopen(options_file, "w");
    if (f) {                           /* a disk that cannot be written only means: not remembered */
        fprintf(f, "tab=%d\nindent=%d\ncolours=%d\nscheme=%d\ncheck=%d\ntidy=%d\n", options.tab, options.indent, options.colours,
                options.scheme, options.check, options.tidy);
        fclose(f);
    }
}

void tab_dialog(void)
{
    static char number[4];
    static struct control controls[] = {
        { D_FIELD, 3, 2, 4, 0, "&Tab width, 1 to 16:", number, 3 },
        { D_BUTTON, 3, 4, 0, 0, "OK" },
        { D_BUTTON, 12, 4, 0, 0, "Cancel" },
    };
    static struct dialog dialog = { "Tab width", 32, 6, controls, 3 };
    int value;
    itoa(options.tab, number, 10);
    dialog.focus = 0;
    if (dialog_run(&dialog) != 1) {
        return;
    }
    value = atoi(number);
    if (value < 1 || value > 16) {
        message("Tab width", "Please choose a number from 1 to 16.", "&OK");
        return;
    }
    options.tab = value;
}

void scheme_dialog(void)
{
    static struct control controls[] = {
        { D_RADIO, 4, 2, 0, 0, "&Night blue" },
        { D_RADIO, 4, 3, 0, 0, "&Blackboard" },
        { D_RADIO, 4, 4, 0, 0, "&Paper" },
        { D_RADIO, 4, 5, 0, 0, "&Amber" },
        { D_BUTTON, 3, 7, 0, 0, "OK" },
        { D_BUTTON, 12, 7, 0, 0, "Cancel" },
    };
    static struct dialog dialog = { "Colour scheme", 28, 9, controls, 6 };
    for (int i = 0; i < 4; i++) {
        controls[i].value = i == options.scheme;
    }
    dialog.focus = options.scheme;
    if (dialog_run(&dialog) != 4) {
        return;
    }
    for (int i = 0; i < 4; i++) {
        if (controls[i].value) {
            options.scheme = i;
        }
    }
    set_scheme(options.scheme);
}

/* Everything at once, from the View menu; the Options menu changes one thing at a time. */
void options_dialog(void)
{
    static char number[4];
    static struct control controls[] = {
        { D_FIELD, 3, 2, 4, 0, "&Tab width, 1 to 16:", number, 3 },
        { D_CHECK, 3, 4, 0, 0, "A&uto indent" },
        { D_CHECK, 3, 5, 0, 0, "&Syntax colours" },
        { D_RADIO, 3, 7, 0, 0, "&Night blue" },
        { D_RADIO, 3, 8, 0, 0, "&Blackboard" },
        { D_RADIO, 3, 9, 0, 0, "&Paper" },
        { D_RADIO, 3, 10, 0, 0, "&Amber" },
        { D_BUTTON, 3, 12, 0, 0, "OK" },
        { D_BUTTON, 12, 12, 0, 0, "Cancel" },
    };
    static struct dialog dialog = { "Options", 34, 14, controls, 9 };
    int value;
    itoa(options.tab, number, 10);
    controls[1].value = options.indent;
    controls[2].value = options.colours;
    for (int i = 0; i < 4; i++) {
        controls[3 + i].value = i == options.scheme;
    }
    dialog.focus = 0;
    if (dialog_run(&dialog) != 7) {
        return;
    }
    value = atoi(number);
    if (value < 1 || value > 16) {
        message("Options", "Please choose a tab width from 1 to 16.", "&OK");
        return;
    }
    options.tab = value;
    options.indent = controls[1].value;
    options.colours = controls[2].value;
    for (int i = 0; i < 4; i++) {
        if (controls[3 + i].value) {
            options.scheme = i;
        }
    }
    set_scheme(options.scheme);
}
