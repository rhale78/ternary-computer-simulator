/* foreign.c - use "FAST.C": functions and structs of C, and C that calls functions of Tercet. cread.c finds out what a file has;
   here it gets a meaning in Tercet. CC translates the file later, and ASM puts both together (TCT.EXE sees to that).

       FAST.C      functions that are written out there and are not static; structs, also those of its headers
       TOOLS.H     functions that are only announced; ASM finds them in the library
       ADD.ASM     a comment with the first line as C has it:   ; int add3(int a, int b, int c);

   A struct is a type whose values are addresses, as with objects: of a block that Tercet has made, or of any other memory. Its
   fields lie as C has them. A function that a file in C announces and that Tercet has is called from there by its name. */
#include "tct.h"
#include "foreign.h"

/* What a field is: slot of its symbol. Its offset is in number. */
enum { FIELD_NONE, FIELD_WORD, FIELD_TRYTE, FIELD_TEXT, FIELD_POINTER, FIELD_INSIDE, FIELD_ARRAY };

/* From where to where a value goes; it says what Tercet makes of a type. */
enum { TO_C, FROM_C, RESULT, BACK };   /* an argument, one that C gives, what C returns, what C gets back */

static struct type *type_of(struct ctype *t, int way);

/* --- files --- */

static int load_file(struct cfile *f)
{
    f->file = read_source(f->path, f->path);
    if (f->file < 0) {
        return 0;
    }
    if (strcmp(path_extension(f->path), ".ASM") == 0) {
        read_assembly(f);
    } else {
        read_c(f);
    }
    return 1;
}

/* from: the file that includes it, or NULL. system: from the library, and only read when a struct is missing. NULL: it is not there. */
struct cfile *add_cfile(const char *name, struct cfile *from, int system)
{
    char path[2 * PATH_MAX];
    struct cfile **last = &cfiles;
    struct cfile *f;
    strcpy(path, system ? "C:\\LIB\\" : "");
    if (!system && !strchr(name, ':') && name[0] != '\\') {
        path_folder(from ? from->path : file_name[0], path);
    }
    strlcat(path, name, PATH_MAX);
    strupr(path);
    while (*last) {
        if (strcmp((*last)->path, path) == 0) {
            return *last;
        }
        last = &(*last)->next;
    }
    f = get(sizeof(struct cfile) + strlen(path));
    strcpy(f->path, path);
    f->file = -1;
    f->system = system;
    f->from = from;
    *last = f;
    if (!system && !load_file(f)) {
        *last = NULL;
        return strncmp(path, "C:\\LIB\\", 7) == 0 ? NULL : add_cfile(path_name(path), from, 1);
    }
    return f;
}

/* Something is not known: perhaps a header of the library has it. */
static int load_headers(void)
{
    int any = 0;
    for (struct cfile *f = cfiles; f; f = f->next) {
        if (f->file == -1) {
            f->file = -2;                      /* also when it is not there: CC will say so */
            any |= load_file(f);
        }
    }
    return any;
}

void use_foreign(const char *given_name, int at)
{
    char name[PATH_MAX];
    const char *kind;
    struct cfile *f;
    int header;
    strlcpy(name, given_name, sizeof(name));
    strupr(name);
    kind = path_extension(name);
    header = strcmp(kind, ".H") == 0;
    if (strcmp(kind, ".C") != 0 && !header && strcmp(kind, ".ASM") != 0) {
        error(at, "'use' takes a file with .C, .H or .ASM, or the name of a module without quotes");
        return;
    }
    f = add_cfile(name, NULL, 0);
    if (f && f->file == -1 && !load_file(f)) {
        f = NULL;
    }
    if (f == NULL) {
        error(at, "there is no %s beside the program or in C:\\LIB", name);
        return;
    }
    if (f->given) {
        return;
    }
    f->given = 1;
    for (struct cfunction *c = cfunctions; c; c = c->next) {
        struct name *n = name_of(c->type.name);
        struct node *tree;
        struct sym *s;
        if (FILE_OF(c->at) != f->file || c->written_out == header) {
            continue;
        }
        tree = get(sizeof(struct node));
        tree->kind = N_FUN;
        tree->at = c->at;
        tree->name = n;
        tree->value = (int)c;
        if (!header) {
            declare(S_FOREIGN, n, c->at)->tree = tree;
        } else if (n->foreign == NULL) {
            s = get(sizeof(struct sym));
            s->kind = S_FOREIGN;
            s->name = n;
            s->at = c->at;
            s->constant = 1;
            s->tree = tree;
            n->foreign = s;
        }
    }
}

