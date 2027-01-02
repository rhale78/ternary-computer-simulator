/* function.c - the functions of BASIC that work with texts and with the machine, and the table of them.
   Each takes its values from the stack and leaves the result there. */
#include "basic.h"
#include <pins.h>

static union cell *f_len(union cell *sp)
{
    struct text *t = sp->text;
    sp->whole = text_length(t);
    text_drop(t);
    return sp;
}

/* count characters of the text from position `from` on (0 is the first) */
static void cut(union cell *cell, int from, int count)
{
    struct text *t = cell->text;
    int length = text_length(t);
    if (from < 0) {
        from = 0;
    }
    if (count < 0 || count > length - from) {
        count = length - from;
    }
    cell->text = count > 0 ? text_from(t->at + from, count) : NULL;
    text_drop(t);
}

static void not_negative(int n)
{
    if (n < 0) {
        fail("A number of characters cannot be negative");
    }
}

static union cell *f_left(union cell *sp)
{
    not_negative(sp->whole);
    sp--;
    cut(sp, 0, sp[1].whole);
    return sp;
}

static union cell *f_right(union cell *sp)
{
    not_negative(sp->whole);
    sp--;
    cut(sp, text_length(sp->text) - sp[1].whole, sp[1].whole);
    return sp;
}

static union cell *f_mid(union cell *sp)
{
    if (sp[-1].whole < 1) {
        fail("The first character has the number 1");
    }
    sp -= 2;
    cut(sp, sp[1].whole - 1, sp[2].whole);
    return sp;
}

union cell *do_chr(union cell *sp)
{
    char c = sp->whole;
    if (sp->whole < 0 || sp->whole > 9841) {
        fail("Characters have the numbers 0 to 9841");
    }
    sp->text = text_from(&c, 1);
    return sp;
}

static union cell *f_asc(union cell *sp)
{
    struct text *t = sp->text;
    if (t == NULL) {
        fail("The text is empty and has no first character");
    }
    sp->whole = t->at[0];
    text_drop(t);
    return sp;
}

/* Like PRINT, STR$ leaves room for the sign: old programs take it off with MID$(STR$(N), 2). */
static union cell *number_text(union cell *sp, char *text)
{
    text[0] = ' ';
    text += text[1] == '-';
    sp->text = text_from(text, strlen(text));
    return sp;
}

union cell *do_text_of_real(union cell *sp)
{
    char text[40];
    real_format(&sp->real, text + 1);
    return number_text(sp, text);
}

union cell *do_text_of_whole(union cell *sp)
{
    char text[20];
    whole_text(sp->whole, text + 1);
    return number_text(sp, text);
}

static union cell *f_val(union cell *sp)
{
    struct text *t = sp->text;
    if (read_number(text_at(t), sp, REAL) == 0) {
        real_from(&sp->real, 0);
    }
    text_drop(t);
    return sp;
}

/* INSTR(start, text, wanted) */
static union cell *f_instr(union cell *sp)
{
    struct text *wanted = sp[0].text;
    struct text *t = sp[-1].text;
    int start = sp[-2].whole;
    char *found = NULL;
    sp -= 2;
    if (start < 1) {
        fail("The first character has the number 1");
    }
    if (start <= text_length(t) + 1) {
        found = strstr(text_at(t) + start - 1, text_at(wanted));
    }
    sp->whole = found ? found - text_at(t) + 1 : 0;
    text_drop(t);
    text_drop(wanted);
    return sp;
}

/* A text of our own that may be changed. */
static struct text *own(struct text *t)
{
    struct text *copy;
    if (t == NULL || t->uses == 1) {
        return t;
    }
    copy = text_from(t->at, t->length);
    text_drop(t);
    return copy;
}

static union cell *f_ucase(union cell *sp)
{
    sp->text = own(sp->text);
    strupr(text_at(sp->text));
    return sp;
}

static union cell *f_lcase(union cell *sp)
{
    sp->text = own(sp->text);
    strlwr(text_at(sp->text));
    return sp;
}

static union cell *f_ltrim(union cell *sp)
{
    cut(sp, strspn(text_at(sp->text), " "), -1);
    return sp;
}

static union cell *f_rtrim(union cell *sp)
{
    int length = text_length(sp->text);
    while (length && sp->text->at[length - 1] == ' ') {
        length--;
    }
    cut(sp, 0, length);
    return sp;
}

static union cell *f_trim(union cell *sp)
{
    return f_ltrim(f_rtrim(sp));
}

