/* engine.c - runs the interpreter for the editor: whole programs, single statements, lines from the immediate window. */
#include "../basic/basic.h"
#include "engine.h"

int engine_row;
int engine_column;

static int go_how;
static int go_row;
static int go_frames;
static const char *go_stops;
static int standing;                   /* at the statement that is next: do not stop there again at once */

const char *engine_message(void)
{
    return last_message();
}

int engine_graphics(void)
{
    return graphics;
}

static void set_place(int line, int at)
{
    engine_row = line >= 0 && line < line_count ? lines[line].row : 0;
    engine_column = at;
}

static void place_of_statement(void)
{
    if (statement_now) {
        set_place(*statement_now / WHERE_COLUMNS, *statement_now % WHERE_COLUMNS);
    } else {
        set_place(-1, 0);
    }
}

/* --- the program --- */

void engine_begin(void)
{
    engine_close();
    program_begin();
    palette_back();
}

static char *new_text;

static void add_line(void)
{
    static int row;
    row = line_count ? row + 1 : 1;
    program_add(new_text, row);
}

int engine_line(char *text)
{
    new_text = text;
    if (attempt(add_line)) {
        engine_row = line_count ? lines[line_count - 1].row + 1 : 1;
        engine_column = 0;
        return 0;
    }
    return 1;
}

static void translate(void)
{
    trace_on = 0;
    tracing = 0;
    for (int i = 0; i < line_count && !tracing; i++) {
        tracing = stristr(lines[i].text, "TRON") != NULL;
    }
    compile_line = 0;
    program_end_of_text(0);
    compile_program();
}

int engine_translate(void)
{
    int how;
    int at = 0;
    stepping = 1;
    how = attempt(translate);
    stepping = 0;
    if (how == 0) {
        return 1;
    }
    if (how == STOPPED) {
        set_message("Stopped");
    }
    if (compile_line >= 0 && compile_line < line_count) {
        char *text = lines[compile_line].text;
        at = strspn(text, " \t");
        if (token.start >= text && token.start <= text + strlen(text)) {
            at = token.start - text - (token.kind == T_STRING);
        }
    }
    set_place(compile_line, at);
    return 0;
}

void engine_close(void)
{
    music_stop();
    files_close();
    free_values();
    value_taken = NULL;
    names_clear();
    machine_reset();
    statement_now = NULL;
    compiled = 0;
    channel = 0;
    keys_forget();
}

void engine_picture_back(void)
{
    view_clip();
}

void engine_colours(int own)
{
    if (own) {
        palette_show();
    } else {
        palette_hide();
    }
}

void engine_command_word(const char *word)
{
    if (command_words[0]) {
        strlcat(command_words, " ", sizeof(command_words));
    }
    strlcat(command_words, word, sizeof(command_words));
}

const char *engine_chain_name(void)
{
    return chain_name;
}

static void chain_place(void)
{
    int line;
    commons_give();
    line = chain_start();
    if (line >= 0) {
        machine.pc = &code[lines[line].code];
    }
}

/* The program behind a CHAIN did not come: the files that waited for it are closed. */
void engine_chain_lost(void)
{
    files_stay = 0;
    files_close();
}

int engine_start_common(void)
{
    files_stay = 0;
    if (attempt(chain_place)) {
        set_place(-1, 0);
        return 0;
    }
    return 1;
}

void engine_no_graphics(void)
{
    graphics = 0;
}

void engine_screen(void)
{
    at_prompt = 1;                     /* what is typed while a program runs waits for its INPUT */
    screen_begin();
}

/* --- running --- */

/* The first statement of a line is the one behind a label. A breakpoint stops there and not at the others. */
static int is_first(int line, int at)
{
    char *text = lines[line].text;
    int first = strspn(text, " \t");
    int end = first;
    while (isalnum(text[end]) || text[end] == '_') {
        end++;
    }
    if (at > end && text[end] == ':') {
        first = end + 1 + strspn(text + end + 1, " \t:");
    }
    return at <= first;
}

static int look(int where)
{
    int line = where / WHERE_COLUMNS;
    int row = lines[line].row;
    if (standing) {
        standing = 0;
        return 0;
    }
    if (go_how == GO_STEP || go_how == GO_OVER && machine.frames <= go_frames || go_how == GO_TO && row == go_row) {
        return 1;
    }
    return go_stops && go_stops[row] && is_first(line, where % WHERE_COLUMNS);
}

void engine_start(void)
{
    random_seed(1);
    machine.pc = &code[1];
    can_continue = 1;
    standing = 0;
}

int engine_can_go(void)
{
    return can_continue && compiled;
}

static void close_files(void)
{
    if (files_close() < 0) {
        fail("The file could not be written to its end. Is the disk full?");
    }
}

int engine_go(int how, int row, const char *stops)
{
    int result;
    go_how = how;
    go_row = row;
    go_stops = stops;
    go_frames = machine.frames;
    at_statement = look;
    watching = how != GO || stops != NULL;
    result = attempt(run);
    watching = 0;
    standing = 0;
    if (result != PAUSED) {
        music_quiet();
    }
    if (result != 1 && attempt(out_flush)) {
        result = 1;
    }
    place_of_statement();
    if (result == CHAINING && attempt(commons_keep)) {
        result = 1;
    }
    if (result == PAUSED) {
        standing = 1;
        return R_PAUSED;
    }
    if (result == STOPPED) {
        return R_STOPPED;
    }
    if (result == 1) {
        /* The variables stay, and the statement can be tried again when one of them has been set right. */
        channel = 0;
        machine_settle();
        if (statement_now) {
            machine.pc = statement_now - 1;
        }
        standing = 1;
        return R_ERROR;
    }
    can_continue = 0;
    machine_reset();
    keys_forget();
    statement_now = NULL;
    files_stay = result == CHAINING;   /* the open files change hands */
    if (attempt(close_files)) {
        set_place(-1, 0);
        return R_ERROR;
    }
    attempt(screen_colours);
    return result == LEAVING ? R_LEFT : result == CHAINING ? R_CHAIN : R_ENDED;
}

