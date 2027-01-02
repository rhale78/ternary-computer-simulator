/* menus.c - TIDE's answers to what the files of EDIT ask: the menus, and what stands in the frames and in the last row. */
#include "tide.h"

const char editor_name[] = "TIDE";
const char options_file[] = "C:\\BIN\\TIDE.INI";
const char help_file[] = "C:\\HELP\\TIDE.HLP";

static const struct item file_items[] = {
    { "&New", "", M_NEW, "Starts with an empty program" },
    { "&Open...", "Ctrl+O", M_OPEN, "Loads a program from the disk" },
    { "&Save", "Ctrl+S", M_SAVE, "Writes the program to the disk" },
    { "Save &As...", "", M_SAVE_AS, "Writes the program under another name" },
    { NULL },
    { "&Print to file...", "", M_PRINT, "Writes pages with headings, and line numbers if you like" },
    { NULL },
    { "E&xit", "Alt+X", M_EXIT, "Leaves TIDE and goes back to the prompt" },
};
static const struct item edit_items[] = {
    { "&Undo", "Ctrl+Z", M_UNDO, "Takes the last change back" },
    { "&Redo", "Ctrl+Shift+Z", M_REDO, "Makes a change again that was taken back" },
    { NULL },
    { "Cu&t", "Ctrl+X", M_CUT, "Moves the selected text to the clipboard" },
    { "&Copy", "Ctrl+C", M_COPY, "Copies the selected text to the clipboard" },
    { "&Paste", "Ctrl+V", M_PASTE, "Inserts the text on the clipboard" },
    { "Cl&ear", "Del", M_CLEAR, "Deletes the selected text" },
    { "Select &All", "Ctrl+A", M_SELECT_ALL, "Selects the whole text" },
    { NULL },
    { "Co&mplete", "Ctrl+Space, Ctrl+Enter", M_COMPLETE, "Lists what could stand at the cursor" },
};
static const struct item search_items[] = {
    { "&Find...", "Ctrl+F", M_FIND, "Looks for a text" },
    { "&Repeat find", "F3", M_REPEAT, "Looks for the same text again; Shift+F3 goes backwards" },
    { "&Change...", "", M_CHANGE, "Replaces a text by another one" },
    { NULL },
    { "&Go to line...", "Ctrl+G", M_GOTO, "Goes to the line with a certain number" },
    { "Matching &bracket", "Ctrl+]", M_BRACKET, "Goes to the other bracket of a pair" },
    { "&Next message", "F4", M_NEXT_ERROR, "Goes to the next line that the compiler complained about" },
};
static const struct item view_items[] = {
    { "&Parts of the program", "F2", M_OUTLINE, "Lists functions, classes, watches and tests, and goes to one" },
    { NULL },
    { "&Split", "", M_SPLIT, "Shows two windows, or one again" },
    { "Second &file...", "", M_SECOND, "Loads another file into the second window" },
    { "Next &window", "F6", M_NEXT_WINDOW, "Goes to the other window" },
    { "&Higher window", "Alt+Plus", M_GROW, "Gives the active window one row more" },
    { "&Lower window", "Alt+Minus", M_SHRINK, "Takes a row from the active window" },
    { NULL },
    { "&Output screen", "F4, Alt+F5", M_OUTPUT, "Shows what the program has written" },
};
static const struct item insert_items[] = {
    { "&If", "", M_BLOCK, "Does something only when a condition is yes" },
    { "If and &else", "", M_BLOCK + 1, "Does one of two things" },
    { "&For each", "", M_BLOCK + 2, "Does something with each item of a list, map or text" },
    { "Co&unt", "", M_BLOCK + 3, "Does something for each number from 1 to 10" },
    { "&While", "", M_BLOCK + 4, "Goes on as long as a condition is yes" },
    { "&Match", "", M_BLOCK + 5, "Chooses one of several lines by a value" },
    { NULL },
    { "Fu&nction", "", M_BLOCK + 6, "Gives a piece of the program a name and arguments" },
    { "&Class", "", M_BLOCK + 7, "Describes things that have fields and functions of their own" },
    { "&Test", "", M_BLOCK + 12, "Looks whether the program is right, without running it" },
    { "T&ry", "", M_BLOCK + 11, "Goes on after an error" },
    { NULL },
    { "On c&hange", "", M_BLOCK + 8, "Runs each time a variable gets another value" },
    { "&Once", "", M_BLOCK + 9, "Runs the first time a condition is yes" },
    { "Ever&y second", "", M_BLOCK + 10, "Runs again and again" },
    { NULL },
    { "Win&dow", "", M_BLOCK + 13, "A small program with a window and a button" },
};
static const struct item run_items[] = {
    { "Translate and &start", "F5", M_BUILD_RUN, "Saves, translates and starts the program" },
    { "&Run", "Ctrl+F5", M_RUN, "Starts the program as it was translated last" },
    { "&Tests", "Shift+F7", M_TESTS, "Runs the tests that are written in the program" },
    { "&Only translate", "F7", M_COMPILE, "Looks for mistakes and makes the program" },
    { NULL },
    { "Program &arguments...", "", M_ARGUMENTS, "What args() gives in the program" },
};
static const struct item debug_items[] = {
    { "&Go on", "F5", M_GO, "Runs up to the next breakpoint" },
    { "&Step", "F8", M_STEP, "One line; goes into functions. The first one starts the program" },
    { "Step &over", "F10", M_OVER, "One line; functions that it calls run through" },
    { "Run to &cursor", "Ctrl+F10", M_TO_CURSOR, "Stops when the line of the cursor comes" },
    { "&End the program", "Shift+F5", M_END, "Stops it for good" },
    { NULL },
    { "&Breakpoint", "F9", M_BREAK, "The program stops at this line, or in this function or watch" },
    { "Stop when it c&hanges", "Ctrl+F9", M_CHANGES, "The variable at the cursor: the program runs until its value is another one" },
    { "&Remove all breakpoints", "", M_NO_BREAKS, "The program runs through again" },
    { NULL },
    { "&Watches...", "Shift+F9", M_WATCHES, "All of on, when, once and every: awake or not, and how often they ran" },
    { "Screen of the &program", "F4", M_OUTPUT, "Shows what the program has written" },
};
static const struct item option_items[] = {
    { "Tab &width...", "", M_TAB, "How far the Tab key goes" },
    { "&Auto indent", "", M_INDENT, "A new line begins below the one before it" },
    { "&Syntax colours", "", M_COLOURS, "Colours for words, numbers and texts" },
    { "&List behind a point", "", M_AFTER_POINT, "Lists by itself what a thing has, behind its point" },
    { "&Mark mistakes", "", M_CHECK_LINES, "Marks unknown names and missing ends while you write" },
    { "&Colour scheme...", "", M_SCHEME, "Blue, black, paper or amber" },
};
static const struct item help_items[] = {
    { "&Word at the cursor", "F1", M_HELP_WORD, "Explains the word of Tercet at the cursor" },
    { "&Index", "Shift+F1", M_HELP_INDEX, "All words of Tercet" },
    { "Usual &mistakes", "", M_HELP_MISTAKES, "What the messages mean, and what helps" },
    { "Your &first program", "", M_FIRST, "Ten small steps, done here in the editor" },
    { "&Keys", "", M_HELP_KEYS, "What every key does" },
    { "Using &TIDE", "", M_HELP_TIDE, "Writing a program, running it, finding mistakes" },
    { NULL },
    { "&About TIDE", "", M_ABOUT, "Version and memory" },
};

