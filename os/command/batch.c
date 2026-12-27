/* batch.c - batch files and the commands that only make sense in them.

   A batch file is read into memory as a whole, so GOTO can jump around in it. CALL runs one batch file inside
   another. Starting a batch file without CALL replaces the one that is running, as in DOS. */
#include "shell.h"
#include <expr.h>

#define BATCH_ARGS 27
#define MAX_DEPTH  9

struct batch {
    struct batch *caller;
    char *text;                            /* the file, ending with 0 */
    char *next;                            /* the next line */
    char *words;                           /* the arguments, each ending with 0 */
    char *arg[BATCH_ARGS];                 /* arg[0] is the name of the file */
    int  count;
    int  shifted;                          /* what SHIFT has moved so far */
    int  jumps;                            /* counts GOTO and the like, so that FOR notices them */
};

struct batch *batch;
static int depth;

static char *read_whole(const char *path)
{
    struct dirent entry;
    int result = dos_stat(path, &entry);
    int handle = result < 0 ? result : dos_open(path, O_READ);
    char *text;
    int size = 0;
    if (handle < 0) {
        explain(path, handle);
        return NULL;
    }
    text = malloc(entry.size + 1);
    if (text) {
        while (size < entry.size && (result = dos_read(handle, text + size, entry.size - size)) > 0) {
            size += result;
        }
        text[size] = 0;
    }
    dos_close(handle);
    return text;
}

/* Puts a file and its arguments into a batch structure, new or used. */
static int load_batch(struct batch *b, const char *path, char *tail)
{
    char *text = read_whole(path);
    char *words = malloc(strlen(path) + strlen(tail) + 4);
    char *to = words;
    if (text == NULL || words == NULL) {
        free(text);
        free(words);
        return 0;
    }
    b->arg[0] = to;
    strcpy(to, path);
    to += strlen(to) + 1;
    b->count = 1;
    tail = skip_blanks(tail);
    while (*tail && b->count < BATCH_ARGS) {
        b->arg[b->count++] = to;
        tail = next_word(tail, to, strlen(tail) + 1);
        to += strlen(to) + 1;
    }
    /* Freed last: tail may point into the old ones. */
    free(b->text);
    free(b->words);
    b->text = text;
    b->next = text;
    b->words = words;
    b->shifted = 0;
    b->jumps++;
    return 1;
}

/* Copies the next line and moves on. Returns 0 at the end of the file. */
static int batch_line(struct batch *b, char *line, int size)
{
    char *p = b->next;
    if (*p == 0) {
        return 0;
    }
    while (*p && *p != '\n') {
        if (size > 1 && *p != '\r') {
            *line++ = *p;
            size--;
        }
        p++;
    }
    *line = 0;
    b->next = *p ? p + 1 : p;
    return 1;
}

/* Ends the batch file that is running. */
static void end_batch(void)
{
    batch->next += strlen(batch->next);
    batch->jumps++;
}

/* --- blocks: IF ... (  then lines, then  ) ELSE (  or  )  ---
   A true condition needs no special care: the lines of the block simply run, until a line that starts with a )
   shows that an ELSE part has to be left out. After a false one the lines up to that ) are left out. */

static int ends_with_open(const char *text)
{
    int length = strlen(text);
    while (length > 0 && isspace(text[length - 1])) {
        length--;
    }
    return length > 0 && text[length - 1] == '(';
}

static int opens_block(const char *line)
{
    line = skip_blanks(line + (*line == '@'));
    return (*line == ')' || strnicmp(line, "IF", 2) == 0 && !isalnum(line[2])) && ends_with_open(line);
}

/* Leaves out lines up to the ) of the block we are in. What follows that ) is copied to `rest`. */
static int skip_block(char *rest)
{
    int level = 1;
    while (batch_line(batch, rest, LINE_SIZE)) {
        char *start = skip_blanks(rest);
        level -= *start == ')';
        if (level == 0) {
            start = skip_blanks(start + 1);
            memmove(rest, start, strlen(start) + 1);
            return 1;
        }
        level += opens_block(start);
    }
    complain("A ) is missing: the block of an IF does not end");
    return 0;
}

