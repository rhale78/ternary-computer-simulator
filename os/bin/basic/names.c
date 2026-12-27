/* names.c - what the names in a program stand for. Everything is looked up here once, while the program is
   translated. The finished code holds only addresses. */
#include "basic.h"

#define MOST_NAMES    1200
#define MOST_CELLS    2187
#define MOST_ROUTINES 100
#define MOST_LABELS   300
#define MOST_USES     1500
#define HASH          81

static struct name name_table[MOST_NAMES];
static int older[MOST_NAMES];          /* the next name with the same hash */
static int newest[HASH];
struct name *names = name_table;
int name_count;

static union cell cells[MOST_CELLS];   /* the variables of the main program */
static int cells_used;

struct routine routines[MOST_ROUTINES];
int routine_count = 1;
int current_routine;
int frame_cells;
int in_formula;
int names_closed;
int as_fixed;
int as_record;
int lowest;

/* --- variables --- */

void names_clear(void)
{
    name_count = 0;
    cells_used = 0;
    memset(newest, 0, sizeof(newest));
    memset(cells, 0, sizeof(cells));
}

static int hash(const char *text)
{
    int sum = 0;
    while (*text) {
        sum = 7 * sum + *text++;
    }
    sum %= HASH;
    return sum < 0 ? sum + HASH : sum;
}

int cells_mark(void)
{
    return cells_used;
}

/* After a line typed at the prompt: its nameless cells may go when it has made no variables. */
void release_cells(int mark)
{
    cells_used = mark;
}

/* Cells of the main program are known by their address, which is positive. In a SUB every call has new ones, so
   they are counted from the start of its frame, as 0, -1, -2 ... The sign tells the two apart. */
int new_cells(int count)
{
    int first;
    if (current_routine && compile_line >= 0) {            /* a line typed at the prompt cannot make the frame larger */
        first = -frame_cells;
        frame_cells += count;
        return first;
    }
    if (cells_used + count > MOST_CELLS) {
        fail("There are too many variables");
    }
    first = cells_used;
    cells_used += count;
    return (int)&cells[first];
}

struct name *find_name(const char *text, int kind)
{
    int i = newest[hash(text)];
    while (i) {
        struct name *n = &names[i - 1];
        if ((n->owner == current_routine || n->shared || in_formula && n->owner == 0)
            && (n->kind == kind || n->kind + kind == N_CONSTANT && n->kind != N_ARRAY)
            && strcmp(n->text, text) == 0) {
            return n;
        }
        i = older[i - 1];
    }
    return NULL;
}

struct name *new_name(const char *text, int type, int kind, int owner)
{
    struct name *n = &names[name_count];
    int h = hash(text);
    if (name_count == MOST_NAMES) {
        fail("There are too many names in this program");
    }
    older[name_count] = newest[h];
    newest[h] = ++name_count;
    n->lasting = 0;
    strlcpy(n->text, text, NAME_MAX);
    n->type = type;
    n->kind = kind;
    n->owner = owner;
    n->shared = 0;
    n->borrowed = 0;
    n->ref = 0;
    n->fixed = 0;
    return n;
}

/* A variable of a SUB that lies among those of the main program, so that it is still there at the next call. */
void make_lasting(struct name *n)
{
    int routine = current_routine;
    current_routine = 0;
    n->ref = new_cells(1);
    current_routine = routine;
    n->borrowed = 1;
    n->lasting = 1;
}

struct name *use_name(const char *text, int type, int kind)
{
    struct name *n = find_name(text, kind);
    if (n == NULL) {
        if (is_function(text) && strcmp(text, "PI") != 0 && !is_late(text)) {
            failf("%s is a function of BASIC and cannot be a variable", text);
        }
        if (names_closed) {
            failf("%s is not known here", text);
        }
        if (in_formula && current_routine) {    /* DEF FN: all but the parameters belongs to the main program */
            int routine = current_routine;
            current_routine = 0;
            n = use_name(text, type, kind);
            current_routine = routine;
            return n;
        }
        n = new_name(text, type, kind, current_routine);
        if (routines[current_routine].lasting || current_routine && compile_line < 0) {
            make_lasting(n);
        } else {
            n->ref = new_cells(1);
        }
    }
    return n;
}

