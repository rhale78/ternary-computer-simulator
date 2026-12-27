/* program.c - the lines of the program as text: typing them in, LIST, LOAD, SAVE, DELETE and RENUM.

   A file may have line numbers or not. At the prompt lines need numbers, so LOAD lends 10, 20, 30 ... to a file without
   any; SAVE leaves them out again unless a GOTO refers to one. */
#include "basic.h"

#define LINE_SIZE 243

struct line *lines;
int line_count;
int plain;
int changed;
char program_name[PATH_MAX];

static int room;
static int in_order = 1;               /* the numbers go up from line to line */

static void forget_code(void)
{
    changed = 1;
    compiled = 0;
    can_continue = 0;
}

void program_clear(void)
{
    while (line_count) {
        free(lines[--line_count].text);
    }
    plain = 0;
    in_order = 1;
    forget_code();
    changed = 0;
    program_name[0] = 0;
}

int program_find(int number)
{
    if (in_order) {                    /* halve the part where it can be, again and again */
        int low = 0;
        int high = line_count - 1;
        while (low < high) {
            int middle = (low + high) / 2;
            if (lines[middle].number < number) {
                low = middle + 1;
            } else {
                high = middle;
            }
        }
        return low < line_count && lines[low].number == number && number ? low : -1;
    }
    for (int i = 0; i < line_count; i++) {
        if (lines[i].number == number && number) {
            return i;
        }
    }
    return -1;
}

static char *copy_of(const char *text)
{
    char *copy = strdup(text);
    if (copy == NULL) {
        fail("There is not enough memory for this program");
    }
    return copy;
}

static void insert(int at, int number, const char *text)
{
    char *copy = copy_of(text);
    if (line_count == room) {
        struct line *more = realloc(lines, (room + 243) * sizeof(struct line));
        if (more == NULL) {
            free(copy);
            fail("There is not enough memory for this program");
        }
        lines = more;
        room += 243;
    }
    memmove(&lines[at + 1], &lines[at], (line_count - at) * sizeof(struct line));
    lines[at].number = number;
    lines[at].text = copy;
    lines[at].code = 0;
    lines[at].data = 0;
    lines[at].row = 0;
    line_count++;
}

static void remove_line(int at)
{
    free(lines[at].text);
    line_count--;
    memmove(&lines[at], &lines[at + 1], (line_count - at) * sizeof(struct line));
}

/* A line in its right place; one with the same number is replaced. */
static void put(int number, const char *text)
{
    int at = line_count;
    while (at > 0 && lines[at - 1].number >= number) {
        at--;
    }
    if (at < line_count && lines[at].number == number) {
        char *copy = copy_of(text);
        free(lines[at].text);
        lines[at].text = copy;
    } else {
        insert(at, number, text);
    }
}

/* A line number at the start of a line, or an error */
int line_number(char **p)
{
    int digits = strspn(*p, "0123456789");
    int number = digits > 7 ? 0 : strtol(*p, p, 10);
    if (number == 0) {
        fail("Line numbers go from 1 to 9999999");
    }
    *p += **p == ' ';
    return number;
}

static int is_blank(const char *text)
{
    return text[strspn(text, " \t")] == 0;
}

void program_enter(int number, const char *text)
{
    if (is_blank(text)) {
        int at = program_find(number);
        if (at < 0) {
            failf("There is no line %d", number);
        }
        remove_line(at);
    } else {
        put(number, text);
    }
    forget_code();
}

/* --- files --- */

static void full_name(char *path, const char *name)
{
    strlcpy(path, name, PATH_MAX - 5);
    if (*path_extension(path) == 0) {
        strcat(path, ".BAS");
    }
}

static int numbered;                   /* lines with a number so far */

/* Lends numbers to lines that have none. Between given ones they go up by one. */
static void lend_numbers(void)
{
    int last = 0;
    if (numbered == 0) {
        for (int i = 0; i < line_count; i++) {
            lines[i].number = 10 * (i + 1);
        }
        plain = 1;
        return;
    }
    for (int i = 0; i < line_count; i++) {
        if (lines[i].number == 0) {
            lines[i].number = last + 1;
        } else if (lines[i].number <= last) {
            failf("I cannot number the lines of this file: there is no room before line %d", lines[i].number);
        }
        last = lines[i].number;
    }
}

void program_begin(void)
{
    program_clear();
    numbered = 0;
}

/* A line of a file, with or without a number in front */
void program_add(char *text, int row)
{
    char *p = text;
    int number = 0;
    int length = strlen(text);
    while (length && (text[length - 1] == '\n' || text[length - 1] == '\r' || text[length - 1] == ' ')) {
        text[--length] = 0;
    }
    p += strspn(p, " \t");
    if (isdigit(*p)) {
        number = line_number(&p);
        numbered++;
    } else {
        p = text;
    }
    if (strlen(p) >= LINE_SIZE) {
        failf("Line %d of this file is too long (242 characters are the limit)", row);
    }
    insert(line_count, number, p);
    lines[line_count - 1].row = row;
}

static FILE *source_file;              /* stays open when read_lines() ends with an error */

static int number_all;                 /* give a number to every line */

static void read_program(void)
{
    char text[LINE_SIZE + 12];         /* a line, its number, and the line end */
    int row = 0;
    while (fgets(text, sizeof(text), source_file)) {
        int length = strlen(text);
        row++;
        poll();
        if (length == sizeof(text) - 1 && text[length - 1] != '\n') {
            failf("Line %d of this file is too long (242 characters are the limit)", row);
        }
        program_add(text, row);
    }
    program_end_of_text(number_all);
}