static int is_else(const char *text)
{
    return strnicmp(text, "ELSE", 4) == 0 && !isalnum(text[4]);
}

/* A line that starts with ) : the block has run, so everything that hangs on it with ELSE is left out. */
static void end_block(const char *behind)
{
    char *rest = malloc(LINE_SIZE);
    if (rest) {
        strlcpy(rest, skip_blanks(behind), LINE_SIZE);
        while (is_else(rest) && ends_with_open(rest) && skip_block(rest)) {
        }
        free(rest);
    }
}

/* The condition of an IF with a block was false. */
static void run_else(void)
{
    char *raw = malloc(2 * LINE_SIZE);
    char *line = raw + LINE_SIZE;
    if (raw && skip_block(raw) && is_else(raw)) {
        char *behind;
        char *start;
        expand(raw + 4, line, LINE_SIZE);
        start = skip_blanks(line);
        if (*start != '(') {
            run_line(start);
        } else if (*skip_blanks(start + 1)) {           /* else the lines that follow are the ELSE part */
            start = inside_parentheses(start, &behind);
            if (start) {
                run_line(start);
            }
        }
    }
    free(raw);
}

static void run_lines(struct batch *b)
{
    char *raw = malloc(2 * LINE_SIZE);
    char *line = raw + LINE_SIZE;
    while (raw && !leaving && batch_line(b, raw, LINE_SIZE)) {
        char *start = skip_blanks(raw);
        if (interrupted()) {
            stop_batches();
            if (broken) {
                continue;
            }
        }
        if (*start == 0 || *start == ':') {
            continue;
        }
        if (*start == ')') {
            end_block(start + 1);
            continue;
        }
        expand(start, line, LINE_SIZE);
        if (echo_on && *line != '@') {
            show_prompt();
            puts(line);
        }
        run_line(line);
    }
    free(raw);
}

void run_batch(const char *path, char *tail, int called)
{
    struct batch *b;
    int echo_before = echo_on;
    if (batch && !called) {
        load_batch(batch, path, tail);     /* takes the place of the running one */
        return;
    }
    if (depth == MAX_DEPTH) {
        complain("Batch files call each other more than %d deep", MAX_DEPTH);
        return;
    }
    b = calloc(1, sizeof(struct batch));
    if (b && load_batch(b, path, tail)) {
        b->caller = batch;
        batch = b;
        depth++;
        run_lines(b);
        depth--;
        batch = b->caller;
        free(b->text);
        free(b->words);
        if (batch == NULL) {
            echo_on = echo_before;
        }
    }
    free(b);
}

/* After Ctrl+C: asks whether the batch files should end too. With "no" everything goes on, FOR loops as well. */
void stop_batches(void)
{
    struct batch *b;
    if (batch && !ask_keyboard("Stop the batch file as well")) {
        broken = 0;
        return;
    }
    broken = 2;
    for (b = batch; b; b = b->caller) {
        b->next += strlen(b->next);
    }
}

/* --- %variables% --- */

static char *batch_arg(int number)
{
    number += number ? batch->shifted : 0;
    return number < batch->count ? batch->arg[number] : "";
}

/* All arguments from %1 on, for %*. */
static void put_all_args(char *to, int size)
{
    char *quote;
    *to = 0;
    for (int i = 1; i + batch->shifted < batch->count; i++) {
        if (i > 1) {
            strlcat(to, " ", size);
        }
        /* Quotes go back around a word that needs them, so CALL OTHER %* hands on the same words. */
        quote = *batch_arg(i) == 0 || strpbrk(batch_arg(i), " <>|&") ? "\"" : "";
        snprintf(to + strlen(to), size - strlen(to), "%s%s%s", quote, batch_arg(i), quote);
    }
}

