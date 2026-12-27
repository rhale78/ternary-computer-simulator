/* declare.c - declarations: types, names, structs and first values. */
#include "cc.h"

int depth;
struct sym *function;
struct sym *globals;
struct sym *locals;
int moment;

static struct sym *scopes[NESTING * 4];      /* the names of each open scope */
static struct tag *tags[NESTING * 4];

void declare_start(void)
{
    depth = 0;
    function = NULL;
    globals = NULL;
    locals = NULL;
    moment = 0;
    scopes[0] = NULL;
    tags[0] = NULL;
}

/* Which words start a type, for a quick look. */
static int is_type_word(int keyword)
{
    switch (keyword) {
    case K_AUTO:
    case K_CHAR:
    case K_CONST:
    case K_ENUM:
    case K_EXTERN:
    case K_INT:
    case K_LONG:
    case K_REGISTER:
    case K_SHORT:
    case K_SIGNED:
    case K_STATIC:
    case K_STRUCT:
    case K_TRIT:
    case K_TYPEDEF:
    case K_UNION:
    case K_UNSIGNED:
    case K_VOID:
    case K_VOLATILE:
    case K_FLOAT:
    case K_DOUBLE:
        return 1;
    }
    return 0;
}

int at_type(struct token *t)
{
    struct name *name = (struct name *)t->value;
    if (t->kind != T_NAME) {
        return 0;
    }
    if (name->keyword) {
        return is_type_word(name->keyword);
    }
    return name->sym && name->sym->kind == S_TYPEDEF;
}

/* --- scopes --- */

void open_scope(void)
{
    if (depth + 1 >= NESTING * 4) {
        fatal_at(tk.at, "blocks are nested more than %d deep", NESTING * 4);
    }
    depth++;
    scopes[depth] = NULL;
    tags[depth] = NULL;
}

void close_scope(int at)
{
    struct sym *s;
    struct tag *t;
    moment++;
    for (s = scopes[depth]; s; s = s->same_scope) {
        s->name->sym = s->outer;
        s->to = moment;
        s->last = LINE_OF(at);
    }
    for (t = tags[depth]; t; t = t->same_scope) {
        t->name->tag = t->outer;
    }
    depth--;
}

static const char *other_file(int old, int at)
{
    char *text;
    if (FILE_OF(old) == FILE_OF(at)) {
        return "";
    }
    text = take(strlen(file_name(FILE_OF(old))) + 5);
    sprintf(text, " of %s", file_name(FILE_OF(old)));
    return text;
}

struct sym *declare(struct name *name, int kind, struct type *type, int at)
{
    struct sym *old = name->sym;
    struct sym *s;
    int twice = old && old->depth == depth;
    if (twice) {
        error(at, "'%s' is already declared in line %d%s", name->text, LINE_OF(old->at), other_file(old->at, at));
    }
    s = depth && kind != S_GLOBAL ? take(sizeof(struct sym)) : keep(sizeof(struct sym));
    memset(s, 0, sizeof(struct sym));
    s->name = name;
    s->kind = kind;
    s->type = type;
    s->at = at;
    s->depth = depth;
    s->outer = old;
    s->same_scope = scopes[depth];
    s->from = ++moment;
    s->home = R_NONE;
    s->used = twice;                   /* one message about it is enough */
    scopes[depth] = s;
    name->sym = s;
    return s;
}

struct sym *hidden_variable(struct type *type)
{
    static struct name nameless;
    struct sym *s = take(sizeof(struct sym));
    memset(s, 0, sizeof(struct sym));
    s->name = &nameless;
    s->kind = S_LOCAL;
    s->type = type;
    s->depth = depth;
    s->same_scope = scopes[depth];
    s->from = ++moment;
    s->home = R_NONE;
    s->used = 1;
    s->next = locals;
    scopes[depth] = s;
    locals = s;
    return s;
}

struct sym *reversed(struct sym *list)
{
    struct sym *result = NULL;
    while (list) {
        struct sym *next = list->next;
        list->next = result;
        result = list;
        list = next;
    }
    return result;
}

/* --- labels in the assembly --- */

