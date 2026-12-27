/* menus.c - the menus, the dialogs, and the commands behind them. */
#include <tools.h>
#include "ui.h"

static const struct item file_items[] = {
    { "&Address...", "Ctrl+L", B_ADDRESS, "Goes to an address of the network, or to a file" },
    { "&Open file...", "Ctrl+O", B_FILE, "Shows a page or a text of this computer" },
    { "&Reload", "F5", B_AGAIN, "Fetches the page once more" },
    { NULL },
    { "&Save page...", "Ctrl+S", B_SAVE, "Writes the HTML of this page into a file" },
    { "Save &link...", "Ctrl+T", B_SAVE_TARGET, "Writes into a file what the chosen link leads to" },
    { NULL },
    { "E&xit", "Alt+X", B_EXIT, "Leaves BROWSE" },
};
static const struct item go_items[] = {
    { "&Back", "Backspace", B_BACK, "To the page before this one" },
    { "&Forward", "Alt+\u{2192}", B_ON, "To the page you have come back from" },
    { "&Start page", "", B_HOME, "The page that comes when BROWSE is started without an address" },
    { NULL },
    { "Book&marks", "Ctrl+B", B_MARKS, "The pages you have made a bookmark for" },
    { "&New bookmark", "Ctrl+D", B_MARK, "Writes this address into C:\\BOOKMARK.HTM" },
};
static const struct item view_items[] = {
    { "&Find...", "Ctrl+F", B_FIND, "Looks for a text on this page" },
    { "Find &next", "F3", B_NEXT, "Looks for the same text again; Shift+F3 goes backwards" },
    { NULL },
    { "&HTML", "Ctrl+U", B_SOURCE, "Shows what the server has sent, or the page again" },
};
static const struct item help_items[] = {
    { "&Help", "F1", B_HELP, "The keys, and what BROWSE cannot do" },
    { "&About BROWSE", "", B_ABOUT, "What BROWSE tells a server, and what it keeps" },
};

#define ITEMS(a) a, sizeof(a) / sizeof(struct item)
const struct menu menus[] = {
    { "&File", ITEMS(file_items), 27 },
    { "&Go", ITEMS(go_items), 28 },
    { "&View", ITEMS(view_items), 22 },
    { "&Help", ITEMS(help_items), 21 },
};
const int menu_count = sizeof(menus) / sizeof(struct menu);

int command_enabled(int command)
{
    switch (command) {
    case B_BACK:
        return visit_can(-1);
    case B_ON:
        return visit_can(1);
    case B_SAVE_TARGET:
        return chosen_kind() >= 0 && chosen_kind() <= SPOT_PICTURE;
    case B_AGAIN:
    case B_SAVE:
    case B_SOURCE:
    case B_FIND:
    case B_MARK:
        return page.source != NULL;
    }
    return 1;
}

int command_checked(int command)
{
    return command == B_SOURCE && visit_shows_source();
}

/* --- what visit.c asks for --- */

int ui_ask(const char *title, const char *text, const char *buttons)
{
    char *all = malloc(2 * strlen(text) + 1);
    char *p = all;
    int last = 0;
    int answer;
    for (const char *b = buttons; *b; b++) {
        last += *b == '|';
    }
    while (all && *text) {             /* an & would mark a key */
        if (*text == '&') {
            *p++ = '&';
        }
        *p++ = *text++;
    }
    if (all) {
        *p = 0;
    }
    answer = message(title, all ? all : text, buttons);
    free(all);
    return answer < 0 ? last : answer;
}

int ui_name(char *path, const char *title)
{
    while (save_dialog(path, title)) {
        if (confirm_overwrite(path)) {
            return 1;
        }
    }
    return 0;
}

static int option_spot;
static char option_text[61];

static char *option_item(int index)
{
    if (!choice_option(&page, option_spot, index, option_text, sizeof(option_text), NULL, 0)) {
        option_text[0] = 0;
    }
    return option_text;
}

int ui_choose(int spot)
{
    static struct control controls[] = {
        { D_LIST, 2, 1, 50, 10, "" },
        { D_BUTTON, 14, 12, 0, 0, "&OK" },
        { D_BUTTON, 28, 12, 0, 0, "Cancel" },
    };
    struct dialog d;
    int count = 0;
    memset(&d, 0, sizeof(d));
    option_spot = spot;
    while (choice_option(&page, spot, count, NULL, 0, NULL, 0)) {
        count++;
    }
    controls[0].item = option_item;
    controls[0].count = count;
    controls[0].value = count > page.spots[spot].on ? page.spots[spot].on : count - 1;
    controls[0].at = 0;
    d.title = "Choose";
    d.width = 56;
    d.height = 14;
    d.controls = controls;
    d.count = 3;
    if (dialog_run(&d) != 1 || controls[0].value < 0) {
        return 0;
    }
    spot_choose(&page, spot, controls[0].value);
    return 1;
}