/* Finds what a % at `from` stands for. Returns how many characters it uses, 0 when it is only a percent sign. */
static int percent(const char *from, char *value, int size)
{
    char name[34];
    int length = 0;
    char *found;
    *value = 0;
    if (batch && from[1] == '%') {
        strlcpy(value, "%", size);
        return 2;
    }
    if (batch && isdigit(from[1])) {
        strlcpy(value, batch_arg(from[1] - '0'), size);
        return 2;
    }
    if (batch && from[1] == '*') {
        put_all_args(value, size);
        return 2;
    }
    while (length < 33 && from[length + 1] && from[length + 1] != '%' && !isspace(from[length + 1])) {
        name[length] = from[length + 1];
        length++;
    }
    name[length] = 0;
    if (length == 0 || from[length + 1] != '%') {
        return 0;
    }
    if (stricmp(name, "ERRORLEVEL") == 0) {
        snprintf(value, size, "%d", last_code);
        return length + 2;
    }
    found = getenv(name);
    if (found == NULL && batch == NULL) {
        return 0;                          /* at the prompt an unknown name stays visible */
    }
    strlcpy(value, found ? found : "", size);
    return length + 2;
}

void expand(const char *from, char *to, int size)
{
    while (*from && size > 1) {
        int used = *from == '%' ? percent(from, to, size) : 0;
        if (used) {
            int length = strlen(to);
            from += used;
            to += length;
            size -= length;
        } else {
            *to++ = *from++;
            size--;
        }
    }
    *to = 0;
}

/* --- GOTO, CALL, SHIFT, EXIT --- */

void do_goto(char *tail)
{
    char label[33];
    char found[33];
    char *p;
    if (batch == NULL) {
        complain("GOTO works only in a batch file");
        return;
    }
    next_word(tail, label, sizeof(label));
    p = label[0] == ':' ? label + 1 : label;
    if (*p == 0) {
        complain("GOTO needs a label. Try HELP GOTO");
        return;
    }
    if (stricmp(p, "EOF") == 0) {
        end_batch();
        return;
    }
    batch->jumps++;
    batch->next = batch->text;
    while (*batch->next) {
        char *line = skip_blanks(batch->next);
        char *end = strchr(batch->next, '\n');
        batch->next = end ? end + 1 : batch->next + strlen(batch->next);
        if (*line == ':') {
            next_word(line + 1, found, sizeof(found));
            if (stricmp(found, p) == 0) {
                return;
            }
        }
    }
    complain("Label not found: %s", p);
}

void do_call(char *tail)
{
    char name[PATH_MAX];
    char found[PATH_MAX];
    char *rest = next_word(tail, name, PATH_MAX);
    if (name[0] == 0 || name[0] == ':') {
        complain("CALL runs another batch file; it cannot call a label. Try HELP CALL");
        return;
    }
    if (path_program(name, found) && stricmp(path_extension(found), ".BAT") == 0) {
        run_batch(found, rest, 1);
    } else {
        run_line(tail);                    /* CALL in front of anything else changes nothing */
    }
}

void do_shift(char *tail)
{
    if (batch && batch->shifted < batch->count) {
        batch->shifted++;
    }
}

void do_exit(char *tail)
{
    struct args a;
    split_args(&a, tail);
    if (a.count) {
        last_code = atoi(a.item[0]);
    } else if (!has_switch(&a, 'B')) {
        last_code = 0;
    }
    if (has_switch(&a, 'B') && batch) {
        end_batch();
    } else {
        leaving = 1;
    }
}

/* --- IF --- */

/* Takes one side of a == comparison. */
static char *side(char *s, char *word, int size)
{
    int quoted = 0;
    s = skip_blanks(s);
    while (*s && (quoted || !isspace(*s) && !(*s == '=' && s[1] == '='))) {
        if (*s == '"') {
            quoted = !quoted;
        }
        if (size > 1) {
            *word++ = *s;
            size--;
        }
        s++;
    }
    *word = 0;
    return skip_blanks(s);
}

/* `text` starts with a ( . Finds the ) that belongs to it, puts an end there and returns the inside.
   A batch file with a ) missing ends: running half of an IF could do anything. */