static char *private_label(const char *a, const char *b)
{
    char *label = take(strlen(a) + strlen(b) + strlen(unit) + 12);
    int number = 1;
    strcpy(label, a);
    if (*b) {
        strcat(label, "__");
        strcat(label, b);
    }
    if (decorate || library_has(label)) {
        strcat(label, "__");
        strcat(label, unit);
    }
    /* Two functions may each have a static variable, in several blocks even. */
    while (1) {
        char *end;
        struct name *known = name_of(label);
        if (!known->labelled) {
            known->labelled = 1;
            return known->text;
        }
        end = label + strlen(label);
        if (number > 1) {
            end = strrchr(label, '_') - 1;
        }
        sprintf(end, "__%d", ++number);
    }
}

/* --- types --- */

static struct type *parse_declarator(struct type *type, struct name **name, int *at);

struct specifiers {
    struct type *type;
    char is_typedef;
    char is_static;
    char is_extern;
};

static struct tag *find_tag(struct name *name, struct type *type)
{
    struct tag *t = depth ? take(sizeof(struct tag)) : keep(sizeof(struct tag));
    t->outer = name->tag;
    t->same_scope = tags[depth];
    t->name = name;
    t->type = type;
    t->depth = depth;
    tags[depth] = t;
    name->tag = t;
    return t;
}

static struct type *new_struct(struct name *name, int is_union)
{
    struct type *t = new_type(Y_STRUCT);
    t->name = name;
    t->is_union = is_union;
    return t;
}

static void parse_specifiers(struct specifiers *result);

static void parse_members(struct type *type)
{
    struct member **last = &type->members;
    struct member *m;
    int offset = 0;
    int size = 0;
    while (tk.kind != '}') {
        struct specifiers specifiers;
        if (tk.kind == T_END) {
            fail("the member list has no closing }");
        }
        parse_specifiers(&specifiers);
        do {
            struct name *name = NULL;
            struct type *t = specifiers.type;
            int at = tk.at;
            if (tk.kind != ';' || t->kind != Y_STRUCT || t->name) {
                t = parse_declarator(t, &name, &at);
                if (name == NULL) {
                    fail("a member name is missing");
                }
                if (tk.kind == ':') {
                    fail("Tern C has no bit-fields; use a trit member, or mask with @");
                }
                if (!is_complete(t)) {
                    error(at, "the size of member '%s' is not known", name->text);
                    t = &type_int;
                }
                for (m = type->members; m; m = m->next) {
                    if (m->name == name) {
                        error(at, "two members are called '%s'", name->text);
                    }
                }
            }
            m = keep(sizeof(struct member));
            m->next = NULL;
            m->name = name;
            m->type = t;
            m->offset = type->is_union ? 0 : offset;
            m->at = at;
            *last = m;
            last = &m->next;
            offset += size_of(t);
            if (!type->is_union) {
                size = offset;
            } else if (size_of(t) > size) {
                size = size_of(t);
            }
        } while (accept(','));
        expect(';', "after a member");
    }
    advance();
    type->size = size;
    type->complete = 1;
}

static struct type *parse_struct(void)
{
    int is_union = AT_NAME(K_UNION);
    int at = tk.at;
    struct name *name = NULL;
    struct type *type = NULL;
    advance();
    if (tk.kind == T_NAME) {
        name = expect_name("a struct name");
        if (name->tag && (tk.kind != '{' && tk.kind != ';' || name->tag->depth == depth)) {
            type = name->tag->type;
        }
    }
    if (type && (type->kind != Y_STRUCT || type->is_union != is_union)) {
        error(at, "'%s' was declared as something else before", name->text);
        type = new_struct(name, is_union);
    } else if (type == NULL) {
        type = new_struct(name, is_union);
        if (name) {
            find_tag(name, type);
        }
    }
    if (tk.kind != '{') {
        if (name == NULL) {
            fail("a struct needs a name or a list of members in braces, found %s", describe());
        }
        return type;
    }
    if (type->complete) {
        error(at, "'%s' is defined twice", show(type));
        type = new_struct(name, is_union);
    }
    advance();
    parse_members(type);
    return type;
}

static struct type *parse_enum(void)
{
    int value = 0;
    advance();
    if (tk.kind == T_NAME) {
        struct name *name = expect_name("an enum name");
        if (tk.kind != '{') {
            return &type_int;
        }
        find_tag(name, &type_int);
    }
    expect('{', "after enum");
    while (tk.kind != '}') {
        int at = tk.at;
        struct name *name = expect_name("a name");
        if (accept('=')) {
            value = parse_constant("the value of an enum name");
        }
        declare(name, S_CONSTANT, &type_int, at)->value = value;
        value++;
        if (!accept(',')) {
            break;
        }
    }
    expect('}', "at the end of the enum");
    return &type_int;
}

