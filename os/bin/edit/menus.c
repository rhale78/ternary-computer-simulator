/* menus.c - what is EDIT's own in the parts that it shares with TB: the menus, and what stands in the frames and in the
   last row. The folder os/bin/tb has its own answers to the same questions. */
#include "edit.h"

const char editor_name[] = "EDIT";
const char options_file[] = "C:\\BIN\\EDIT.INI";
const char help_file[] = "C:\\HELP\\EDIT.HLP";

static const struct item file_items[] = {
    { "&New", "", M_NEW, "Starts with an empty text" },
    { "&Open...", "Ctrl+O", M_OPEN, "Loads a file from the disk" },
    { "&Save", "F2", M_SAVE, "Writes the text to the disk" },
    { "Save &As...", "", M_SAVE_AS, "Writes the text under another name" },
    { NULL },
    { "&Print to file...", "", M_PRINT, "Writes pages with headings, and line numbers if you like" },
    { NULL },
    { "E&xit", "Alt+X", M_EXIT, "Leaves EDIT and goes back to the prompt" },
};
static const struct item edit_items[] = {
    { "&Undo", "Ctrl+Z", M_UNDO, "Takes the last change back" },
    { "&Redo", "Ctrl+Shift+Z", M_REDO, "Makes a change again that was taken back" },
    { NULL },
    { "Cu&t", "Ctrl+X", M_CUT, "Moves the selected text to the clipboard" },
    { "&Copy", "Ctrl+C", M_COPY, "Copies the selected text to the clipboard" },
    { "&Paste", "Ctrl+V", M_PASTE, "Inserts the text on the clipboard" },
    { "Cl&ear", "Del", M_CLEAR, "Deletes the selected text" },
    { NULL },
    { "Select &All", "Ctrl+A", M_SELECT_ALL, "Selects the whole text" },
};
static const struct item search_items[] = {
    { "&Find...", "Ctrl+F", M_FIND, "Looks for a text" },
    { "&Repeat find", "F3", M_REPEAT, "Looks for the same text again; Shift+F3 goes backwards" },
    { "&Change...", "", M_CHANGE, "Replaces a text by another one" },
    { NULL },
    { "&Go to line...", "Ctrl+G", M_GOTO, "Goes to the line with a certain number" },
    { "Matching &bracket", "Ctrl+]", M_BRACKET, "Goes to the other bracket of a pair" },
    { NULL },
    { "&Next error", "F4", M_NEXT_ERROR, "Goes to the next line the compiler complained about" },
};
static const struct item view_items[] = {
    { "&Split", "", M_SPLIT, "Shows two windows, or one again" },
    { "Second &file...", "", M_SECOND, "Loads another file into the second window" },
    { "&Next window", "F6", M_NEXT_WINDOW, "Goes to the other window" },
    { NULL },
    { "&Output screen", "F4, Alt+F5", M_OUTPUT, "Shows what your program has printed" },
    { "O&ptions...", "", M_OPTIONS, "Tab width, auto indent, syntax colours and colour scheme" },
};
static const struct item run_items[] = {
    { "&Compile and run", "F5", M_BUILD_RUN, "Saves, translates and starts the program" },
    { "&Run", "Ctrl+F5", M_RUN, "Starts the program as it was translated last" },
    { "&Translate only", "F7", M_COMPILE, "Saves and translates the program, and lists the errors" },
    { NULL },
    { "Program &arguments...", "", M_ARGUMENTS, "What the program finds in argv" },
};
static const struct item option_items[] = {
    { "&Tab width...", "", M_TAB, "How far the Tab key goes" },
    { "&Auto indent", "", M_INDENT, "A new line begins below the one before it" },
    { "&Syntax colours", "", M_COLOURS, "Colours for C, Tercet, BASIC, assembly and batch files" },
    { "&Colour scheme...", "", M_SCHEME, "Blue, black, paper or amber" },
};
static const struct item help_items[] = {
    { "&Contents", "F1", M_HELP, "All help pages" },
    { "&Keys", "Shift+F1", M_HELP_KEYS, "What every key does" },
    { "&Word at the cursor", "Ctrl+F1", M_HELP_WORD, "Finds the word in the header files of the library" },
    { NULL },
    { "&Tern C", "", M_HELP_C, "The C language on this computer" },
    { "&Assembler", "", M_HELP_ASM, "Registers and instructions" },
    { "&System calls", "", M_HELP_CALLS, "What the kernel can do for a program" },
    { NULL },
    { "A&bout EDIT", "", M_ABOUT, "Version and memory" },
};

#define ITEMS(a) a, sizeof(a) / sizeof(struct item)
const struct menu menus[] = {
    { "&File", ITEMS(file_items), 28 },
    { "&Edit", ITEMS(edit_items), 28 },
    { "&Search", ITEMS(search_items), 29 },
    { "&View", ITEMS(view_items), 28 },
    { "&Run", ITEMS(run_items), 32 },
    { "&Options", ITEMS(option_items), 23 },
    { "&Help", ITEMS(help_items), 34 },
};
const int menu_count = sizeof(menus) / sizeof(struct menu);

void view_title(struct view *v, char *text, int size)
{
    snprintf(text, size, " %s%s%s ", doc_modified(v->doc) ? "* " : "", doc_name(v->doc), v->doc->readonly ? " (read-only)" : "");
}

/* The colour of a whole line, or -1 when there is nothing special about it. */
int line_colour(struct doc *d, int line)
{
    return line == d->marked ? C_ERROR : -1;
}

const char *const *status_hints(void)
{
    static const char *const without[] = { "F1", "Help", "F2", "Save", "F5", "Run", "F6", "Window", "F10", "Menu", NULL };
    static const char *const with[] = { "F1", "Help", "F2", "Save", "F4", "Error", "F5", "Run", "F6", "Window", "F10", "Menu", NULL };
    return problem_count ? with : without;
}
