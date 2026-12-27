/* macro.c - .macro: the body is kept as text, and each use reads a copy with the arguments filled in. */
#include "asm.h"
#include "shapes.h"

static struct list macros;             /* struct macro * */
static int uses;

static int is_name_part(int c)
{
    return isalnum(c) && c < 128 || c == '_' || c == '.';
}

/* Behind the closing quote of the text that starts here, or at the end. */
static char *skip_quote(char *p, char *end)
{
    int quote = *p++;
    while (p < end && *p != quote) {
        p += *p == '\\' && p + 1 < end ? 2 : 1;
    }
    return p < end ? p + 1 : end;
}

static char *keep_text(char *from, char *to)
{
    char *text;
    while (from < to && (*from == ' ' || *from == '\t')) {
        from++;
    }
    while (to > from && (to[-1] == ' ' || to[-1] == '\t')) {
        to--;
    }
    text = keep(to - from + 1);
    memcpy(text, from, to - from);
    text[to - from] = 0;
    return text;
}

/* Cuts  a, "x, y", [b]  at the commas outside of quotes and brackets, up to a comment. */
static int split(char *p, int length, char **parts, int most)
{
    char *end = p + length;
    char *start = p;
    int count = 0;
    int depth = 0;
    while (p < end && *p != ';') {
        int c = *p;
        if (c == '"' || c == '\'') {
            p = skip_quote(p, end);
            continue;
        }
        if (c == '(' || c == '[') {
            depth++;
        } else if (c == ')' || c == ']') {
            depth--;
        } else if (c == ',' && depth <= 0) {
            if (count < most) {
                parts[count] = keep_text(start, p);
            }
            count++;
            start = p + 1;
        }
        p++;
    }
    if (count < most) {
        parts[count] = keep_text(start, p);
        if (count > 0 || parts[0][0]) {
            count++;
        }
    } else {
        count++;
    }
    return count;
}

static struct macro *find_macro(const char *text)
{
    for (int i = 0; i < macros.count; i++) {
        struct macro *m = ((struct macro **)macros.items)[i];
        if (stricmp(m->name->text, text) == 0) {
            return m;
        }
    }
    return NULL;
}

static int starts_with(char *p, const char *word)
{
    int length = strlen(word);
    return strnicmp(p, word, length) == 0 && !is_name_part(p[length]);
}

/* Notes a .label: at the start of a body line. */
static void find_label(struct macro *m, char *p)
{
    char *end = p + 1;
    if (*p != '.') {
        return;
    }
    while (is_name_part(*end)) {
        end++;
    }
    p = keep_text(p, end);
    while (*end == ' ' || *end == '\t') {
        end++;
    }
    if (*end == ':') {
        if (m->labels == 18) {
            fail("Macro %s has more than 18 local labels.", m->name->text);
        }
        m->label[m->labels++] = p;
    }
}

static char *made;
static int made_length;
static int made_room;

static void add_text(const char *text, int length)
{
    if (made_length + length > made_room) {
        char *larger = get_memory(made_room = 2 * made_room + length + 100);
        memcpy(larger, made, made_length);
        free(made);
        made = larger;
    }
    memcpy(made + made_length, text, length);
    made_length += length;
}

static void fill_in(struct macro *m, char **arguments)
{
    char *p = m->body;
    char *end = p + m->length;
    while (p < end) {
        char *start = p;
        int c = *p;
        if (c == ';') {                /* comments do not come along */
            while (*p != '\n') {
                p++;
            }
        } else if (c == '"' || c == '\'') {
            p = skip_quote(p, end);
            add_text(start, p - start);
        } else if (c == '\\') {
            /* A dot ends the name of an argument, so that \op.L and \name.x work. */
            int found = -1;
            p++;
            while (is_name_part(*p) && *p != '.') {
                p++;
            }
            start++;
            for (int i = 0; i < m->parameters; i++) {
                if (strlen(m->parameter[i]) == p - start && memcmp(m->parameter[i], start, p - start) == 0) {
                    found = i;
                }
            }
            if (found < 0) {
                char *name = keep_text(start, p);
                int best = nearest_limit(name);
                for (int i = 0; i < m->parameters; i++) {
                    int d = distance(name, m->parameter[i]);
                    if (d < best) {
                        best = d;
                        found = i;
                    }
                }
                if (found >= 0) {
                    fail("Macro %s has no argument \\%s. Did you mean \\%s?", m->name->text, name, m->parameter[found]);
                }
                fail("Macro %s has no argument \\%s.", m->name->text, name);
            }
            add_text(arguments[found], strlen(arguments[found]));
        } else if (is_name_part(c)) {
            while (is_name_part(*p)) {
                p++;
            }
            add_text(start, p - start);
            for (int i = 0; c == '.' && i < m->labels; i++) {
                if (strlen(m->label[i]) == p - start && memcmp(m->label[i], start, p - start) == 0) {
                    char number[20];
                    add_text(number, sprintf(number, "..%d", uses));   /* new names for each use */
                    break;
                }
            }
        } else {
            p++;
            add_text(start, 1);
        }
    }
}

/* Fills in the arguments. The text belongs to the caller, who frees it: while it is read, it can use other macros
   and define new ones, and those must not write into it. */
static char *filled(struct macro *m, char **arguments, int *length)
{
    char *text;
    made = NULL;
    made_length = 0;
    made_room = 0;
    fill_in(m, arguments);
    text = made;
    *length = made_length;
    made = NULL;
    made_room = 0;
    return text;
}