/* TCT /S FAST.TCT must not write over the FAST.C that belongs to it. */
int is_foreign_file(const char *path)
{
    char full[PATH_MAX];
    char other[PATH_MAX];
    path_full(full, path);
    for (struct cfile *f = cfiles; f; f = f->next) {
        path_full(other, f->path);
        if (stricmp(full, other) == 0) {
            return 1;
        }
    }
    return 0;
}

void put_foreign_files(int handle)
{
    for (struct cfile *f = cfiles; f; f = f->next) {
        if (f->given && strcmp(path_extension(f->path), ".H") != 0) {
            dos_write(handle, "/* with ", 8);
            dos_write(handle, f->path, strlen(f->path));
            dos_write(handle, " */\n", 4);
        }
    }
}

int with_foreign(void)
{
    for (struct cfile *f = cfiles; f; f = f->next) {
        if (f->given) {
            return 1;
        }
    }
    return 0;
}

/* --- structs --- */

static int size_of(struct ctype *t);

/* Fields, offsets and size. Once. */
static void lay_out(struct shape *s)
{
    int offset = 0;
    char *p = s->from;
    if (s->size || s->why) {
        return;
    }
    if (s->from == NULL) {
        load_headers();
        p = s->from;
    }
    if (p == NULL) {
        s->why = "it is not written out in the files that are used";
        return;
    }
    if (s->busy) {
        s->why = "it has itself inside";
        return;
    }
    s->busy = 1;
    while ((p = skip_blanks(p, s->end)) < s->end) {
        struct ctype base;
        char *end = p;
        int depth = 0;
        while (end < s->end && (*end != ';' || depth)) {
            depth += (*end == '{') - (*end == '}');
            end++;
        }
        p = read_base(p, end, &base, s->file);
        for (;;) {
            struct ctype t = base;
            char *from = p;
            struct sym *x = get(sizeof(struct sym));
            int size;
            p = read_name(p, end, &t, s->file);
            size = size_of(&t);
            if (size == 0 || t.name[0] == 0) {
                char *why = get(120);
                strcpy(why, "Tercet does not know how large '");
                strlcat(why, t.name[0] ? t.name : copy_text(from, p - from < 40 ? p - from : 40), 90);
                strcat(why, "' in it is");
                s->why = why;
                return;
            }
            x->kind = S_FIELD;
            x->name = name_of(t.name);
            x->at = AT(s->file, 1);
            x->class = s->class;
            x->tree = get(sizeof(struct node));
            x->tree->kind = N_FIELD;
            x->tree->value = size;
            x->number = s->is_union ? 0 : offset;
            if (t.count > 0) {
                t.stars++;
                x->type = type_of(&t, FROM_C);
                t.stars--;
                x->slot = x->type && x->type->kind == T_POINTER ? FIELD_ARRAY : FIELD_NONE;
                if (t.base == C_CHAR && t.stars == 0) {
                    x->type = pointer_to(&t_tryte);
                    x->slot = FIELD_ARRAY;
                }
                x->constant = 1;
            } else if (t.base == C_STRUCTURE && t.stars == 0) {
                x->type = object_of(shape_class(t.shape));
                x->slot = FIELD_INSIDE;
                x->constant = 1;
            } else {
                t.constant = 0;
                x->type = type_of(&t, RESULT);
                x->slot = x->type == NULL || x->type == &t_none ? FIELD_NONE : t.stars == 0 ? size == 2 ? FIELD_WORD : FIELD_TRYTE
                    : t.base == C_CHAR ? FIELD_TEXT : t.base == C_STRUCTURE ? FIELD_WORD : FIELD_POINTER;
            }
            if (x->slot == FIELD_NONE) {
                x->type = &t_error;
                x->constant = 1;
                x->tree->text = copy_text(t.name, strlen(t.name));
            }
            if (s->class->last) {
                s->class->last->below = x;
            } else {
                s->class->members = x;
            }
            s->class->last = x;
            if (s->is_union) {
                offset = size > offset ? size : offset;
            } else {
                offset += size;
            }
            if (p == end || *p != ',') {
                break;
            }
            p++;
        }
        p = end + 1;
    }
    s->busy = 0;
    s->size = offset;
    if (offset == 0) {
        s->why = "there is nothing in it";
    }
}