static void parse_specifiers(struct specifiers *result)
{
    struct type *type = NULL;
    int is_volatile = 0;
    int plain = 0;
    memset(result, 0, sizeof(struct specifiers));
    while (tk.kind == T_NAME) {
        struct name *name = (struct name *)tk.value;
        switch (name->keyword) {
        case K_TYPEDEF:
            result->is_typedef = 1;
            break;
        case K_STATIC:
            result->is_static = 1;
            break;
        case K_EXTERN:
            result->is_extern = 1;
            break;
        case K_CONST:
        case K_REGISTER:
        case K_AUTO:
            break;
        case K_VOLATILE:
            is_volatile = 1;
            break;
        case K_UNSIGNED:
            error(tk.at, "there is no 'unsigned' in balanced ternary: every number carries its sign in its own trits, and a word reaches from -193710244 to 193710244. Use int");
            plain = 1;
            break;
        case K_FLOAT:
        case K_DOUBLE:
            type = &type_float;
            break;
        case K_INT:
        case K_LONG:
        case K_SHORT:
        case K_SIGNED:
            plain = 1;
            break;
        case K_CHAR:
            type = &type_char;
            break;
        case K_TRIT:
            type = &type_trit;
            break;
        case K_VOID:
            type = &type_void;
            break;
        case K_STRUCT:
        case K_UNION:
            type = parse_struct();
            continue;
        case K_ENUM:
            type = parse_enum();
            continue;
        default:
            if (type == NULL && !plain && name->sym && name->sym->kind == S_TYPEDEF) {
                type = name->sym->type;
                break;
            }
            goto done;
        }
        advance();
    }
done:
    if (type == NULL && !plain) {
        int is_name = tk.kind == T_NAME && ((struct name *)tk.value)->keyword == 0;
        if (is_name && peek()->kind == T_NAME) {
            fail("unknown type %s; is an #include or a typedef missing?", describe());
        }
        if (!is_name && function == NULL && !result->is_static && !result->is_extern && !result->is_typedef && !is_volatile) {
            fail("a declaration was expected, found %s", describe());
        }
        error(tk.at, "a type is missing here; Tern C does not assume int");
    }
    if (type == NULL) {
        type = &type_int;
    }
    result->type = is_volatile ? as_volatile(type) : type;
}

/* The part of a declaration behind the name: [3] or (int a). */
static struct type *parse_suffix(struct type *type)
{
    int at = tk.at;
    struct type *t;
    struct member **last;
    if (accept('[')) {
        int length = -1;
        if (tk.kind != ']') {
            length = parse_constant("an array length");
            if (length < 0) {
                error(at, "an array length cannot be negative");
                length = 1;
            }
        }
        expect(']', "after an array length");
        type = parse_suffix(type);
        if (!is_complete(type)) {
            error(at, "an array cannot hold '%s': its size is not known", show(type));
            type = &type_int;
        }
        return array_of(type, length);
    }
    if (!accept('(')) {
        return type;
    }
    t = new_type(Y_FUNCTION);
    last = &t->members;
    if (accept(')')) {
        t->open = 1;
    } else if (AT_NAME(K_VOID) && peek()->kind == ')') {
        advance();
        advance();
    } else {
        do {
            struct specifiers specifiers;
            struct name *name = NULL;
            struct type *p;
            struct member *m;
            int where = tk.at;
            if (accept(P_ELLIPSIS)) {
                t->variadic = 1;
                break;
            }
            if (!at_type(&tk)) {
                if (tk.kind == T_NAME) {
                    fail("unknown type %s in the parameter list", describe());
                }
                fail("a parameter was expected, found %s", describe());
            }
            parse_specifiers(&specifiers);
            p = parse_declarator(specifiers.type, &name, &where);
            if (p->kind == Y_ARRAY) {
                p = pointer_to(p->to);
            } else if (p->kind == Y_FUNCTION) {
                p = pointer_to(p);
            } else if (!IS_SCALAR(p)) {
                if (p->kind == Y_STRUCT) {
                    error(where, "structs cannot be passed by value in Tern C; use a pointer");
                } else {
                    error(where, "a parameter cannot be '%s'", show(p));
                }
                p = &type_int;
            }
            m = keep(sizeof(struct member));
            m->next = NULL;
            m->name = name;
            m->type = p;
            m->at = where;
            *last = m;
            last = &m->next;
            t->length++;
        } while (accept(','));
        expect(')', "after the parameters");
    }
    type = parse_suffix(type);
    if (type->kind == Y_STRUCT || type->kind == Y_ARRAY) {
        error(tk.at, "a function cannot return a struct or an array in Tern C; let the caller pass a pointer to the result");
        type = &type_int;
    }
    t->to = type;
    return t;
}