/* --- the dialogs of BROWSE --- */

static int ask_text(const char *title, const char *label, char *text, int size, const char *hint)
{
    static struct control controls[] = {
        { D_FIELD, 3, 2, 0, 0, NULL },
        { D_TEXT, 3, 4, 0, 0, NULL },
        { D_BUTTON, 20, 6, 0, 0, "&OK" },
        { D_BUTTON, 34, 6, 0, 0, "Cancel" },
    };
    struct dialog d;
    memset(&d, 0, sizeof(d));
    controls[0].label = label;
    controls[0].text = text;
    controls[0].size = size;
    controls[0].width = 57 - label_width(label);
    controls[0].at = strlen(text);
    controls[0].first = 0;
    controls[0].fresh = 1;
    controls[1].label = hint;
    d.title = title;
    d.width = 64;
    d.height = 8;
    d.controls = controls;
    d.count = 4;
    return dialog_run(&d) == 2;
}

static void go_to_address(void)
{
    char *text = malloc(URL_MOST);
    if (text == NULL) {
        return;
    }
    strcpy(text, url_kind(now.url) >= URL_HTTP ? now.url : "");
    if (ask_text("Address", "&Go to", text, URL_MOST, "For example ANNA, 10.18.0.2/index.htm or C:\\HELP\\BROWSE.HTM") && text[0]) {
        changed(visit_typed(text));
    }
    free(text);
}

static char wanted[61];

static void find(int step)
{
    int line = marked_length ? marked_line : step > 0 ? top : top + rows - 1;
    int col = marked_length ? marked_col : -1;
    if (wanted[0] == 0) {
        return;
    }
    line = page_find(&page, wanted, line, step, &col);
    if (line < 0) {
        marked_length = 0;
        show_page();
        status("This text is not on the page.");
        return;
    }
    marked_line = line;
    marked_col = col;
    marked_length = strlen(wanted);
    if (line < top || line >= top + rows) {
        top = line - rows / 3;
        top = top > page.count - rows ? page.count - rows : top;
        top = top < 0 ? 0 : top;
    }
    show_page();
}

static void open_a_file(void)
{
    char path[PATH_MAX];
    path[0] = 0;
    if (open_dialog(path, "Open a file")) {
        changed(visit_typed(path));
    }
}

void command(int what)
{
    if (!command_enabled(what)) {
        return;
    }
    say[0] = 0;
    switch (what) {
    case B_ADDRESS:
        go_to_address();
        break;
    case B_FILE:
        open_a_file();
        break;
    case B_AGAIN:
        changed(visit_again());
        break;
    case B_SAVE:
        visit_save_page();
        break;
    case B_SAVE_TARGET:
        visit_save_target(chosen);
        break;
    case B_EXIT:
        leaving = 1;
        return;
    case B_BACK:
        changed(visit_back(-1));
        break;
    case B_ON:
        changed(visit_back(1));
        break;
    case B_HOME:
        changed(visit("C:\\HELP\\BROWSE.HTM", "", NULL));
        break;
    case B_MARKS:
        changed(visit_marks());
        break;
    case B_MARK:
        visit_mark();
        break;
    case B_FIND:
        if (ask_text("Find", "&Text", wanted, sizeof(wanted), "Small and capital letters are the same.")) {
            marked_length = 0;
            find(1);
        }
        return;
    case B_NEXT:
    case B_BEFORE:
        if (wanted[0] == 0) {
            command(B_FIND);
        } else {
            find(what == B_NEXT ? 1 : -1);
        }
        return;
    case B_SOURCE:
        visit_source();
        changed(1);
        break;
    case B_HELP:
        tool_helpwindow("BROWSE");
        break;
    case B_ABOUT:
        message("About BROWSE", "BROWSE 1.0 shows pages of HTML.\n \nA server is told the address you want, \"BROWSE/1.0 (TernDOS)\" and what "
            "you write into a form. Nothing else: no cookies, and not where you come from. A picture comes when you press Enter on it, and its "
            "server learns that you read the page.\n \n"
            "Only bookmarks and what you save go to the disk. Where you have been is forgotten when BROWSE ends.\n \n"
            "This version reads http only, not https.", "&OK");
        break;
    }
    show_all();
}