/* REPLACE$(text, old, new). A length of 0 only counts. */
static union cell *f_replace(union cell *sp)
{
    struct text *t = sp[-2].text;
    int length = strreplace(NULL, text_at(t), text_at(sp[-1].text), text_at(sp->text), 0);
    struct text *new = length ? text_make(length) : NULL;
    if (new) {
        strreplace(new->at, text_at(t), text_at(sp[-1].text), text_at(sp->text), length + 1);
    }
    text_drop(sp->text);
    text_drop(sp[-1].text);
    text_drop(t);
    sp -= 2;
    sp->text = new;
    return sp;
}

/* Where part n of a text begins, counted from 1, and its length in *count; NULL when there are not so many. */
static char *find_part(char *from, const char *by, int n, int *count)
{
    int skip = strlen(by);
    while (1) {
        char *end = skip ? strstr(from, by) : NULL;
        *count = end ? end - from : strlen(from);
        if (--n == 0) {
            return from;
        }
        if (end == NULL) {
            return NULL;
        }
        from = end + skip;
    }
}

/* PART$(text, separator, n) */
static union cell *f_part(union cell *sp)
{
    int count;
    char *from;
    if (sp->whole < 1) {
        fail("The first part has the number 1");
    }
    sp -= 2;
    from = find_part(text_at(sp->text), text_at(sp[1].text), sp[2].whole, &count);
    if (from) {
        cut(sp, from - text_at(sp->text), count);
    } else {
        text_drop(sp->text);
        sp->text = NULL;
    }
    text_drop(sp[1].text);
    return sp;
}

/* PARTS(text, separator): how many there are */
static union cell *f_parts(union cell *sp)
{
    struct text *t = sp[-1].text;
    char *from = text_at(t);
    char *by = text_at(sp->text);
    int count = 1;
    while (*by && (from = strstr(from, by)) != NULL) {
        from += strlen(by);
        count++;
    }
    text_drop(sp->text);
    text_drop(t);
    (--sp)->whole = count;
    return sp;
}

/* LIKE(text, pattern): 1 or -1 */
static union cell *f_like(union cell *sp)
{
    struct text *t = sp[-1].text;
    int fits = strlike(text_at(t), text_at(sp->text)) ? 1 : -1;
    text_drop(sp->text);
    text_drop(t);
    (--sp)->whole = fits;
    return sp;
}

static struct text *repeat(int count, int c)
{
    struct text *t;
    not_negative(count);
    if (count == 0) {
        return NULL;
    }
    t = text_make(count);
    memset(t->at, c, count);
    return t;
}

static union cell *f_space(union cell *sp)
{
    sp->text = repeat(sp->whole, ' ');
    return sp;
}

static union cell *f_string(union cell *sp)
{
    struct text *t = sp->text;
    int c = text_length(t) ? t->at[0] : ' ';
    text_drop(t);
    sp--;
    sp->text = repeat(sp->whole, c);
    return sp;
}

/* TRIT$(n, width): the trits of n as +, 0 and -, at least `width` of them */
static union cell *f_trits(union cell *sp)
{
    char text[19];
    int width = sp->whole;
    int n = sp[-1].whole;
    int at = 18;
    sp--;
    text[18] = 0;
    if (width > 18) {
        fail("A whole number has 18 trits");
    }
    do {
        text[--at] = __trit(n, 0) ?? '-' : '0' : '+';
        n >>= 1;                       /* cuts the last trit off */
    } while (n || 18 - at < width);
    sp->text = text_from(text + at, 18 - at);
    return sp;
}

static union cell *f_trit(union cell *sp)
{
    int place = sp->whole;
    sp--;
    if (place < 0 || place > 17) {
        fail("The trits of a number have the places 0 to 17");
    }
    sp->whole = __trit(sp->whole, place);
    return sp;
}

static union cell *in_base(union cell *sp, int base)
{
    char text[14];
    itoa(sp->whole, text, base);
    strupr(text);
    sp->text = text_from(text, strlen(text));
    return sp;
}

static union cell *f_hex(union cell *sp)
{
    return in_base(sp, 16);
}

static union cell *f_oct(union cell *sp)
{
    return in_base(sp, 8);
}

static union cell *f_base27(union cell *sp)
{
    char text[14];
    sprintf(text, "%z", sp->whole);
    sp->text = text_from(text, strlen(text));
    return sp;
}

/* Keys without a character give CHR$(0) and their code, as in the BASICs of the time. */
static union cell *f_inkey(union cell *sp)
{
    int key = read_key(0);
    char text[2];
    sp++;
    text[0] = KEY_CHAR(key);
    text[1] = KEY_CODE(key);
    sp->text = key == 0 ? NULL : text[0] ? text_from(text, 1) : text_from(text, 2);
    return sp;
}

/* --- the clock: DATE$ = and TIME$ = set that of the whole system --- */