/* CLEAR: the constants stay, and so do the nameless cells of a loop that is running. */
void clear_variables(void)
{
    for (int i = 0; i < name_count; i++) {
        struct name *n = &names[i];
        union cell *cell = (union cell *)n->ref;
        if (n->ref <= 0 || n->kind == N_CONSTANT || n->kind >= N_TYPE || n->text[0] == 0) {
            continue;
        }
        if (n->kind == N_ARRAY) {
            array_free(cell->array);
        } else if (n->type == TEXT) {
            text_drop(cell->text);
        }
        memset(cell, 0, sizeof(union cell));
    }
}

/* --- types: X%, DIM X AS INTEGER, DEFINT A-Z ---
   A name without a character for its type gets one here. So X and X% are the same variable when X is a whole number. */

static char character_of[27];          /* DEFINT ...: for each first letter % & $, or 0 for a real number */

void default_types_clear(void)
{
    memset(character_of, 0, sizeof(character_of));
}

static int type_of(int character)
{
    return character == '$' ? TEXT : character ? WHOLE : REAL;
}

static int default_character(const char *name)
{
    return name[0] >= 'A' && name[0] <= 'Z' ? character_of[name[0] - 'A'] : 0;
}

int typed_name(char *name)
{
    struct name *declared;
    int character;
    if (current_routine && strcmp(name, routines[current_routine].name) == 0) {
        return routines[current_routine].type;     /* a FUNCTION gives its value to its own name */
    }
    declared = find_name(name, N_TYPE);
    character = declared ? declared->type : default_character(name);
    if (character && !is_function(name)) {
        int length = strlen(name);
        name[length] = character;
        name[length + 1] = 0;
    }
    return type_of(character);
}

int variable_name(char *name)
{
    strcpy(name, token.name);
    return token.bare ? typed_name(name) : token.type;
}

int as_type(void)
{
    static const char kinds[] = { 0, 0, '%', '&', '$' };
    static const char *const types[] = { "SINGLE", "DOUBLE", "INTEGER", "LONG", "STRING" };
    as_fixed = 0;
    as_record = 0;
    for (int i = 0; i < 5; i++) {
        if (is_word(types[i])) {
            next();
            if (i == 4 && take_sign('*')) {
                as_fixed = token.kind == T_WHOLE ? token.whole : token.kind == T_NAME ? constant_number(token.name) : 0;
                if (checking && token.kind == T_NAME) {
                    as_fixed = 1;      /* the CONST of a line that is looked at alone is not known */
                }
                if (as_fixed < 1 || as_fixed > 19683) {
                    fail("I expected the length of the text here: a number from 1 to 19683, or a CONST with such a number");
                }
                next();
            }
            return kinds[i];
        }
    }
    if (is_word("TRIT")) {             /* a whole number that can only be -1, 0 or 1 */
        next();
        as_fixed = IS_TRIT;
        return '%';
    }
    if (token.kind == T_NAME) {
        as_record = find_record(token.name);
        if (as_record || checking) {   /* the TYPE of a line that is looked at alone is not known */
            next();
            return 0;
        }
    }
    fail("I expected a type here: INTEGER, LONG, SINGLE, DOUBLE, STRING, TRIT or a TYPE");
    return 0;
}

void declare(const char *name, int character, int shared)
{
    struct name *n = find_name(name, N_TYPE);
    if (n && n->owner == current_routine) {
        if (n->type != character) {
            failf("%s has another type already", name);
        }
    } else {
        n = new_name(name, character, N_TYPE, current_routine);
    }
    n->shared |= shared;
}

/* What DIM SHARED says about a name does not count for a parameter of that name. */
int parameter(char *name, int *is_array, int declaring)
{
    int bare = token.kind == T_NAME && token.bare;
    int type = token.type;
    int character;
    as_fixed = 0;
    if (token.kind != T_NAME) {
        fail("I expected the name of a parameter here");
    }
    strcpy(name, token.name);
    character = default_character(name);
    next();
    *is_array = take_sign('(');
    if (*is_array) {
        need_sign(')');
    }
    if (take_key(K_AS)) {
        if (!bare) {
            failf("The last character of %s tells its type already", name);
        }
        character = as_type();
    }
    if (!bare) {
        return type;
    }
    if (declaring) {
        if (character != default_character(name) || find_name(name, N_TYPE)) {
            new_name(name, character, N_TYPE, current_routine);
        }
        return typed_name(name);
    }
    return type_of(character);
}

int is_default_types(void)
{
    return token.kind == T_KEY && token.key >= K_DEFDBL && token.key <= K_DEFSTR;
}