static int size_of(struct ctype *t)
{
    int size = t->stars || t->base == C_FUNCTION ? 2 : t->base == C_INT || t->base == C_FLOAT ? 2 : t->base == C_CHAR || t->base == C_TRIT ? 1 : 0;
    if (size == 0 && t->base == C_STRUCTURE) {
        shape_class(t->shape);
        lay_out(t->shape);
        size = t->shape->size;
    }
    return t->count < 0 ? 0 : t->count ? t->count * size : size;
}

/* The class of a struct. Its fields are looked at when somebody wants them: a struct can have pointers to itself. */
struct class *shape_class(struct shape *s)
{
    if (s->class == NULL) {
        struct class *c = s->class = get(sizeof(struct class));
        c->kind = C_STRUCT;
        c->name = name_of(s->name);
        c->state = 2;
        c->tree = get(sizeof(struct node));
        c->tree->kind = N_CLASS;
        c->tree->value = (int)s;
        c->sym = get(sizeof(struct sym));
        c->sym->kind = S_CLASS;
        c->sym->name = c->name;
        c->sym->class = c;
        c->sym->at = AT(s->file, 1);
        c->sym->constant = 1;
    }
    return s->class;
}

#define SHAPE(c) ((struct shape *)(c)->tree->value)

/* A name that nothing in the program has: a struct of C, or the name that a typedef gave it? */
struct sym *foreign_class(struct name *name)
{
    if (!with_foreign()) {
        return NULL;
    }
    do {
        struct ctype t;
        for (struct shape *s = shapes; s; s = s->next) {
            if (s->from && strcmp(s->name, name->text) == 0) {
                return shape_class(s)->sym;
            }
        }
        read_base(name->text, name->text + name->length, &t, 0);
        if (t.base == C_STRUCTURE && t.stars == 0 && name->length < MOST_WORD) {
            return shape_class(t.shape)->sym;
        }
    } while (load_headers());
    return NULL;
}

/* 0 after a message */
int struct_is_known(struct class *c, int at)
{
    lay_out(SHAPE(c));
    if (SHAPE(c)->why) {
        error(at, "the struct %n cannot be used here: %s", c->name, SHAPE(c)->why);
        return 0;
    }
    return 1;
}

/* What stands in the brackets of point(x: 3, y: 4). Everything may be left out. */
struct node *struct_params(struct class *c, struct types **types)
{
    struct node *params = NULL;
    struct node **last = &params;
    *types = NULL;
    for (struct sym *s = c->members; s; s = s->below) {
        if (!s->constant) {
            struct node *p = get(sizeof(struct node));
            struct type *t = real_type(s->type);
            p->kind = N_PARAM;
            p->name = s->name;
            p->b = get(sizeof(struct node));
            p->b->kind = t->kind == T_MAYBE ? N_NOTHING : t->kind == T_REAL ? N_REAL : N_INT;
            *last = p;
            last = &p->next;
            *types = types_add(*types, t);
        }
    }
    return params;
}

/* --- types --- */

static struct type *function_type(struct ctype *f)
{
    struct type *t = type_new(T_FN, NULL, type_of(f->result, BACK));
    if (t->b == NULL) {
        return NULL;
    }
    for (struct ctype *p = f->params; p; p = p->next) {
        struct type *one = type_of(p, FROM_C);
        if (one == NULL || one == &t_none) {
            return NULL;
        }
        t->list = types_add(t->list, one);
    }
    return t;
}