/* Reads "*name[3](int)" and wraps the type accordingly. The name stays NULL in casts and unnamed parameters. */
static struct type *parse_declarator(struct type *type, struct name **name, int *at)
{
    CHECK_STACK();
    while (accept('*')) {
        type = pointer_to(type);
        while (AT_NAME(K_CONST) || AT_NAME(K_VOLATILE)) {
            if (AT_NAME(K_VOLATILE)) {
                type = as_volatile(type);
            }
            advance();
        }
    }
    if (tk.kind == '(') {
        struct token *next = peek();
        if (next->kind == '*' || next->kind == '(' || next->kind == T_NAME && !at_type(next)) {
            /* The type around the parentheses is known only behind them. Until then an empty one takes its place. */
            struct type *hole = new_type(Y_HOLE);
            struct type *inner;
            struct type *t;
            advance();
            inner = parse_declarator(hole, name, at);
            expect(')', "in a declaration");
            type = parse_suffix(type);
            if (inner == hole) {
                return type;
            }
            for (t = inner; t->to != hole; t = t->to) {
            }
            t->to = type;
            return inner;
        }
    }
    if (tk.kind == T_NAME && ((struct name *)tk.value)->keyword == 0) {
        *name = (struct name *)tk.value;
        *at = tk.at;
        advance();
    }
    return parse_suffix(type);
}

struct type *parse_type_name(void)
{
    struct specifiers specifiers;
    struct name *name = NULL;
    int at = tk.at;
    struct type *type;
    parse_specifiers(&specifiers);
    type = parse_declarator(specifiers.type, &name, &at);
    if (name) {
        error(at, "only a type belongs here, not the name '%s'", name->text);
    }
    return type;
}

/* --- first values --- */

static struct node *waiting;           /* a value that was read before it was known which member it belongs to */
static struct value **last_value;
static int lasting;                    /* the values belong to a global variable and must stay */

static struct value *add_value(int offset, struct type *type, struct node *node)
{
    struct value *v = lasting ? keep(sizeof(struct value)) : take(sizeof(struct value));
    memset(v, 0, sizeof(struct value));
    v->offset = offset;
    v->type = type;
    if (node && node->op == N_NUMBER) {
        v->number = node->value;
    } else if (node) {
        v->node = lasting ? memcpy(keep(sizeof(struct node)), node, sizeof(struct node)) : node;
    }
    *last_value = v;
    last_value = &v->next;
    return v;
}

/* Handles the comma between values. A list without its own braces must leave the comma behind its last value to the
   list around it. */
static int more_values(int braced, int full)
{
    if (tk.kind != ',') {
        return 0;
    }
    if (!braced && (full || peek()->kind == '}')) {
        return 0;
    }
    advance();
    return 1;
}

static struct type *parse_values(struct type *type, int offset, int nested);

static struct type *parse_array_values(struct type *type, int offset, int nested)
{
    struct type *element = type->to;
    int size = size_of(element);
    int braced = waiting == NULL && tk.kind == '{';
    int length = type->length;
    int count = 0;
    int at = tk.at;
    if (size == 1 && IS_INTEGER(element) && (waiting ? waiting->op == N_STRING
        : tk.kind == T_STRING || braced && peek()->kind == T_STRING)) {
        struct text *text;
        if (braced) {
            advance();
        }
        text = waiting ? (struct text *)waiting->sym : parse_string();
        waiting = NULL;
        if (braced) {
            accept(',');
            expect('}', "after the text");
        }
        if (length < 0) {
            length = text->length + 1;
        }
        if (text->length > length) {
            error(at, "the text has %d characters and the array only %d", text->length, length);
        }
        type = array_of(element, length);
        add_value(offset, type, NULL)->text = text;
        return type;
    }
    if (!braced && !nested) {
        fail("an array needs its values in braces { }");
    }
    if (braced) {
        advance();
    }
    while (braced ? tk.kind != '}' : count < length) {
        if (length >= 0 && count >= length) {
            fail("too many values: the array has %d element%s", length, length == 1 ? "" : "s");
        }
        parse_values(element, offset + count * size, 1);
        count++;
        if (!more_values(braced, length >= 0 && count >= length)) {
            break;
        }
    }
    if (braced) {
        expect('}', "at the end of the values");
    }
    return length < 0 ? array_of(element, count) : type;
}