void define_macro(void)
{
    struct macro *m = keep(sizeof(struct macro));
    struct macro *known;
    char *text;
    int length;
    int room = 243;
    int start = at_line;
    int closed = 0;
    if (token != T_NAME) {
        fail("A macro needs a name: .macro NAME a, b");
    }
    memset(m, 0, sizeof(struct macro));
    m->name = token_name;
    text = rest_of_line(&length);
    m->parameters = split(text, length, m->parameter, 9);
    m->body = get_memory(room);
    while (next_line()) {
        char *p;
        text = rest_of_line(&length);
        p = text;
        while (*p == ' ' || *p == '\t') {
            p++;
        }
        if (starts_with(p, ".endm")) {
            closed = 1;
            break;
        }
        if (starts_with(p, ".macro")) {
            fail("Macros cannot be defined inside each other, and %s is still open. Add .endm before this line.", m->name->text);
        }
        find_label(m, p);
        if (m->length + length + 1 > room) {
            char *larger = get_memory(room = 2 * room + length);
            memcpy(larger, m->body, m->length);
            free(m->body);
            m->body = larger;
        }
        memcpy(m->body + m->length, text, length);
        m->length += length;
        m->body[m->length++] = '\n';
    }
    if (!overridden) {
        at_line = start;
    }
    if (!closed) {
        fail("Macro %s is not closed. Add .endm after it.", m->name->text);
    }
    if (m->parameters > 9) {
        fail("Macro %s has more than 9 arguments.", m->name->text);
    }
    for (int i = 0; i < m->parameters; i++) {
        char *p = m->parameter[i];
        int good = *p && !isdigit(*p);
        for (char *q = p; *q; q++) {
            good &= is_name_part(*q) && *q != '.';
        }
        if (!good) {
            fail("'%s' is not a good name for a macro argument. Use letters, digits and _.", p);
        }
    }
    if (m->name->kind == W_INSTRUCTION) {
        fail("%s is already an instruction, so it cannot be a macro.", m->name->text);
    }
    free(filled(m, m->parameter, &length));    /* only to find wrong names now and not at the first use */
    known = find_macro(m->name->text);
    if (known == NULL) {
        if (macros.items == NULL) {
            list_start(&macros, sizeof(struct macro *), 9);
        }
        *(struct macro **)add_item(&macros) = m;
        return;
    }
    closed = known->length == m->length && known->parameters == m->parameters && memcmp(known->body, m->body, m->length) == 0;
    for (int i = 0; closed && i < m->parameters; i++) {
        closed = strcmp(known->parameter[i], m->parameter[i]) == 0;
    }
    if (!closed) {
        fail("Macro %s is already defined with a different body.", m->name->text);
    }
    free(m->body);
}

/* --- use --- */

/* What people coming from other processors type, and what it is called here. */
static const char *foreign[] = {
    "INC", "ADD A, 1", "DEC", "SUB A, 1", "NOT", "NEG, which inverts every trit", "JZ", "JEQ", "JE", "JEQ", "BEQ", "JEQ",
    "JNZ", "JNE", "BNE", "JNE", "JL", "JLT", "BLT", "JLT", "JG", "JGT", "BGT", "JGT", "JC", "JCS", "JNC", "JCC",
    "JR", "JMP", "JP", "JMP", "BRA", "JMP", "JSR", "CALL", "RTS", "RET", "IRET", "RETI", "HALT", "HLT", "LDI", "MOV",
    "LEA", "ADD X, FP, -6 for a local or MOV X, label for a global", "STI", "EI", "CLI", "DI", "SEI", "EI or DI",
    "LDR", "LD", "STR", "ST", "LDB", "LDT", "STB", "STT", "DB", ".tryte", "DW", ".word", "EQU", ".equ name, value",
    "ORG", ".org", NULL
};

static void unknown(const char *word)
{
    const char *near = NULL;
    int best = nearest_limit(word);
    for (int i = 0; foreign[i]; i += 2) {
        if (stricmp(word, foreign[i]) == 0) {
            fail("Unknown instruction %s. Here it is %s.", word, foreign[i + 1]);
        }
    }
    for (int i = 0; instructions[i].text; i++) {
        int d = distance(word, instructions[i].text);
        if (d < best) {
            best = d;
            near = instructions[i].text;
        }
    }
    for (int i = 0; i < macros.count; i++) {
        struct macro *m = ((struct macro **)macros.items)[i];
        int d = distance(word, m->name->text);
        if (d < best) {
            best = d;
            near = m->name->text;
        }
    }
    if (near) {
        fail("Unknown instruction %s. Did you mean %s?", word, near);
    }
    fail("Unknown instruction %s. If it is a label, put a colon after it.", word);
}

/* A line that starts with a word that is no instruction. */
void use_macro(struct name *name)
{
    struct macro *m = find_macro(name->text);
    struct macro *outer = in_macro;
    char *arguments[9];
    char *text;
    int length;
    int count;
    if (m == NULL) {
        unknown(name->text);
    }
    text = rest_of_line(&length);
    count = split(text, length, arguments, 9);
    if (count != m->parameters) {
        char list[200] = "";
        for (int i = 0; i < m->parameters; i++) {
            strlcat(list, i ? ", " : "", sizeof(list));
            strlcat(list, m->parameter[i], sizeof(list));
        }
        if (m->parameters) {
            fail("Macro %s takes %d: %s, but got %d.", m->name->text, m->parameters, list, count);
        }
        fail("Macro %s takes no arguments, but got %d.", m->name->text, count);
    }
    uses++;
    text = filled(m, arguments, &length);
    if (length) {
        int was = overridden;
        in_macro = m;
        overridden = 1;                /* messages speak of the line that uses the macro */
        read_text(text, length, file, 0);
        overridden = was;
        in_macro = outer;
    }
    free(text);
}