/* NULL: Tercet has nothing for it. What C gives as an argument is not NULL, or it is an error; elsewhere it is nothing. */
static struct type *type_of(struct ctype *t, int way)
{
    struct type *shown;
    if (t->base == C_FUNCTION) {
        shown = way == TO_C ? function_type(t) : NULL;
        return shown ? maybe_of(shown) : NULL;
    }
    if (t->stars == 0) {
        switch (t->base) {
        case C_INT: return &t_int;
        case C_CHAR: return &t_tryte;
        case C_TRIT: return &t_trit;
        case C_FLOAT: return &t_real;
        case C_VOID: return way == RESULT || way == BACK ? &t_none : NULL;
        }
        return NULL;
    }
    if (t->stars > 1) {
        return NULL;
    }
    switch (t->base) {
    case C_CHAR:
        if (way == RESULT) {
            return maybe_of(&t_text);
        }
        if (t->constant || way == BACK) {
            return &t_text;
        }
        shown = pointer_to(&t_tryte);
        break;
    case C_VOID:                           /* any memory: trytes */
        shown = pointer_to(&t_tryte);
        break;
    case C_INT: shown = pointer_to(&t_int); break;
    case C_FLOAT: shown = pointer_to(&t_real); break;
    case C_STRUCTURE: shown = object_of(shape_class(t->shape)); break;
    default: return NULL;
    }
    return way == FROM_C ? shown : maybe_of(shown);
}

/* The parameters of a function as a tree, with their types in it: a = N_T_GIVEN. NULL in *why, or what does not go. */
static struct node *params_of(struct cfunction *f, int way, char **why)
{
    struct node *params = NULL;
    struct node **last = &params;
    int count = 0;
    *why = NULL;
    for (struct ctype *p = f->type.params; p; p = p->next) {
        struct node *n = get(sizeof(struct node));
        char name[MOST_WORD];
        struct type *t = type_of(p, way);
        count++;
        strcpy(name, p->name);
        if (name[0] == 0) {
            sprintf(name, "argument %d", count);
        }
        if (t == NULL && *why == NULL) {
            *why = p->said;
        }
        n->kind = N_PARAM;
        n->at = f->at;
        n->name = name_of(name);
        n->a = get(sizeof(struct node));
        n->a->kind = N_T_GIVEN;
        n->a->at = f->at;
        n->a->type = t ? t : &t_error;
        *last = n;
        last = &n->next;
    }
    return params;
}

/* The first call of it. tree: a = parameters, c = result, text = what Tercet has nothing for */
static void prepare(struct sym *s)
{
    struct node *tree = s->tree;
    struct cfunction *f = (struct cfunction *)tree->value;
    struct type *result;
    if (tree->c) {
        return;
    }
    tree->a = params_of(f, TO_C, &tree->text);
    result = type_of(f->type.result, RESULT);
    if (result == NULL) {
        tree->text = f->type.result->said;
    }
    tree->c = get(sizeof(struct node));
    tree->c->kind = N_T_GIVEN;
    tree->c->type = result ? result : &t_error;
}

/* --- calls --- */

static struct type *behind_maybe(struct type *t)
{
    t = real_type(t);
    return t->kind == T_MAYBE ? real_type(t->a) : t;
}