/* "12-26-2026", "12/26/26", and as DATE$ shows it: "2026-12-26" */
union cell *do_set_date(union cell *sp)
{
    struct datetime t;
    dos_gettime(&t);
    if (!date_read(text_at(sp->text), &t) || dos_settime(&t) < 0) {
        fail("Illegal function call: DATE$ takes a date such as 12-26-2026, from 1980 to 2099");
    }
    text_drop(sp->text);
    return sp - 1;
}

/* "13", "13:45" or "13:45:00" */
union cell *do_set_time(union cell *sp)
{
    struct datetime t;
    dos_gettime(&t);
    if (!time_read(text_at(sp->text), &t) || dos_settime(&t) < 0) {
        fail("Illegal function call: TIME$ takes a time such as 13:45:00");
    }
    text_drop(sp->text);
    return sp - 1;
}

static union cell *f_date(union cell *sp)
{
    struct datetime t;
    char text[24];
    dos_gettime(&t);
    sprintf(text, "%04d-%02d-%02d", t.year, t.month, t.day);
    (++sp)->text = text_from(text, 10);
    return sp;
}

static union cell *f_time(union cell *sp)
{
    struct datetime t;
    char text[24];
    dos_gettime(&t);
    sprintf(text, "%02d:%02d:%02d", t.hour, t.minute, t.second);
    (++sp)->text = text_from(text, 8);
    return sp;
}

static union cell *f_peek(union cell *sp)
{
    sp->whole = *(char *)sp->whole;
    return sp;
}

static union cell *f_inp(union cell *sp)
{
    sp->whole = __in(sp->whole);
    return sp;
}

/* MOUSE(0) and MOUSE(1): where it is, counted as LOCATE or PSET do. MOUSE(2): the buttons, 1 is the left one. */
static union cell *f_mouse(union cell *sp)
{
    struct mouse m;
    out_flush();
    dos_mouse(&m);
    switch (sp->whole) {
    case 0:
        sp->whole = graphics ? m.px : m.col + 1;
        break;
    case 1:
        sp->whole = graphics ? m.py : m.row + 1;
        break;
    default:
        sp->whole = m.buttons;
    }
    return sp;
}

/* HELD(37): 1 while the key with this code is down, otherwise -1 */
static union cell *f_held(union cell *sp)
{
    int held = dos_held(sp->whole);
    if (held < 0) {
        fail("Keys have the codes 0 to 242");
    }
    out_flush();
    sp->whole = held ? 1 : -1;
    return sp;
}

/* STICK(0 to 3) and STRIG(0 to 4): a gamepad on bank B of the header J10, -1, 0 or 1 */
static union cell *read_pad(union cell *sp, int first, int last)
{
    if (sp->whole < 0 || sp->whole > last) {
        fail(last == 3 ? "STICK takes 0 to 3" : "STRIG takes 0 to 4");
    }
    sp->whole = pin_read(PIN_B(first + sp->whole));
    return sp;
}

static union cell *f_stick(union cell *sp)
{
    out_flush();
    return read_pad(sp, 0, 3);
}

static union cell *f_strig(union cell *sp)
{
    out_flush();
    return read_pad(sp, 4, 4);
}

/* POS or POS(0); the value means nothing */
static union cell *f_pos(union cell *sp)
{
    sp->whole = column + 1;
    return sp;
}

/* The row of the cursor, from 1 */
static union cell *f_csrlin(union cell *sp)
{
    struct coninfo info;
    out_flush();
    dos_consize(&info);
    (++sp)->whole = graphics ? picture_row() : info.row + 1;
    return sp;
}

static struct array *bound(union cell *sp)
{
    struct array *a = sp[-1].array;
    if (sp->whole < 1 || sp->whole > a->dims) {
        failf("This array has %d %s", a->dims, a->dims == 1 ? "index" : "indices");
    }
    return a;
}

static union cell *f_lbound(union cell *sp)
{
    struct array *a = bound(sp);
    sp[-1].whole = a->low[sp->whole - 1];
    return sp - 1;
}

static union cell *f_ubound(union cell *sp)
{
    struct array *a = bound(sp);
    sp[-1].whole = a->low[sp->whole - 1] + a->count[sp->whole - 1] - 1;
    return sp - 1;
}

static union cell *f_err(union cell *sp)
{
    (++sp)->whole = error_code;
    return sp;
}

static union cell *f_erl(union cell *sp)
{
    (++sp)->whole = error_line;
    return sp;
}

/* Statements that need no file of their own */

union cell *do_poke(union cell *sp)
{
    if (sp->whole > 9841 || sp->whole < -9841) {
        fail("A tryte holds -9841 to 9841");
    }
    *(char *)sp[-1].whole = sp->whole;
    return sp - 2;
}