char *inside_parentheses(char *text, char **behind)
{
    int level = 0;
    int quoted = 0;
    for (char *p = text; *p; p++) {
        if (*p == '"') {
            quoted = !quoted;
        } else if (!quoted) {
            level += (*p == '(') - (*p == ')');
            if (level == 0) {
                *p = 0;
                *behind = skip_blanks(p + 1);
                return text + 1;
            }
        }
    }
    complain("A ) is missing");
    if (batch) {
        end_batch();
    }
    return NULL;
}

/* The command after a condition: "command", "(command) ELSE (command)", or a ( with the block on the next lines.
   Returns the part to run now, or NULL. */
static char *choose_part(char *rest, int truth)
{
    char *first;
    char *behind;
    if (*rest != '(') {
        return truth ? rest : NULL;
    }
    if (batch && *skip_blanks(rest + 1) == 0) {
        if (!truth) {
            run_else();
        }
        return NULL;
    }
    first = inside_parentheses(rest, &behind);
    if (first == NULL || truth) {
        return first;
    }
    if (!is_else(behind)) {
        return NULL;
    }
    behind = skip_blanks(behind + 4);
    return *behind == '(' ? inside_parentheses(behind, &first) : behind;
}

/* IF [NOT] ERRORLEVEL n | EXIST name | a==b   command */
void do_if(char *tail)
{
    char word[PATH_MAX];
    char other[PATH_MAX];
    int wanted = 1;
    int ignore_case = 0;
    int truth;
    char *rest = next_word(tail, word, sizeof(word));
    while (stricmp(word, "NOT") == 0 || stricmp(word, "/I") == 0) {
        if (word[0] == '/') {
            ignore_case = 1;
        } else {
            wanted = !wanted;
        }
        tail = rest;
        rest = next_word(tail, word, sizeof(word));
    }
    if (stricmp(word, "ERRORLEVEL") == 0) {
        rest = next_word(rest, other, sizeof(other));
        truth = last_code >= atoi(other);
    } else if (stricmp(word, "EXIST") == 0) {
        struct find *f = malloc(sizeof(struct find));
        rest = next_word(rest, other, sizeof(other));
        truth = path_haswild(other) ? f && find_first(f, other) > 0 : path_isdir(other) || path_exists(other);
        free(f);
    } else {
        rest = side(tail, word, sizeof(word));
        if (rest[0] != '=' || rest[1] != '=') {
            complain("IF needs ERRORLEVEL number, EXIST name or a==b. Try HELP IF");
            return;
        }
        rest = side(rest + 2, other, sizeof(other));
        truth = ignore_case ? stricmp(word, other) == 0 : strcmp(word, other) == 0;
    }
    if (*rest == 0) {
        complain("IF needs a command after the condition");
    } else {
        rest = choose_part(rest, truth == wanted);
        if (rest) {
            run_line(rest);
        }
    }
}

/* --- FOR --- */

/* Runs the command once, with every %letter replaced by the value. Returns 0 when the loop is over: after
   Ctrl+C, EXIT, or a GOTO out of it. */
static int for_each(const char *command, int letter, const char *value)
{
    char *line = malloc(LINE_SIZE);
    char *to = line;
    int room = LINE_SIZE;
    struct batch *b = batch;
    int jumps = b ? b->jumps : 0;
    if (line == NULL) {
        return 0;
    }
    while (*command && room > 1) {
        if (*command == '%' && toupper(command[1]) == toupper(letter)) {
            strlcpy(to, value, room);
            room -= strlen(to);
            to += strlen(to);
            command += 2;
        } else {
            *to++ = *command++;
            room--;
        }
    }
    *to = 0;
    if (batch && echo_on && *skip_blanks(line) != '@') {
        show_prompt();
        puts(line);
    }
    run_line(line);
    free(line);
    if (!broken && interrupted()) {
        stop_batches();
    }
    return !leaving && !broken && (b == NULL || b->jumps == jumps);
}