/* An event or an object where C wants a struct: a new struct that gets what has the same name. */
static int copied_into(struct node **p, struct class *c)
{
    struct node *from = *p;
    struct node *call;
    struct node **last;
    if (from->kind != N_NAME && from->kind != N_SELF) {
        error(from->at, "%t becomes a struct %n here; give it a name first: let e = ...", from->type, c->name);
        return 0;
    }
    if (!struct_is_known(c, from->at)) {
        return 0;
    }
    call = get(sizeof(struct node));
    call->kind = N_CALL;
    call->at = from->at;
    call->next = from->next;
    call->value = 1;                       /* see call_maker(): the struct is meant, whatever has this name in the program */
    call->a = get(sizeof(struct node));
    call->a->kind = N_NAME;
    call->a->at = from->at;
    call->a->name = c->name;
    call->a->sym = c->sym;
    last = &call->b;
    for (struct sym *s = c->members; s; s = s->below) {
        struct node *named;
        struct node *part;
        struct type *t;
        if (s->constant) {
            continue;
        }
        part = member_of(copy_of(from), s->name, from->at);
        part->a->next = NULL;
        t = check(&part, NULL);
        if (t->kind == T_ERROR) {
            return 0;
        }
        if (t->kind == T_MAYBE && real_type(s->type)->kind != T_MAYBE) {
            struct node *or = get(sizeof(struct node));
            or->kind = N_BINARY;               /* old ?? 0 */
            or->op = K_ELSEWISE;
            or->at = from->at;
            or->a = part;
            or->b = get(sizeof(struct node));
            or->b->kind = real_type(s->type)->kind == T_REAL ? N_REAL : N_INT;
            or->b->at = from->at;
            part = or;
        }
        if (t->kind == T_TRUTH) {
            struct node *number = get(sizeof(struct node));
            number->kind = N_CALL;             /* trit(yes) */
            number->at = from->at;
            number->a = get(sizeof(struct node));
            number->a->kind = N_NAME;
            number->a->at = from->at;
            number->a->name = name_of("trit");
            number->b = part;
            part = number;
        }
        named = get(sizeof(struct node));
        named->kind = N_NAMED;
        named->at = from->at;
        named->name = s->name;
        named->a = part;
        *last = named;
        last = &named->next;
    }
    *p = call;
    return 1;
}

struct type *call_foreign(struct node *n, struct sym *s, struct type *(*wrong)(struct node *n))
{
    const char *file = path_name(file_name[FILE_OF(s->at)]);
    char what[90];
    struct node *p;
    prepare(s);
    if (s->tree->text) {
        error(n->at, "%n in %s cannot be called from here: Tercet has nothing for '%s'", s->name, file, s->tree->text);
        return wrong ? (*wrong)(n) : &t_error;
    }
    if (wrong == NULL) {                   /* it stands there without brackets */
        char text[400];
        char *to = text;
        int letters = 0;
        for (p = s->tree->a; p; p = p->next) {
            letters += p->name->length + 20;
        }
        if (letters > 120) {
            error(n->at, "%n is a function in C and no value; write a function of your own that calls it", s->name);
            return &t_error;
        }
        *to = 0;
        for (p = s->tree->a; p; p = p->next) {
            strcpy(to, p == s->tree->a ? "" : ", ");
            strcat(to, p->name->text);
            strcat(to, ": ");
            to += strlen(to);
            type_text(p->a->type, to, 40);
            to += strlen(to);
        }
        strcpy(to, ") -> ");
        strcat(to, s->name->text);
        strcat(to, "(");
        for (p = s->tree->a; p; p = p->next) {
            strcat(to, p == s->tree->a ? "" : ", ");
            strcat(to, p->name->text);
        }
        error(n->at, "%n is a function in C; as a value write fn(%s)", s->name, text);
        return &t_error;
    }
    if (!arrange(n, s->tree->a, s->name->text)) {
        return (*wrong)(n);
    }
    p = s->tree->a;
    for (struct node *a = n->d; a; a = a->next, p = p->next) {
        struct type *want = p->a->type;
        struct type *t = check(&a->a, want);
        snprintf(what, sizeof(what), "the argument %s", p->name->text);
        if (behind_maybe(want)->kind == T_STRUCT && (t->kind == T_OBJECT || t->kind == T_EVENT)) {
            if (!copied_into(&a->a, behind_maybe(want)->class)) {
                continue;
            }
            check(&a->a, want);
        }
        if (want->kind == T_TEXT && t->kind == T_POINTER && real_type(t->a)->kind == T_TRYTE) {
            continue;                          /* const char * can be any trytes that C only reads */
        }
        convert(&a->a, want, what);
    }
    n->op = CALL_FOREIGN;
    n->sym = s;
    n->effect = 2;
    return real_type(s->tree->c->type);
}

/* --- as C --- */

/* A function of Tercet as C calls it: static int q3(int env, int a1). One for each type. */
struct adapter {
    struct adapter *next;
    struct type *type;
    int number;
};
static struct adapter *adapters;

static void before_c(struct type *t);
static void behind_c(struct type *t, int at);

