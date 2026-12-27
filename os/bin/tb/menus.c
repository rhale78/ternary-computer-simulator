/* menus.c - TB's answers to what the files of EDIT ask: the menus, and what stands in the frames and in the last row. */
#include "tb.h"

const char options_file[] = "C:\\BIN\\TB.INI";
const char help_file[] = "C:\\HELP\\TB.HLP";

static const struct item file_items[] = {
    { "&New program", "", M_NEW, "Starts with an empty program" },
    { "&Open...", "Ctrl+O", M_OPEN, "Loads a program from the disk" },
    { "&Save", "Ctrl+S", M_SAVE, "Writes the program to the disk" },
    { "Save &As...", "", M_SAVE_AS, "Writes the program under another name" },
    { NULL },
    { "&Print to file...", "", M_PRINT, "Writes pages with headings, and line numbers if you like" },
    { NULL },
    { "E&xit", "Alt+X", M_EXIT, "Leaves TB and goes back to the prompt" },
};
static const struct item edit_items[] = {
    { "&Undo", "Ctrl+Z", M_UNDO, "Takes the last change back" },
    { "&Redo", "Ctrl+Shift+Z", M_REDO, "Makes a change again that was taken back" },
    { NULL },
    { "Cu&t", "Ctrl+X", M_CUT, "Moves the selected text to the clipboard" },
    { "&Copy", "Ctrl+C", M_COPY, "Copies the selected text to the clipboard" },
    { "&Paste", "Ctrl+V", M_PASTE, "Inserts the text on the clipboard" },
    { "Cl&ear", "Del", M_CLEAR, "Deletes the selected text" },
    { "Select &All", "Ctrl+A", M_SELECT_ALL, "Selects the whole text of the window" },
    { NULL },
    { "New &SUB...", "", M_NEW_SUB, "Begins a SUB in a window of its own" },
    { "New &FUNCTION...", "", M_NEW_FUNCTION, "Begins a FUNCTION in a window of its own" },
};
static const struct item view_items[] = {
    { "&SUBs...", "F2", M_LIST, "Lists the main program, its SUBs and FUNCTIONs" },
    { "&Next SUB", "Shift+F2", M_NEXT_PIECE, "Shows the next one of them" },
    { NULL },
    { "&Output screen", "F4", M_OUTPUT, "Shows what the program has printed or drawn" },
    { "Other &window", "F6", M_NEXT_WINDOW, "Goes to the immediate window or back to the program" },
    { "&Higher window", "Alt+Plus", M_GROW, "Gives the active window one row more" },
    { "&Lower window", "Alt+Minus", M_SHRINK, "Takes a row from the active window" },
};
static const struct item search_items[] = {
    { "&Find...", "Ctrl+F", M_FIND, "Looks for a text in this window" },
    { "&Repeat find", "F3", M_REPEAT, "Looks for the same text again; Shift+F3 goes backwards" },
    { "&Change...", "", M_CHANGE, "Replaces a text by another one" },
    { NULL },
    { "&Go to line...", "Ctrl+G", M_GOTO, "Goes to the line with a certain number" },
    { "Matching &bracket", "Ctrl+]", M_BRACKET, "Goes to the other bracket of a pair" },
};
static const struct item run_items[] = {
    { "&Start", "Shift+F5", M_START, "Runs the program from its beginning" },
    { "&Go on", "F5", M_CONTINUE, "Goes on where the program has stopped" },
    { NULL },
    { "&Check program", "Ctrl+F5", M_CHECK, "Looks for mistakes in the whole program without running it" },
};
static const struct item debug_items[] = {
    { "&Step", "F8", M_STEP, "Runs one statement" },
    { "Step &over", "F10", M_OVER, "Runs one statement; a SUB counts as one" },
    { "Run &to cursor", "F7", M_TO_CURSOR, "Runs until this line is next" },
    { NULL },
    { "&Breakpoint", "F9", M_BREAKPOINT, "The program will stop at this line, or not any more" },
    { "&Clear breakpoints", "", M_NO_BREAKPOINTS, "Takes all breakpoints away" },
    { "Set &next statement", "", M_NEXT_STATEMENT, "The stopped program will go on at this line" },
    { NULL },
    { "Add &watch...", "", M_ADD_WATCH, "Shows the value of an expression whenever the program stops" },
    { "&Delete watch...", "", M_DELETE_WATCH, "Takes such an expression away" },
    { "C&alls...", "", M_CALLS, "Which SUB runs, and who has called it" },
};
static const struct item option_items[] = {
    { "Check &lines", "", M_CHECK_LINES, "Looks for mistakes when the cursor leaves a line" },
    { "&Tidy lines", "", M_TIDY, "Writes the words of BASIC in capitals and puts spaces in" },
    { NULL },
    { "Tab &width...", "", M_TAB, "How far the Tab key goes" },
    { "&Auto indent", "", M_INDENT, "A new line begins below the one before it" },
    { "&Syntax colours", "", M_COLOURS, "Colours for words, numbers and texts" },
    { "&Colour scheme...", "", M_SCHEME, "Blue, black, paper or amber" },
};
static const struct item help_items[] = {
    { "&Index", "Shift+F1", M_HELP_INDEX, "All statements and functions" },
    { "&Word at the cursor", "F1", M_HELP_WORD, "Explains the word of BASIC under the cursor" },
    { "&Keys", "", M_HELP_KEYS, "What every key does" },
    { "Using &TB", "", M_HELP_TB, "Windows, SUBs, breakpoints and watches" },
    { NULL },
    { "&About TB", "", M_ABOUT, "Version and memory" },
};

#define ITEMS(a) a, sizeof(a) / sizeof(struct item)
const struct menu menus[] = {
    { "&File", ITEMS(file_items), 28 },
    { "&Edit", ITEMS(edit_items), 28 },
    { "&View", ITEMS(view_items), 29 },
    { "&Search", ITEMS(search_items), 29 },
    { "&Run", ITEMS(run_items), 28 },
    { "&Debug", ITEMS(debug_items), 27 },
    { "&Options", ITEMS(option_items), 23 },
    { "&Help", ITEMS(help_items), 32 },
};
const int menu_count = sizeof(menus) / sizeof(struct menu);

void view_title(struct view *v, char *text, int size)
{
    char name[NAME_ROOM];
    if (v == IMMEDIATE) {
        strlcpy(text, " Immediate ", size);
        return;
    }
    if (shown > 0) {
        piece_header(shown, name);
    }
    snprintf(text, size, " %s%.13s%s%s%s ", pieces_modified() ? "* " : "", program_path[0] ? path_name(program_path) : "Untitled",
             shown > 0 ? " : " : "", shown > 0 ? name : "", v->doc->readonly ? " (read-only)" : "");
}

int line_colour(struct doc *d, int line)
{
    if (is_running_line(d, line)) {
        return C_RUNNING;
    }
    if (line == d->marked) {
        return C_ERROR;
    }
    return has_breakpoint(d, line) ? C_STOP : -1;
}

const char *const *status_hints(void)
{
    static const char *const edit[] = { "F1", "Help", "F2", "SUBs", "F4", "Output", "F5", "Run", "F6", "Window", NULL };
    static const char *const stopped[] = { "F1", "Help", "F5", "Go on", "F8", "Step", "F9", "Stop", "F10", "Over", NULL };
    return paused ? stopped : edit;
}