static struct type *parse_struct_values(struct type *type, int offset, int nested)
{
    int braced = waiting == NULL && tk.kind == '{';
    int at = tk.at;
    struct member *m = type->members;
    if (!braced) {
        struct node *value = waiting;
        if (value == NULL) {
            value = parse_assignment();
        }
        waiting = NULL;
        if (value->type->kind == Y_STRUCT) {
            add_value(offset, type, convert(at, type, value, "initialiser"));
            return type;
        }
        if (!nested) {
            error(at, "a struct needs its values in braces { }");
            return type;
        }
        waiting = value;
    } else {
        advance();
    }
    while (braced ? tk.kind != '}' : m != NULL) {
        if (m == NULL) {
            fail("too many values for '%s'", show(type));
        }
        parse_values(m->type, offset + m->offset, 1);
        m = type->is_union ? NULL : m->next;
        if (!more_values(braced, m == NULL)) {
            break;
        }
    }
    if (braced) {
        expect('}', "at the end of the values");
    }
    return type;
}

/* Reads the first value of one object. Returns its type with the array length filled in. */
static struct type *parse_values(struct type *type, int offset, int nested)
{
    int at = tk.at;
    struct node *value;
    struct mark before;
    int declared = moment;
    struct tag *newest = tags[depth];
    if (type->kind == Y_ARRAY) {
        return parse_array_values(type, offset, nested);
    }
    if (type->kind == Y_STRUCT) {
        return parse_struct_values(type, offset, nested);
    }
    take_mark(&before);
    if (waiting == NULL) {
        if (accept('{')) {
            parse_values(type, offset, 1);
            accept(',');
            expect('}', "after the value");
            return type;
        }
        if (tk.kind == '.' || tk.kind == '[') {
            fail("designated initialisers are not part of Tern C; list the values in order");
        }
        value = parse_assignment();
    } else {
        value = waiting;
        waiting = NULL;
    }
    value = convert(at, type, value, "initialiser");
    if (value->op == N_NUMBER && moment == declared && tags[depth] == newest) {
        /* Of a number in a large table nothing but the number stays, unless it declared something: sizeof(struct s { ...
           }), or an unknown name. */
        int n = value->value;
        take_back(&before);
        add_value(offset, type, NULL)->number = n;
    } else {
        add_value(offset, type, value);
    }
    return type;
}

static struct sym *unfinished;         /* its first value is being read */

/* When a mistake ended the first value early, nobody needs to hear that the variable has no size or no use as well. */
void excuse_unfinished(void)
{
    if (unfinished) {
        unfinished->used = 1;
        if (!is_complete(unfinished->type)) {
            unfinished->type = &type_int;
        }
        unfinished = NULL;
    }
}

static struct value *parse_first(struct sym *s, int constant)
{
    struct value *first = NULL;
    struct value **outer = last_value;
    int at = tk.at;
    last_value = &first;
    lasting = constant;
    waiting = NULL;
    if (!is_complete(s->type) && !(s->type->kind == Y_ARRAY && s->type->length < 0)) {
        error(at, "the size of '%s' is not known", s->name->text);
    }
    unfinished = s;
    s->type = parse_values(s->type, 0, 0);
    unfinished = NULL;
    last_value = outer;
    for (struct value *v = first; constant && v; v = v->next) {
        if (v->node == NULL) {
            continue;
        }
        if (v->node->op != N_ADDRESS) {
            error(at, "the first value of a global or static variable must be a constant or the address of something fixed");
            break;
        }
        if (size_of(v->type) < 2) {
            error(at, "an address does not fit in one tryte");
            break;
        }
    }
    return first;
}

/* --- declarations --- */