static void before_tercet(struct type *t)
{
    int maybe;
    t = real_type(t);
    maybe = t->kind == T_MAYBE;
    t = behind_maybe(t);
    if (t->kind == T_TEXT) {
        out("%r(", maybe ? "t_text_from_c" : "t_letters_from_c");
    } else if (t->kind == T_POINTER) {
        out("%r(", "t_pointer_from_c");
    } else if (t->kind == T_STRUCT && !maybe) {
        out("%r(", "t_sure");
    }
}

static void behind_tercet(struct type *t)
{
    int maybe;
    t = real_type(t);
    maybe = t->kind == T_MAYBE;
    t = behind_maybe(t);
    if (t->kind == T_POINTER) {
        out(", %d, %d)", real_type(t->a)->kind == T_TRYTE ? 1 : 2, !maybe);
    } else if (t->kind == T_TEXT || t->kind == T_STRUCT && !maybe) {
        out(")");
    }
}

/* The arguments a1, a2 ... of a function that C calls, as Tercet has them. */
static void put_given(struct types *types)
{
    int i = 0;
    for (; types; types = types->next) {
        out(i++ ? ", " : "");
        before_tercet(types->type);
        out("a%d", i);
        behind_tercet(types->type);
    }
}

static void put_given_names(struct types *types, const char *before)
{
    int i = 0;
    for (; types; types = types->next) {
        out("%sint a%d", before, ++i);
        before = ", ";
    }
}

static int adapter_of(struct type *t)
{
    struct adapter *a;
    struct buffer text = { NULL, 0, 0 };
    struct buffer *kept = to;
    t = real_type(t);
    for (a = adapters; a; a = a->next) {
        if (same(a->type, t)) {
            return a->number;
        }
    }
    a = get(sizeof(struct adapter));
    a->type = t;
    a->number = data_number();
    a->next = adapters;
    adapters = a;
    to = &text;                            /* on its own: the result may need an adapter, too */
    out("static int q%d(int env", a->number);
    put_given_names(t->list, ", ");
    out(")\n{\n    int result;\n    int seen = %r();\n    result = (*(int (**)())env)(env%s", "t_from_c", t->list ? ", " : "");
    put_given(t->list);
    out(");\n    %r(seen);\n    return ", "t_to_c");
    if (real_type(t->b)->kind == T_NONE) {
        out("0");
    } else {
        before_c(t->b);
        out("result");
        behind_c(t->b, 0);
    }
    out(";\n}\n");
    to = &data;
    put_buffer(&text);
    dos_free(text.at);
    to = kept;
    return a->number;
}

static void before_c(struct type *t)
{
    int maybe;
    t = real_type(t);
    maybe = t->kind == T_MAYBE;
    t = behind_maybe(t);
    if (t->kind == T_TEXT) {
        if (maybe) {
            out("%r(", "t_text_for_c");
        } else {
            out("(");
        }
    } else if (t->kind == T_POINTER) {
        out("%r(", real_type(t->a)->kind == T_TRYTE ? "t_trytes_for_c" : "t_words_for_c");
    } else if (t->kind == T_FN) {
        int number = adapter_of(t);
        out("%r((int)q%d, ", "t_fn_for_c", number);
    }
}

static void behind_c(struct type *t, int at)
{
    int maybe;
    int count = 0;
    t = real_type(t);
    maybe = t->kind == T_MAYBE;
    t = behind_maybe(t);
    if (t->kind == T_TEXT) {
        out(maybe ? ")" : " + 2)");        /* the letters stand behind the length, and a 0 behind them */
    } else if (t->kind == T_POINTER) {
        out(", %d)", at);
    } else if (t->kind == T_FN) {
        for (struct types *l = t->list; l; l = l->next) {
            count++;
        }
        out(", %d, %d)", count, at);
    }
}

void put_foreign(struct node *n, struct node **values, int *temps, int count)
{
    struct node *p = n->sym->tree->a;
    before_tercet(n->type);
    out("%r(", n->sym->name->text);
    for (int i = 0; i < count && p; i++, p = p->next) {
        struct type *t = real_type(values[i]->type)->kind == T_POINTER ? values[i]->type : p->a->type;
        out(i ? ", " : "");
        before_c(t);
        put_arg(values[i], temps[i]);
        behind_c(t, n->at);
    }
    out(")");
    behind_tercet(n->type);
}