void program_end_of_text(int number_them)
{
    if (numbered == line_count) {      /* a program of the old kind: the numbers decide the order */
        for (int i = 1; i < line_count; i++) {
            struct line moved;
            int at = i;
            moved = lines[i];
            while (at > 0 && lines[at - 1].number > moved.number) {
                lines[at] = lines[at - 1];
                at--;
            }
            lines[at] = moved;
        }
        for (int i = line_count - 1; i > 0; i--) {
            if (lines[i].number == lines[i - 1].number) {
                remove_line(i - 1);    /* the later one counts */
            }
        }
    } else if (number_them) {
        lend_numbers();
    } else {
        in_order = 0;
    }
}

/* Half a program is worse than none: after an error nothing is kept. */
void program_load(const char *name, int number_them)
{
    char path[PATH_MAX];
    int bad;
    full_name(path, name);
    source_file = fopen(path, "r");
    if (source_file == NULL) {
        failf("I cannot open %.80s: %s", path, strerror(errno));
    }
    program_begin();
    number_all = number_them;
    bad = attempt(read_program);
    fclose(source_file);
    if (bad) {
        program_clear();
        leave(bad);
    }
    strcpy(program_name, path);
    changed = 0;
}

/* Does this number in the line stand for a line, as in GOTO 100? Keeps track from token to token. */
static int is_reference(int *expected)
{
    if (token.kind == T_KEY) {
        *expected = token.key == K_GOTO || token.key == K_GOSUB || token.key == K_THEN || token.key == K_ELSE
                 || token.key == K_RESTORE || token.key == K_RESUME;
        return 0;
    }
    if (token.kind == T_WHOLE && *expected && token.whole) {       /* RESUME 0 and ON ERROR GOTO 0 mean no line */
        return 1;
    }
    if (!is_sign(',')) {               /* ON x GOTO 10, 20 */
        *expected = 0;
    }
    return 0;
}

static int found;

static void look_for_references(void)
{
    for (int i = 0; i < line_count; i++) {
        int expected = 0;
        for (token_begin(lines[i].text); token.kind != T_END && !is_key(K_DATA); next()) {
            if (is_reference(&expected)) {
                found = 1;
                return;
            }
        }
    }
}

/* A program with a mistake in a number can be saved, too: to be on the safe side with its line numbers. */
static int has_references(void)
{
    found = 0;
    return attempt(look_for_references) != 0 || found;
}

void program_save(const char *name)
{
    char path[PATH_MAX];
    int numbers = !plain || has_references();
    int bad;
    FILE *f;
    if (*name == 0) {
        fail("The program needs a name: SAVE \"NAME\"");
    }
    full_name(path, name);
    f = fopen(path, "w");
    if (f == NULL) {
        failf("I cannot write %.80s: %s", path, strerror(errno));
    }
    for (int i = 0; i < line_count; i++) {
        if (numbers) {
            fprintf(f, "%d %s\n", lines[i].number, lines[i].text);
        } else {
            fprintf(f, "%s\n", lines[i].text);
        }
    }
    bad = ferror(f);
    if (fclose(f) != 0 || bad) {
        fail("The program could not be written to its end. Is the disk full?");
    }
    strcpy(program_name, path);
    changed = 0;
}

/* --- LIST, DELETE, RENUM --- */

void program_list(int from, int to)
{
    for (int i = 0; i < line_count; i++) {
        if (lines[i].number >= from && lines[i].number <= to) {
            char number[14];
            whole_text(lines[i].number, number);
            outs(number);
            outs(" ");
            outs(lines[i].text);
            outs("\n");
            poll();
        }
    }
}

void program_delete(int from, int to)
{
    int count = line_count;
    for (int i = line_count - 1; i >= 0; i--) {
        if (lines[i].number >= from && lines[i].number <= to) {
            remove_line(i);
        }
    }
    if (count == line_count) {
        fail("There are no such lines");
    }
    forget_code();
}

/* Writes the line anew with the new numbers behind GOTO and the others. */
static char *renumbered(int index, int first, int step)
{
    char text[2 * LINE_SIZE + 40];     /* what was copied so far, up to the limit, and the rest of the line */
    int length = 0;
    int expected = 0;
    char *copied = lines[index].text;
    text[0] = 0;
    for (token_begin(copied); token.kind != T_END && !is_key(K_DATA); next()) {
        if (is_reference(&expected)) {
            int target = program_find(token.whole);
            if (target < 0) {
                failf("Line %d refers to line %d, which is not there", lines[index].number, token.whole);
            }
            memcpy(text + length, copied, token.start - copied);
            length += token.start - copied;
            whole_text(first + target * step, text + length);
            length += strlen(text + length);
            copied = source;
            if (length > LINE_SIZE) {
                failf("Line %d would become too long", lines[index].number);
            }
        }
    }
    strcpy(text + length, copied);
    if (strlen(text) >= LINE_SIZE) {
        failf("Line %d would become too long", lines[index].number);
    }
    return copy_of(text);
}

void program_renumber(int first, int step)
{
    char **texts;
    if (first < 1 || step < 1 || first + step * line_count > 9999999) {
        fail("RENUM needs a first number and a step above 0, such as RENUM 100, 10");
    }
    texts = malloc((line_count + 1) * sizeof(char *));
    if (texts == NULL) {
        fail("There is not enough memory for this");
    }
    for (int i = 0; i < line_count; i++) {         /* first all of them, so that an error changes nothing */
        texts[i] = renumbered(i, first, step);
    }
    for (int i = 0; i < line_count; i++) {
        free(lines[i].text);
        lines[i].text = texts[i];
        lines[i].number = first + i * step;
    }
    free(texts);
    plain = 0;
    in_order = 1;
    forget_code();
}