int engine_next(int row)
{
    int line = 0;
    int *to;
    while (line < line_count && lines[line].row != row) {
        line++;
    }
    if (line == line_count || routine_at(line) != running_routine(0)) {
        set_message("The next statement must be in the same SUB or FUNCTION.");
        return 0;
    }
    to = &code[lines[line].code];
    if (*to != O_HERE || to[1] / WHERE_COLUMNS != line) {
        set_message("No statement begins in this line.");
        return 0;
    }
    machine_settle();
    machine.pc = to;
    statement_now = to + 1;
    standing = 1;
    place_of_statement();
    return 1;
}

/* --- the immediate window and watches --- */

static char *direct_text;
static void (*use_screen)(void);
static int hidden_graphics;            /* the program shows a picture, but not at the moment */

static void run_direct(void)
{
    direct_routine = compiled && can_continue ? running_routine(0) : 0;
    if (!can_continue) {
        machine_reset();
    }
    machine.pc = &code[compile_direct(direct_text)];
    run();
}

static void to_screen(void)
{
    screen_wanted = NULL;
    out_catch = NULL;
    column = 0;
    graphics = hidden_graphics;
    use_screen();
}

int engine_immediate(char *line, void (*print)(const char *, int), void (*screen)(void))
{
    struct machine before;
    int *statement_before = statement_now;
    int could = can_continue;
    int column_before = column;
    int cells = cells_mark();
    int known = name_count;
    int result;
    int still_catching;
    before = machine;
    hidden_graphics = graphics;
    graphics = 0;
    column = 0;
    direct_text = line;
    use_screen = screen;
    out_catch = print;
    screen_wanted = to_screen;
    result = attempt(run_direct);
    if (result != 1 && attempt(out_flush)) {
        result = 1;
    }
    still_catching = out_catch != NULL;
    out_catch = NULL;
    screen_wanted = NULL;
    channel = 0;
    if (still_catching) {
        if (column) {
            print("\n", 1);
        }
        column = column_before;
        graphics = hidden_graphics;
    }
    if (name_count == known && cells_mark() > cells) {
        release_cells(cells);
    }
    statement_now = statement_before;
    machine = before;
    can_continue = could;
    if (result != 1 && result != STOPPED && line_of(now) >= 0) {
        can_continue = 0;              /* END in the program itself, after a GOTO or in a SUB */
        machine_reset();
    }
    if (result == CHAINING) {
        set_message("CHAIN works only in a program.");
        return R_ERROR;
    }
    return result == 1 ? R_ERROR : result == STOPPED ? R_STOPPED : result == LEAVING ? R_LEFT : R_ENDED;
}

static void no_output(const char *text, int length)
{
}

static void run_watch(void)
{
    direct_routine = running_routine(0);
    names_closed = 1;
    machine.pc = &code[compile_value(direct_text)];
    run();
}

int engine_watch(char *expression, char *value, int size)
{
    struct machine before;
    int *statement_before = statement_now;
    int cells = cells_mark();
    int known = name_count;
    int graphics_before = graphics;
    int column_before = column;
    int result;
    before = machine;
    direct_text = expression;
    graphics = 0;
    out_catch = no_output;
    result = attempt(run_watch);
    out_catch = NULL;
    names_closed = 0;
    graphics = graphics_before;
    column = column_before;
    machine = before;
    statement_now = statement_before;
    channel = 0;
    if (name_count == known) {
        release_cells(cells);
    }
    if (result != ENDED) {
        strlcpy(value, result == 1 ? last_message() : "stopped", size);
        return 0;
    }
    strlcpy(value, text_at(value_taken) + (text_length(value_taken) && text_at(value_taken)[0] == ' '), size);
    text_drop(value_taken);
    value_taken = NULL;
    return 1;
}

const char *engine_routine(int depth)
{
    return depth > machine.frames ? NULL : depth == machine.frames ? "" : routines[running_routine(depth)].name;
}

int engine_call_row(int depth)
{
    int line = calling_line(depth);
    return line < 0 ? 0 : lines[line].row;
}

/* --- one line --- */

void engine_check_begin(void)
{
    engine_close();
    routine_count = 1;
    compile_line = 0;
}

static void read_header(void)
{
    token_begin(direct_text);
    routine_line(-1);
}

int engine_check_routine(char *header)
{
    int before = routine_count;
    int how;
    names_clear();
    default_types_clear();
    current_routine = 0;
    direct_text = header;
    checking = 1;
    how = attempt(read_header);
    checking = 0;
    return how == 0 && routine_count > before ? before : 0;
}

static int check_routine;

static void check_line(void)
{
    compile_check(direct_text, check_routine);
}

int engine_check(char *line, int routine)
{
    int how;
    direct_text = line;
    check_routine = routine;
    checking = 1;
    how = attempt(check_line);
    checking = 0;
    current_routine = 0;
    engine_row = 0;
    engine_column = token.start >= line && token.start <= line + strlen(line) ? token.start - line : 0;
    return how != 1;
}