/* C may have kept any pointer or struct that it ever got, and may change what is there. */
struct sites *sites_of_foreign(struct node *n)
{
    struct sites *l = sites_of_pointers();
    for (struct shape *s = shapes; s; s = s->next) {
        for (struct sym *x = s->class ? s->class->members : NULL; x; x = x->below) {
            l = with_sites(l, x->sites);
        }
    }
    return l;
}

/* --- fields --- */

void put_struct_field(struct node *n)
{
    struct sym *s = n->sym;
    switch (s->slot) {
    case FIELD_WORD: out("*(int *)(%v + %d)", n->a, s->number); return;
    case FIELD_TRYTE: out("*(char *)(%v + %d)", n->a, s->number); return;
    case FIELD_TEXT: out("%r(*(int *)(%v + %d))", "t_text_from_c", n->a, s->number); return;
    case FIELD_POINTER: out("%r(*(int *)(%v + %d), %d, 0)", "t_pointer_from_c", n->a, s->number, real_type(behind_maybe(s->type)->a)->kind == T_TRYTE ? 1 : 2); return;
    case FIELD_INSIDE: out("(%v + %d)", n->a, s->number); return;
    case FIELD_ARRAY: {
        int step = real_type(real_type(s->type)->a)->kind == T_TRYTE ? 1 : 2;
        out("%r(%v + %d, %d, %d)", "t_shows", n->a, s->number, s->tree->value / step, step);
        return;
    }
    }
    error(n->at, "this field is not there yet");
}

/* object: a temporary with the address of the struct */
static void put_into(int object, struct sym *s, struct node *value)
{
    out(s->slot == FIELD_TRYTE ? "*(char *)(t%d + %d) = " : "*(int *)(t%d + %d) = ", object, s->number);
    if (s->slot == FIELD_TEXT || s->slot == FIELD_POINTER) {
        before_c(s->type);
        put_value(value);
        behind_c(s->type, value->at);
    } else {
        put_value(value);
    }
}

void put_struct_store(struct node *target, struct node *value)
{
    int x = temporary();
    out("t%d = %v, ", x, target->a);
    put_into(x, target->sym, value);
}

/* point(x: 3): the arguments stand in the order of the fields that can be set. */
void put_new_struct(struct node *n)
{
    struct class *c = n->sym->class;
    struct node *a = n->d;
    int x = temporary();
    int count = 0;
    int first;
    for (struct node *one = n->d; one; one = one->next) {
        count++;
    }
    first = count ? temporary() : 0;
    for (int i = 1; i < count; i++) {
        temporary();
    }
    out("(");
    for (int i = 0; a; a = a->next, i++) {    /* all values first: they may make other structs, and the order counts */
        out("t%d = %v, ", first + i, a->a);
    }
    out("t%d = %r(%d, %d)", x, "t_struct", SHAPE(c)->size, n->at);
    a = n->d;
    for (struct sym *s = c->members; s; s = s->below) {
        if (!s->constant) {
            struct node value;
            memset(&value, 0, sizeof(value));
            value.kind = N_TEMP;
            value.at = n->at;
            value.type = real_type(s->type);
            value.value = first++;
            out(", ");
            put_into(x, s, &value);
        }
    }
    out(", t%d)", x);
}

/* Where a pointer to this field shows to. */
void put_struct_place(struct node *n)
{
    out("%r(%v + %d, 1, %d)", "t_shows", n->a, n->sym->number, n->sym->slot == FIELD_TRYTE ? 1 : 2);
}

int can_point_to(struct sym *field)
{
    return field->slot == FIELD_WORD || field->slot == FIELD_TRYTE;
}

/* For printing and comparing: offset, what it is, size of an array or the type; what 0 ends it. */
void put_struct_parts(struct class *c)
{
    lay_out(SHAPE(c));
    for (struct sym *s = c->members; s; s = s->below) {
        struct type *t = real_type(s->type);
        int is_address = s->slot == FIELD_WORD && t->kind == T_MAYBE || s->slot == FIELD_POINTER;
        out("%d, %d, ", s->number, is_address ? 7 : s->slot == FIELD_NONE ? 8 : s->slot);
        if (s->slot == FIELD_ARRAY || s->slot == FIELD_NONE) {
            out(s->slot == FIELD_ARRAY && real_type(t->a)->kind == T_TRYTE ? "%d, " : "-%d, ", s->tree->value);
        } else if (is_address || s->slot == FIELD_TEXT) {
            out("0, ");
        } else {
            out("(int)%t, ", t);
        }
    }
    out("0, 0 };\n");
}