union cell *do_out(union cell *sp)
{
    __out(sp[-1].whole, sp->whole);
    return sp - 2;
}

union cell *do_tron(union cell *sp)
{
    trace_on = 1;
    return sp;
}

union cell *do_troff(union cell *sp)
{
    trace_on = 0;
    return sp;
}

/* Exchanges two values on the stack. */
union cell *do_swap(union cell *sp)
{
    union cell kept;
    kept = *sp;
    *sp = sp[-1];
    sp[-1] = kept;
    return sp;
}

/* SWAP: two addresses and the type */
union cell *do_exchange(union cell *sp)
{
    int *a = (int *)sp[-2].place;
    int *b = (int *)sp[-1].place;
    for (int i = sp->whole == REAL ? 2 : 1; i > 0; i--) {
        int kept = *a;
        *a++ = *b;
        *b++ = kept;
    }
    return sp - 3;
}

const struct function functions[] = {
    { "ASC", "t", WHOLE, f_asc, NULL },
    { "BASE27$", "w", TEXT, f_base27, NULL },
    { "CHR$", "w", TEXT, do_chr, NULL },
    { "COMMAND$", "", TEXT, do_command_words, NULL },
    { "CSRLIN", "", WHOLE, f_csrlin, NULL },
    { "DATE$", "", TEXT, f_date, NULL },
    { "ENVIRON$", "x", TEXT, do_environ_value, do_environ_number },
    { "EOF", "w", WHOLE, do_eof, NULL },
    { "ERL", "", WHOLE, f_erl, NULL },
    { "ERR", "", WHOLE, f_err, NULL },
    { "FRE", "x", WHOLE, do_free_text, do_free },
    { "FREEFILE", "", WHOLE, do_freefile, NULL },
    { "HELD", "w", WHOLE, f_held, NULL },
    { "HEX$", "w", TEXT, f_hex, NULL },
    { "INKEY$", "", TEXT, f_inkey, NULL },
    { "INP", "w", WHOLE, f_inp, NULL },
    { "INPUT$", "w?f", TEXT, do_input_text, NULL },
    { "INSTR", "stt", WHOLE, f_instr, NULL },
    { "LBOUND", "", WHOLE, f_lbound, NULL },
    { "LCASE$", "t", TEXT, f_lcase, NULL },
    { "LEFT$", "tw", TEXT, f_left, NULL },
    { "LEN", "t", WHOLE, f_len, NULL },
    { "LIKE", "tt", WHOLE, f_like, NULL },
    { "LOC", "w", WHOLE, do_loc, NULL },
    { "LOF", "w", WHOLE, do_lof, NULL },
    { "LTRIM$", "t", TEXT, f_ltrim, NULL },
    { "MID$", "tw?w", TEXT, f_mid, NULL },
    { "MOUSE", "w", WHOLE, f_mouse, NULL },
    { "OCT$", "w", TEXT, f_oct, NULL },
    { "PART$", "ttw", TEXT, f_part, NULL },
    { "PARTS", "tt", WHOLE, f_parts, NULL },
    { "PEEK", "w", WHOLE, f_peek, NULL },
    { "PLAY", "w", WHOLE, do_play_count, NULL },
    { "POINT", "ww", WHOLE, do_point, NULL },
    { "POS", "?w", WHOLE, f_pos, NULL },
    { "REPLACE$", "ttt", TEXT, f_replace, NULL },
    { "RIGHT$", "tw", TEXT, f_right, NULL },
    { "RTRIM$", "t", TEXT, f_rtrim, NULL },
    { "SEEK", "w", WHOLE, do_place, NULL },
    { "SHELL", "t", WHOLE, do_shell_value, NULL },
    { "SPACE$", "w", TEXT, f_space, NULL },
    { "STICK", "w", WHOLE, f_stick, NULL },
    { "STR$", "n", TEXT, do_text_of_real, do_text_of_whole },
    { "STRIG", "w", WHOLE, f_strig, NULL },
    { "STRING$", "wc", TEXT, f_string, NULL },
    { "TIME$", "", TEXT, f_time, NULL },
    { "TRIM$", "t", TEXT, f_trim, NULL },
    { "TRIT", "ww", WHOLE, f_trit, NULL },
    { "TRIT$", "w?w", TEXT, f_trits, NULL },
    { "UBOUND", "", WHOLE, f_ubound, NULL },
    { "UCASE$", "t", TEXT, f_ucase, NULL },
    { "VAL", "t", REAL, f_val, NULL },
    { "VARPTR$", "t", TEXT, do_text_place, NULL },
    { NULL, NULL, 0, NULL, NULL }
};