#define ITEMS(a) a, sizeof(a) / sizeof(struct item)
const struct menu menus[] = {
    { "&File", ITEMS(file_items), 28 },
    { "&Edit", ITEMS(edit_items), 38 },
    { "&Search", ITEMS(search_items), 29 },
    { "&View", ITEMS(view_items), 32 },
    { "&Insert", ITEMS(insert_items), 20 },
    { "&Run", ITEMS(run_items), 32 },
    { "&Debug", ITEMS(debug_items), 36 },
    { "&Options", ITEMS(option_items), 26 },
    { "&Help", ITEMS(help_items), 32 },
};
const int menu_count = sizeof(menus) / sizeof(struct menu);

void view_title(struct view *v, char *text, int size)
{
    snprintf(text, size, " %s%s%s ", doc_modified(v->doc) ? "* " : "", doc_name(v->doc), v->doc->readonly ? " (read-only)" : "");
}

int line_colour(struct doc *d, int line)
{
    if (is_here(d, line)) {
        return C_RUNNING;
    }
    if (line != d->marked && has_break(d, line)) {
        return C_STOP;
    }
    return line == d->marked ? problem_good() ? C_RUNNING : C_ERROR : -1;
}

const char *const *status_hints(void)
{
    static const char *const without[] = { "F1", "Help", "F5", "Run", "F6", "Window", "Alt", "Menu", NULL };
    static const char *const with[] = { "F1", "Help", "F4", "Message", "F5", "Run", "F6", "Window", "Alt", "Menu", NULL };
    static const char *const debugging[] = { "F8", "Step", "F10", "Over", "F5", "Go on", "F4", "Screen", NULL };
    return debug_state ? debugging : problem_count ? with : without;
}