static void declare_typedef(struct name *name, struct type *type, int at)
{
    struct sym *old = name->sym;
    if (old && old->depth == depth && old->kind == S_TYPEDEF && same_type(old->type, type)) {
        return;
    }
    declare(name, S_TYPEDEF, type, at);
}

/* The meaning of a name outside of all functions. */
static struct sym *global_of(struct name *name)
{
    struct sym *s = name->sym;
    while (s && s->depth) {
        s = s->outer;
    }
    return s;
}

static struct sym *new_global(struct name *name, int kind, struct type *type, int at, int is_static)
{
    int inner = depth;
    struct sym *hidden = inner ? name->sym : NULL;
    struct sym *s;
    struct sym *last = hidden;
    depth = 0;
    if (hidden) {
        /* Declared inside of a function: it goes below everything the name means there. */
        while (last->outer && last->outer->depth) {
            last = last->outer;
        }
        if (last->depth == 0) {
            hidden = NULL;
        } else {
            name->sym = last->outer;
        }
    }
    s = declare(name, kind, type, at);
    depth = inner;
    if (hidden) {
        last->outer = s;
        name->sym = hidden;
    }
    s->is_static = is_static;
    if (is_static) {
        s->label = private_label(name->text, "");
    } else {
        s->label = name->text;
        name->labelled = 1;
    }
    s->next = globals;
    globals = s;
    return s;
}

/* A declaration inside of a function names something outside, even when a local variable has that name around it. */
static void show_global(struct sym *s, int at)
{
    if (s->name->sym != s) {
        struct sym *here = declare(s->name, s->kind, s->type, at);
        here->label = s->label;
        s->used = 1;
    }
}

static struct sym *declare_function(struct name *name, struct type *type, int at, int is_static)
{
    struct sym *old = global_of(name);
    if (old) {
        if (old->kind == S_FUNCTION && same_type(old->type, type)) {
            if (old->type->open && !type->open) {
                old->type = type;
            }
            return old;
        }
        if (old->kind == S_FUNCTION) {
            error(at, "'%s' was declared in line %d%s as '%s', now as '%s'", name->text, LINE_OF(old->at),
                  other_file(old->at, at), show_declaration(old->type, name->text), show_declaration(type, name->text));
        } else {
            error(at, "'%s' is already declared in line %d", name->text, LINE_OF(old->at));
            old->defined = 0;
        }
        old->type = type;
        old->kind = S_FUNCTION;
        old->label = name->text;
        return old;
    }
    return new_global(name, S_FUNCTION, type, at, is_static);
}

static struct sym *declare_global(struct name *name, struct type *type, int at, struct specifiers *specifiers)
{
    struct sym *s = global_of(name);
    if (type->kind == Y_VOID) {
        error(at, "a variable cannot be void");
        type = &type_int;
    }
    if (s) {
        if (s->kind != S_GLOBAL || !same_type(s->type, type)) {
            error(at, "'%s' is already declared in line %d%s%s%s%s", name->text, LINE_OF(s->at), other_file(s->at, at),
                  s->kind == S_GLOBAL ? " as '" : "", s->kind == S_GLOBAL ? show(s->type) : "", s->kind == S_GLOBAL ? "'" : "");
            return s;
        }
        if (s->type->kind == Y_ARRAY && s->type->length < 0) {
            s->type = type;
        }
    } else {
        s = new_global(name, S_GLOBAL, type, at, specifiers->is_static);
    }
    if (accept('=')) {
        if (s->first) {
            error(at, "'%s' already has a value from line %d", name->text, LINE_OF(s->at));
        }
        s->first = parse_first(s, 1);
        s->defined = 1;
    } else if (!specifiers->is_extern) {
        s->defined = 1;
    }
    return s;
}

/* After an error outside of functions: continue behind the next ; or closing brace of this declaration. */
static void skip_declaration(void)
{
    int braces = 0;
    while (depth) {
        close_scope(previous);
    }
    function = NULL;
    unchecked = 0;
    excuse_unfinished();
    while (tk.kind != T_END) {
        if (tk.kind == '{') {
            braces++;
        } else if (tk.kind == '}') {
            if (--braces <= 0) {
                advance();
                accept(';');
                return;
            }
        } else if (tk.kind == ';' && braces == 0) {
            advance();
            return;
        }
        advance();
    }
}