/* --- C calls Tercet by name --- */

static struct sym *announced(struct cfunction *c)
{
    struct name *n = name_of(c->type.name);
    for (struct cfile *f = cfiles; f; f = f->next) {
        if (f->file == FILE_OF(c->at) && (f->system || strncmp(f->path, "C:\\LIB\\", 7) == 0)) {
            return NULL;                       /* the library announces its own functions */
        }
    }
    if (c->written_out || n->sym == NULL || n->sym->kind != S_FUN) {
        return NULL;
    }
    for (struct cfunction *d = cfunctions; d != c; d = d->next) {
        if (strcmp(d->type.name, c->type.name) == 0) {
            return NULL;                       /* several files announce it */
        }
    }
    return n->sym;
}

static void does_not_fit(struct cfunction *c, struct sym *s, const char *what)
{
    error(s->at, "%n is announced in line %d of %s, and here %s", s->name, LINE_OF(c->at), path_name(file_name[FILE_OF(c->at)]), what);
}

void check_announced(void)
{
    for (struct cfunction *c = cfunctions; c; c = c->next) {
        struct sym *s = announced(c);
        struct types *types = NULL;
        struct node *params;
        struct node *p;
        struct node *own;
        struct fun *f;
        struct type *result;
        char what[240];
        char *why;
        if (s == NULL) {
            continue;
        }
        params = params_of(c, FROM_C, &why);
        if (why) {
            snprintf(what, sizeof(what), "Tercet has nothing for '%s'", why);
            does_not_fit(c, s, what);
            continue;
        }
        own = s->tree->a;
        for (p = params; p && own; p = p->next, own = own->next) {
            struct type *given = p->a->type;
            struct type *t = own->a ? type_from(own->a) : given;
            if (fits(given, t) != 1 && !(t->kind == T_MAYBE && fits(given, t->a) == 1 && !is_boxed(t) && nothing_of(t) == 0)) {
                char first[60];
                char second[60];
                type_text(t, first, sizeof(first));
                type_text(given, second, sizeof(second));
                snprintf(what, sizeof(what), "the argument %s is %s, not %s", own->name->text, first, second);
                does_not_fit(c, s, what);
                break;
            }
            types = types_add(types, t);
        }
        if (p && own) {
            continue;
        }
        if (p || own) {
            does_not_fit(c, s, "it has another number of arguments");
            continue;
        }
        c->made = f = instance(s, types, s->at);
        result = type_of(c->type.result, BACK);
        if (result == NULL || f->result == NULL || result != &t_none && fits(f->result, result) != 1 && !(result->kind == T_TEXT && f->result->kind == T_MAYBE && real_type(f->result->a)->kind == T_TEXT)) {
            char first[60];
            type_text(f->result ? f->result : &t_error, first, sizeof(first));
            snprintf(what, sizeof(what), "it gives %s, which is not '%s'", first, c->type.result->said);
            does_not_fit(c, s, what);
        }
    }
}

/* int price_of(int a1, int a2) { return f_price_of(...); } */
void put_announced(void)
{
    for (struct cfunction *c = cfunctions; c; c = c->next) {
        struct sym *s = announced(c);
        struct fun *f = c->made;
        if (s == NULL || f == NULL) {
            continue;
        }
        out("int %s(", s->name->text);
        put_given_names(f->args, "");
        out(")\n{\n    int result;\n    int seen = %r();\n    result = %f(", "t_from_c", f);
        put_given(f->args);
        out(");\n    %r(seen);\n    return ", "t_to_c");
        if (real_type(f->result)->kind == T_NONE || type_of(c->type.result, BACK) == &t_none) {
            out("0");
        } else {
            before_c(f->result);
            out("result");
            behind_c(f->result, 0);
        }
        out(";\n}\n\n");
    }
}