/* All names that match, collected before anything happens to them: FOR, COPY, DEL and REN change the folder they
   are walking through. NULL without memory; *error gets what went wrong while reading the folder, or 0. */
char *list_names(const char *pattern, int folders, int *error)
{
    struct find *f = malloc(sizeof(struct find));
    int size = 243;
    int used = 0;
    char *list = malloc(size);
    int ok;
    *error = f && list ? 0 : E_NOMEM;
    for (ok = f && list ? find_first(f, pattern) : 0; ok > 0; ok = find_next(f)) {
        int length = strlen(f->path) + 1;
        if (!folders && __trit(f->entry.attr, 0) == 1) {
            continue;
        }
        if (used + length + 1 > size) {
            char *larger = realloc(list, size * 3);
            if (larger == NULL) {
                ok = E_NOMEM;
                break;
            }
            list = larger;
            size *= 3;
        }
        strcpy(list + used, f->path);
        used += length;
    }
    if (list) {
        list[used] = 0;                    /* an empty string ends the list */
    }
    if (ok < 0) {
        *error = ok;
    }
    free(f);
    return list;
}

/* FOR /L: the set is (start,step,end). */
static void count_loop(char *set, int letter, char *command)
{
    int value[3];
    char text[12];
    for (int i = 0; i < 3; i++) {
        value[i] = strtol(set, &set, 0);
        while (*set == ',' || isspace(*set)) {
            set++;
        }
    }
    if (value[1] == 0) {
        complain("The step of FOR /L must not be 0");
        return;
    }
    while ((value[1] > 0 ? value[0] <= value[2] : value[0] >= value[2]) &&
           for_each(command, letter, itoa(value[0], text, 10))) {
        value[0] += value[1];
    }
}

/* The set is a list with blanks, commas or semicolons, as in DOS; none of them can be part of a name. */
static void commas_to_blanks(char *set)
{
    int quoted = 0;
    for (; *set; set++) {
        if (*set == '"') {
            quoted = !quoted;
        } else if (!quoted && (*set == ',' || *set == ';')) {
            *set = ' ';
        }
    }
}

/* FOR %x IN (set) DO command */
void do_for(char *tail)
{
    char word[PATH_MAX];
    char *set;
    char *command;
    char *behind;
    int letter;
    int counting = 0;
    int going = 1;
    char *rest = next_word(tail, word, sizeof(word));
    if (stricmp(word, "/L") == 0) {
        counting = 1;
        rest = next_word(rest, word, sizeof(word));
    }
    letter = word[1];
    set = NULL;
    if (word[0] == '%' && isalpha(letter) && strnicmp(rest, "IN", 2) == 0) {
        set = skip_blanks(rest + 2);
    }
    command = set && *set == '(' ? strchr(set, ')') : NULL;
    if (command) {
        *command = 0;
        command = skip_blanks(command + 1);
    }
    if (command == NULL || word[2] || strnicmp(command, "DO", 2) != 0) {
        complain("FOR looks like this:  FOR %%X IN (*.C *.H) DO TYPE %%X      Try HELP FOR");
        return;
    }
    command = skip_blanks(command + 2);
    set++;
    if (*command == '(') {
        if (*skip_blanks(command + 1) == 0) {
            complain("The command of FOR must stand on one line. CALL can run several from another batch file");
            if (batch) {
                end_batch();
            }
            return;
        }
        command = inside_parentheses(command, &behind);
        if (command == NULL) {
            return;
        }
    }
    if (counting) {
        count_loop(set, letter, command);
        return;
    }
    commas_to_blanks(set);
    set = skip_blanks(set);
    while (*set && going) {
        set = next_word(set, word, sizeof(word));
        if (path_haswild(word)) {
            int error;
            char *list = list_names(word, 0, &error);           /* no folders, as in DOS */
            for (char *p = list; p && *p && going; p += strlen(p) + 1) {
                going = for_each(command, letter, p);
            }
            free(list);
        } else {
            going = for_each(command, letter, word);
        }
    }
}