/* DEFINT I-N, X */
void default_types(void)
{
    static const char characters[] = { 0, '%', '&', 0, '$' };      /* in the order of the K_ numbers */
    int character = characters[token.key - K_DEFDBL];
    do {
        int from;
        int to;
        next();
        if (token.kind != T_NAME || token.name[1]) {
            fail("I expected letters here, as in DEFINT A-Z");
        }
        from = to = token.name[0] - 'A';
        next();
        if (take_sign('-')) {
            if (token.kind != T_NAME || token.name[1]) {
                fail("I expected letters here, as in DEFINT A-Z");
            }
            to = token.name[0] - 'A';
            next();
        }
        if (from < 0 || to > 25 || from > to) {
            fail("I expected letters here, as in DEFINT A-Z");
        }
        while (from <= to) {
            character_of[from++] = character;
        }
    } while (is_sign(','));
}

/* --- SUB and FUNCTION --- */

int find_routine(const char *name)
{
    for (int i = 1; i < routine_count; i++) {
        if (routines[i].name[0] == name[0] && strcmp(routines[i].name, name) == 0) {
            return i;
        }
    }
    return 0;
}

/* "DEF FNA(X) = ...", but not a variable with the name DEF */
int is_formula(void)
{
    return is_word("DEF") && source[strspn(source, " ")] != '=';
}

/* P AS PERSON is a parameter for each field. */
static void record_parameter(struct routine *r, int record)
{
    int is_array;
    int first = r->params;
    next();
    is_array = take_sign('(');
    if (is_array) {
        need_sign(')');
    }
    need_key(K_AS, "AS");
    next();
    record_types(record, is_array, r);
    r->param_record[first] = record;
}

/* Reads "SUB name (a, b$, c())" or "DEF FNA(X)" up to the end of the brackets. */
static void read_header(struct routine *r)
{
    int is_sub = is_key(K_SUB);
    int formula = is_formula();
    int bare;
    next();
    if (token.kind != T_NAME) {
        fail("I expected a name here, one that is not a word of BASIC");
    }
    if (formula && strncmp(token.name, "FN", 2) != 0) {
        fail("The name behind DEF begins with FN, as in DEF FNA(X) = X * X");
    }
    bare = token.bare;
    strcpy(r->name, token.name);
    r->type = is_sub ? NOTHING : token.bare ? type_of(default_character(token.name)) : token.type;
    r->params = 0;
    r->lasting = 0;
    next();
    if (take_sign('(') && !take_sign(')')) {
        do {
            char name[NAME_MAX];
            int is_array;
            int record = token.kind == T_NAME ? record_ahead(source) : 0;
            if (r->params + (record ? record_fields(record) : 1) > MOST_PARAMS) {
                fail("A SUB or FUNCTION has at most 18 parameters. A record counts with each of its fields");
            }
            if (record) {
                if (formula) {
                    fail("A DEF FN takes numbers and texts, but no records");
                }
                record_parameter(r, record);
                continue;
            }
            r->param_record[r->params] = 0;
            r->param_type[r->params] = parameter(name, &is_array, 0);
            r->param_array[r->params] = is_array;
            if (is_array && formula) {
                fail("A DEF FN takes numbers and texts, but no arrays");
            }
            r->params++;
        } while (take_sign(','));
        need_sign(')');
    }
    if (bare && !is_sub && !formula && take_key(K_AS)) {           /* FUNCTION F (x) AS INTEGER */
        r->type = type_of(as_type());
    }
}

void routine_line(int line)
{
    struct routine *r = &routines[routine_count];
    if (routine_count == MOST_ROUTINES) {
        fail("There are too many SUBs and FUNCTIONs");
    }
    r->line = line;
    r->last = -1;                      /* no line belongs to it alone, unless END SUB says so */
    r->code = 0;
    read_header(r);
    if (find_routine(r->name)) {
        failf("%s is there twice", r->name);
    }
    routine_count++;
}

/* Nobody needs it here: every SUB is known before the first line is translated. But what it says must be true. */
void declare_statement(void)
{
    static struct routine told;
    struct routine *r;
    int same;
    next();
    if (!is_key(K_SUB) && !is_key(K_FUNCTION)) {
        fail("I expected SUB or FUNCTION here");
    }
    read_header(&told);
    r = &routines[find_routine(told.name)];
    if (r == routines) {
        if (!checking) {
            failf("There is no SUB or FUNCTION %s in this program", told.name);
        }
        return;
    }
    same = told.params == r->params && (told.type == NOTHING) == (r->type == NOTHING);
    for (int i = 0; i < r->params && same; i++) {
        same = told.param_type[i] == r->param_type[i] && told.param_record[i] == r->param_record[i] && told.param_array[i] == r->param_array[i];
    }
    if (!same) {
        failf("%s looks different in its own first line", told.name);
    }
}