static void parse_top(void)
{
    struct specifiers specifiers;
    if (accept(';')) {
        return;
    }
    if (AT_NAME(K_ASM)) {
        put("\t.text\n");
        put(parse_asm());
        put("\n");
        return;
    }
    parse_specifiers(&specifiers);
    if (accept(';')) {
        return;
    }
    do {
        struct name *name = NULL;
        struct type *type;
        int at = tk.at;
        type = parse_declarator(specifiers.type, &name, &at);
        if (name == NULL) {
            fail("a name was expected, found %s", describe());
        }
        if (specifiers.is_typedef) {
            declare_typedef(name, type, at);
        } else if (type->kind == Y_FUNCTION) {
            struct sym *s = declare_function(name, type, at, specifiers.is_static);
            if (tk.kind == '{') {
                if (s->defined) {
                    error(at, "function '%s' is defined twice", name->text);
                }
                s->at = at;
                parse_body(s, type->members);
                return;
            }
            if (at_type(&tk)) {
                fail("write the parameter types inside the parentheses: int f(int a, char *b)");
            }
        } else {
            declare_global(name, type, at, &specifiers);
        }
    } while (accept(','));
    expect(';', "after the declaration");
}

void parse_file(void)
{
    jmp_buf again;
    recover = &again;
    if (setjmp(again)) {
        recover = &again;
        skip_declaration();
    }
    while (tk.kind != T_END) {
        parse_top();
        report_wrong();
        release();
    }
    if (function_off && want_checks) {
        warn(function_off, "no function follows this #pragma bounds off function");
    }
    globals = reversed(globals);
    for (struct sym *s = globals; s; s = s->next) {
        if (s->kind == S_GLOBAL && s->defined && !is_complete(s->type)) {
            error(s->at, "the size of '%s' is not known", s->name->text);
        }
        if (s->kind == S_FUNCTION && s->is_static && !s->defined && s->used) {
            error(s->at, "static function '%s' is used but never defined", s->name->text);
        }
    }
}

/* A static variable of a function is a global that only the function can name. */
static void declare_static(struct name *name, struct type *type, int at)
{
    char *label = private_label(function->label, name->text);
    struct sym *s = declare(name, S_GLOBAL, type, at);
    s->label = label;
    s->defined = 1;
    s->next = globals;
    globals = s;
    if (accept('=')) {
        s->first = parse_first(s, 1);
    }
    if (!is_complete(s->type)) {
        error(at, "the size of '%s' is not known", name->text);
        s->type = &type_int;
    }
}

void parse_local(void)
{
    struct specifiers specifiers;
    parse_specifiers(&specifiers);
    if (accept(';')) {
        return;
    }
    do {
        struct name *name = NULL;
        struct type *type;
        struct sym *s;
        struct state *x;
        int at = tk.at;
        type = parse_declarator(specifiers.type, &name, &at);
        if (name == NULL) {
            fail("a name was expected, found %s", describe());
        }
        if (specifiers.is_typedef) {
            declare_typedef(name, type, at);
            continue;
        }
        if (type->kind == Y_FUNCTION) {
            show_global(declare_function(name, type, at, specifiers.is_static), at);
            continue;
        }
        if (specifiers.is_extern) {
            show_global(declare_global(name, type, at, &specifiers), at);
            continue;
        }
        if (type->kind == Y_VOID) {
            error(at, "a variable cannot be void");
            type = &type_int;
        }
        if (specifiers.is_static) {
            declare_static(name, type, at);
            continue;
        }
        s = declare(name, S_LOCAL, type, at);
        s->next = locals;
        locals = s;
        if (accept('=')) {
            struct value *first = parse_first(s, 0);
            x = add_state(X_DECLARE, at);
            nodes += 4;                /* clearing or copying it takes some code */
            x->sym = s;
            s->first = first;
            s->weight += weight;
            if (!IS_SCALAR(s->type) && size_of(s->type) > 6) {
                function_calls = 1;    /* a loop that needs all registers */
            }
        } else if (want_notes) {
            x = add_state(X_DECLARE, at);
            x->sym = s;
            x->value = 1;              /* no code, only a note for the debugger */
        }
        if (!is_complete(s->type)) {
            error(at, "the size of '%s' is not known", name->text);
            s->type = &type_int;
        }
    } while (accept(','));
    expect(';', "after the declaration");
}