/* TYPE in this line and all up to END TYPE, whose line is returned */
static int read_record(int line)
{
    int first = line;
    record_begin();
    for (;;) {
        if (++line == line_count) {
            compile_line = first;
            token_begin(lines[first].text);
            fail("There is no END TYPE for this TYPE");
        }
        compile_line = line;
        token_begin(lines[line].text);
        if (!field_line()) {
            return line;
        }
    }
}

void find_routines(void)
{
    routine_count = 1;
    records_clear();
    for (int i = 0; i < line_count; i++) {
        char *p = lines[i].text;
        while (*p == ' ' || *p == '\t') {
            p++;
        }
        if (toupper(*p) != 'S' && toupper(*p) != 'F' && toupper(*p) != 'D' && toupper(*p) != 'T') {
            continue;                  /* most lines are out here already */
        }
        compile_line = i;
        token_begin(p);
        source_line = lines[i].text;
        if (is_key(K_TYPE)) {
            i = read_record(i);
            continue;
        }
        while (is_default_types()) {   /* these count for the SUBs behind them */
            default_types();
            take_sign(':');
        }
        if (is_key(K_SUB) || is_key(K_FUNCTION) || is_formula()) {
            routine_line(i);
        }
    }
}

/* --- labels and line numbers --- */

struct label {
    char name[NAME_MAX];
    int  owner;
    int  line;                         /* its code and DATA place are in lines[] */
};
struct use {                           /* a jump whose target is not known yet */
    char name[NAME_MAX];               /* empty: a line number */
    int  number;
    int  owner;
    int  line;
    int  place;
    int  purpose;                      /* L_... */
};
static struct label labels[MOST_LABELS];
static int label_count;
static struct use uses[MOST_USES];
static int use_count;

void labels_clear(void)
{
    label_count = 0;
    use_count = 0;
}

static struct label *find_label(const char *name)
{
    for (int i = 0; i < label_count; i++) {
        if (strcmp(labels[i].name, name) == 0) {
            return &labels[i];
        }
    }
    return NULL;
}

void label_here(const char *name)
{
    if (find_label(name)) {
        failf("The label %s is there twice", name);
    }
    if (label_count == MOST_LABELS) {
        fail("There are too many labels");
    }
    strcpy(labels[label_count].name, name);
    labels[label_count].owner = current_routine;
    labels[label_count].line = compile_line;
    label_count++;
}

void label_use(int purpose)
{
    struct use *u = &uses[use_count];
    if (use_count == MOST_USES) {
        fail("There are too many jumps in this program");
    }
    if (token.kind == T_NAME) {
        strcpy(u->name, token.name);
    } else if (token.kind == T_WHOLE) {
        u->name[0] = 0;
        u->number = token.whole;
    } else {
        fail("I expected a line number or a label here");
    }
    u->owner = purpose == L_MAIN ? 0 : current_routine;
    u->line = compile_line;
    u->place = here;
    u->purpose = purpose;
    use_count++;
    emit(0);
    next();
}

/* Which SUB does this line belong to? The code of a SUB lies between that of its first and last line. */
int routine_at(int line)
{
    int owner = 0;
    for (int i = 1; i < routine_count; i++) {
        if (routines[i].line <= line && line <= routines[i].last) {
            owner = i;
        }
    }
    return owner;
}

void labels_resolve(void)
{
    for (int i = 0; i < use_count; i++) {
        struct use *u = &uses[i];
        int line = -1;
        compile_line = u->line;
        if (u->name[0]) {
            struct label *l = find_label(u->name);
            if (l == NULL) {
                token.kind = T_END;
                failf("There is no label %s", u->name);
            }
            line = l->line;
        } else {
            line = program_find(u->number);
            if (line < 0) {
                failf("There is no line %d", u->number);
            }
            if (!compiled && u->line < 0) {
                failf("Line %d is not translated yet. RUN the program first", u->number);
            }
        }
        if (u->purpose == L_DATA) {
            code[u->place] = lines[line].data;
        } else {
            if (routine_at(line) != u->owner) {
                fail(u->purpose == L_MAIN ? "ON ERROR and RESUME need a line of the main program, not one in a SUB"
                     : "A jump cannot go into or out of a SUB or FUNCTION");
            }
            code[u->place] = (int)&code[lines[line].code];
        }
    }
    use_count = 0;
}
