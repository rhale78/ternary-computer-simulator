/* calc.c - the calculator. A number is a whole number of at most eight digits and the place of its point, so 0.1 is
   exactly 0.1. A quotient such as 1/3 is also kept as a fraction, so 1/3*3 is 1. Below the decimal form stands the same number in balanced ternary, where T is minus one. */
#include "win.h"

#define MOST   99999999                /* eight digits */
#define DIGITS 8

struct number {
    int digits, point;                 /* digits / 10^point, what the display shows */
    int top, bottom;                   /* the same number exactly, or bottom is 0: then the digits are all there is */
};

enum { K_CLEAR = 100, K_BACK, K_SIGN, K_POINT, K_T, K_EQUALS, K_DECIMAL, K_TERNARY, K_COPY, K_PASTE };

/* The keys: digits are their own number, + - * / the character */
struct key { char *text; int id; };
static const struct key keys[] = {
    { "C", K_CLEAR }, { "Back", K_BACK }, { "+/-", K_SIGN }, { "\u{F7}", '/' },
    { "7", '7' }, { "8", '8' }, { "9", '9' }, { "\u{D7}", '*' },
    { "4", '4' }, { "5", '5' }, { "6", '6' }, { "\u{2212}", '-' },
    { "1", '1' }, { "2", '2' }, { "3", '3' }, { "+", '+' },
    { "0", '0' }, { "T", K_T }, { ".", K_POINT }, { "=", K_EQUALS },
};
#define KEYS_COUNT (sizeof(keys) / sizeof(struct key))

static const struct entry edit_entries[] = {
    { "&Copy", "Ctrl+C", KEYS('C', MOD_CTRL), K_COPY },
    { "&Paste", "Ctrl+V", KEYS('V', MOD_CTRL), K_PASTE },
    { NULL, NULL, 0, 0 }
};
static const struct menu menus[] = { { "&Edit", edit_entries }, { NULL, NULL } };

static struct window *window;
static struct control controls[2 + KEYS_COUNT];
static struct number total;            /* waits for the second number */
static struct number entry;            /* on the display */
static int operation;                  /* that waits with it, or 0 */
static int typing;                     /* digits go on with `entry`; else they begin a new number */
static int pointed;                    /* the point was typed */
static int ternary;                    /* the digits typed are trits */
static const char *trouble;            /* instead of a number */

/* --- arithmetic ------------------------------------------------------------------------------------------------------- */

/* Takes the zeros behind the point away. */
static void shorten(struct number *n)
{
    while (n->point > 0 && n->digits % 10 == 0) {
        n->digits /= 10;
        n->point--;
    }
}

/* Divides by ten and rounds: a five goes away from zero. */
static int tenth(int digits)
{
    return (digits + (digits < 0 ? -5 : 5)) / 10;
}

/* Each of these three puts its result into a. */
static void add(struct number *a, const struct number *with)
{
    struct number b = *with;
    while (a->point != b.point) {      /* the same place of the point; when there is no room the last digit goes */
        struct number *less = a->point < b.point ? a : &b;
        struct number *more = a->point < b.point ? &b : a;
        if (abs(less->digits) <= MOST / 10) {
            less->digits *= 10;
            less->point++;
        } else {
            more->digits = tenth(more->digits);
            more->point--;
        }
    }
    if (a->digits < 0 == b.digits < 0 && abs(a->digits) > MOST - abs(b.digits)) {
        if (a->point == 0) {
            trouble = "Too large";
            return;
        }
        a->digits = tenth(a->digits);
        b.digits = tenth(b.digits);
        a->point--;
    }
    a->digits += b.digits;
    shorten(a);
}

/* On paper, but with 1000 instead of 10: three digits at a time, so no step is too large for a word. */
static void multiply(struct number *a, const struct number *b)
{
    int parts[7] = { 0, 0, 0, 0, 0, 0, 0 };
    int minus = a->digits < 0 != b->digits < 0;
    int x = abs(a->digits);
    int point = a->point + b->point;
    for (int i = 0; i < 3; i++) {
        int y = abs(b->digits);
        for (int j = 0; j < 3; j++) {
            parts[i + j] += x % 1000 * (y % 1000);
            y /= 1000;
        }
        x /= 1000;
    }
    for (int i = 0; i < 6; i++) {
        parts[i + 1] += parts[i] / 1000;
        parts[i] %= 1000;
    }
    while (parts[6] || parts[5] || parts[4] || parts[3] || parts[2] > 99) {    /* more than eight digits */
        int carry = 0;
        for (int i = 6; i >= 0; i--) {
            int all = carry * 1000 + parts[i];
            parts[i] = all / 10;
            carry = all % 10;
        }
        parts[0] += carry >= 5;
        point--;
    }
    a->digits = parts[2] * 1000000 + parts[1] * 1000 + parts[0];
    a->point = point;
    if (point < 0 || a->digits > MOST) {
        trouble = "Too large";
    }
    while (a->point >= DIGITS) {       /* very small */
        a->digits = tenth(a->digits);
        a->point--;
    }
    a->digits = minus ? -a->digits : a->digits;
    shorten(a);
}

/* The next digit of a division: how often does b go into ten times the rest? */
static int next_digit(int *rest, int b)
{
    int digit = 0;
    int sum = 0;
    for (int i = 0; i < 10; i++) {
        if (sum >= b - *rest) {
            sum -= b - *rest;
            digit++;
        } else {
            sum += *rest;
        }
    }
    *rest = sum;
    return digit;
}

static void divide(struct number *a, const struct number *b)
{
    int minus = a->digits < 0 != b->digits < 0;
    int by = abs(b->digits);
    int rest;
    if (by == 0) {
        trouble = "Not by zero";
        return;
    }
    rest = abs(a->digits) % by;
    a->digits = abs(a->digits) / by;
    a->point -= b->point;
    while (a->point < 0 || rest && a->point < DIGITS - 1 && a->digits < MOST / 10) {
        if (a->digits >= MOST / 10) {
            trouble = "Too large";
            return;
        }
        a->digits = a->digits * 10 + next_digit(&rest, by);
        a->point++;
    }
    a->digits += rest >= by - rest;
    a->digits = minus ? -a->digits : a->digits;
    shorten(a);
}

/* a * b, or 0 with `exact` cleared when that takes more than eight digits */
static int product(int a, int b, int *exact)
{
    if (b && abs(a) > MOST / abs(b)) {
        *exact = 0;
        return 0;
    }
    return a * b;
}

/* Divides both parts of a fraction by all they have in common. The bottom is positive afterwards. */
static void reduce(struct number *n)
{
    int a = abs(n->top);
    int b = abs(n->bottom);
    while (b) {
        int rest = a % b;
        a = b;
        b = rest;
    }
    if (n->bottom < 0) {
        a = -a;
    }
    n->top /= a;
    n->bottom /= a;
}

static void find_fraction(struct number *n)
{
    if (n->bottom == 0) {
        n->top = n->digits;
        n->bottom = 1;
        for (int i = 0; i < n->point; i++) {
            n->bottom *= 10;
        }
        reduce(n);
    }
}

/* total and entry as fractions, with the operation between them. Returns 0 when eight digits are not enough. */
static int combine(struct number *result)
{
    struct number a = total;
    struct number b = entry;
    int exact = 1;
    find_fraction(&a);
    find_fraction(&b);
    if (operation == '*' || operation == '/') {
        struct number across;          /* reduced crosswise first, so the products stay small */
        if (operation == '/') {
            int top = b.top;
            b.top = b.bottom;
            b.bottom = top;
        }
        if (b.bottom == 0) {
            return 0;
        }
        across.top = a.top;
        across.bottom = b.bottom;
        reduce(&across);
        b.bottom = a.bottom;
        reduce(&b);
        result->top = product(across.top, b.top, &exact);
        result->bottom = product(across.bottom, b.bottom, &exact);
        return exact;
    }
    result->top = product(a.top, b.bottom, &exact) + (operation == '-' ? -1 : 1) * product(b.top, a.bottom, &exact);
    result->bottom = product(a.bottom, b.bottom, &exact);
    if (!exact) {
        return 0;
    }
    reduce(result);
    return abs(result->top) <= MOST;
}

static void calculate(void)
{
    struct number whole;
    int exact = operation && combine(&whole);
    if (operation == '+') {
        add(&total, &entry);
    } else if (operation == '-') {
        entry.digits = -entry.digits;
        add(&total, &entry);
    } else if (operation == '*') {
        multiply(&total, &entry);
    } else if (operation == '/') {
        divide(&total, &entry);
    }
    total.bottom = 0;
    if (exact && !trouble) {
        struct number by;
        by.digits = whole.bottom;
        by.point = 0;
        whole.digits = whole.top;
        whole.point = 0;
        divide(&whole, &by);
        total = whole;
    }
    if (operation) {
        entry = total;
    }
    operation = 0;
    typing = 0;
    pointed = 0;
}

/* --- text ------------------------------------------------------------------------------------------------------------------ */

static void decimal_text(char *to, const struct number *n)
{
    char digits[12];
    int length;
    snprintf(digits, sizeof(digits), "%0*d", n->point + 1, abs(n->digits));
    length = strlen(digits) - n->point;
    snprintf(to, 20, "%s%.*s%s%s", n->digits < 0 ? "-" : "", length, digits, n->point || pointed && typing ? "." : "", digits + length);
}

/* Whole trits, and for the rest up to nine more behind the point. */
static void ternary_text(char *to, const struct number *n)
{
    int one = 1;
    int whole;
    int rest;
    int count = 0;
    char trits[20];
    for (int i = 0; i < n->point; i++) {
        one *= 10;
    }
    whole = n->digits / one;
    rest = n->digits - whole * one;
    if (rest * 2 > one) {              /* the nearest whole number, so the rest is less than a half */
        whole++;
        rest -= one;
    } else if (rest * 2 < -one) {
        whole--;
        rest += one;
    }
    do {
        int digit = __trit(whole, 0);
        trits[count++] = digit < 0 ? 'T' : '0' + digit;
        whole >>= 1;
    } while (whole);
    while (count) {
        *to++ = trits[--count];
    }
    if (rest) {
        char *last = to;
        *to++ = '.';
        for (int i = 0; i < 9 && rest; i++) {
            int digit = rest * 6 > one ? 1 : rest * 6 < -one ? -1 : 0;
            rest = rest * 3 - digit * one;
            *to++ = digit < 0 ? 'T' : '0' + digit;
            if (digit) {
                last = to;
            }
        }
        if (rest) {
            *to++ = '\u{2026}';
        } else {
            to = last;
        }
    }
    *to = 0;
}

static void paint_display(struct window *w)
{
    char text[40];
    int right = w->width - 18;
    d_box(12, 10, w->width - 24, 40, C_INK);
    d_fill(13, 11, w->width - 26, 38, C_LIGHT);
    if (operation) {
        text[0] = operation == '*' ? '\u{D7}' : operation == '/' ? '\u{F7}' : operation == '-' ? '\u{2212}' : operation;
        text[1] = 0;
        d_bold(18, 15, text, C_TITLE);
    }
    if (trouble) {
        d_bold(right - bold_width(trouble), 15, trouble, DARKRED);
        return;
    }
    decimal_text(text, &entry);
    d_bold(right - bold_width(text), 15, text, C_INK);
    ternary_text(text, &entry);
    d_text(right - text_width(text), 33, text, C_TITLE);
}

/* --- keys ------------------------------------------------------------------------------------------------------------------- */

static void clear(void)
{
    trouble = NULL;
    operation = typing = pointed = 0;
    entry.digits = entry.point = entry.bottom = 0;
    total = entry;
}

static void type_digit(int digit)
{
    int minus = typing && entry.digits < 0;
    if (!typing) {
        entry.digits = entry.point = entry.bottom = 0;
        typing = 1;
        pointed = 0;
    }
    if (ternary) {
        if (entry.digits <= MOST / 3 - 1 && entry.digits >= 1 - MOST / 3) {
            entry.digits = entry.digits * 3 + digit;
        }
    } else if (abs(entry.digits) <= MOST / 10 && (!pointed || entry.point < DIGITS - 1)) {
        entry.digits = entry.digits * 10 + (minus ? -digit : digit);
        entry.point += pointed;
    }
}

static void press(int id)
{
    if (trouble) {
        clear();                       /* after an error every key begins anew */
    }
    switch (id) {
    case K_CLEAR: clear(); break;
    case K_SIGN:  entry.digits = -entry.digits; entry.top = -entry.top; break;
    case K_BACK:
        if (!typing) {
            entry.digits = entry.point = entry.bottom = 0;
        } else if (ternary) {
            entry.digits >>= 1;
        } else if (pointed && entry.point == 0) {
            pointed = 0;
        } else {
            entry.digits /= 10;
            entry.point -= entry.point > 0;
        }
        break;
    case K_POINT:
        if (!ternary) {
            if (!typing) {
                type_digit(0);
            }
            pointed = 1;
        }
        break;
    case K_T:
        if (ternary) {
            type_digit(-1);
        }
        break;
    case K_EQUALS:
        shorten(&entry);
        calculate();
        break;
    case '+':
    case '-':
    case '*':
    case '/':
        shorten(&entry);
        if (typing || operation == 0) {
            calculate();
        }
        total = entry;
        operation = trouble ? 0 : id;
        typing = 0;
        break;
    default:
        if (id - '0' < (ternary ? 2 : 10)) {
            type_digit(id - '0');
        }
    }
    window_part(window, 12, 10, window->width - 24, 40);
}

static void choose_digits(int now)
{
    ternary = now;
    typing = 0;
    for (int i = 0; i < KEYS_COUNT; i++) {
        int id = keys[i].id;
        int off = ternary ? id >= '2' && id <= '9' || id == K_POINT : id == K_T;
        if (controls[i + 2].off != off) {
            controls[i + 2].off = off;
            control_changed(window, &controls[i + 2]);
        }
    }
}

static void paste(void)
{
    int i = 0;
    if (trouble) {
        clear();
    }
    typing = 0;
    while (i < clip_length && clip_text[i] == ' ') {
        i++;
    }
    for (; i < clip_length; i++) {
        int c = clip_text[i];
        if (c == '-' && !typing) {
            type_digit(0);
        } else if (c >= '0' && c <= '9') {
            press(c);
        } else if (c == '.') {
            press(K_POINT);
        } else if (toupper(c) == 'T' && ternary) {
            press(K_T);
        } else if (c != ',') {
            break;
        }
    }
    if (clip_text[strspn(clip_text, " ")] == '-') {
        press(K_SIGN);
    }
}

static int key(int k)
{
    int c = toupper(KEY_CHAR(k));
    if (KEY_CODE(k) == KEY_ENTER || c == '=') {
        press(K_EQUALS);
    } else if (KEY_CODE(k) == KEY_BACKSPACE) {
        press(K_BACK);
    } else if (KEY_CODE(k) == KEY_ESC || KEY_CODE(k) == KEY_DEL || c == 'C') {
        press(K_CLEAR);
    } else if (c == '.' || c == ',') {
        press(K_POINT);
    } else if (c == 'T') {
        press(K_T);
    } else if (c >= '0' && c <= '9' || c == '+' || c == '-' || c == '*' || c == '/') {
        press(c);
    } else {
        return 0;
    }
    return 1;
}

static int calc_run(struct window *w, int what, int a, int b)
{
    char text[40];
    switch (what) {
    case W_PAINT:
        paint_display(w);
        break;
    case W_KEY:
        return key(a);
    case W_STATE:
        return a == K_PASTE && clip_text == NULL ? -1 : 0;
    case W_COMMAND:
        if (a == K_DECIMAL || a == K_TERNARY) {
            choose_digits(a == K_TERNARY);
        } else if (a == K_COPY) {
            if (ternary) {
                ternary_text(text, &entry);
            } else {
                decimal_text(text, &entry);
            }
            clip_set(text, strlen(text));
        } else if (a == K_PASTE) {
            paste();
        } else {
            press(a);
        }
        break;
    case W_GONE:
        window = NULL;
        break;
    }
    return 0;
}

static void put(int number, int kind, int id, char *text, int x, int y, int width, int height)
{
    struct control *c = &controls[number];
    memset(c, 0, sizeof(struct control));
    c->kind = kind;
    c->id = id;
    c->text = text;
    c->x = x;
    c->y = y;
    c->width = width;
    c->height = height;
}

void calc_open(void)
{
    if (window) {
        window_raise(window);
        return;
    }
    clear();
    put(0, C_CHOICE, K_DECIMAL, "&Decimal", 12, 58, 78, 16);
    put(1, C_CHOICE, K_TERNARY, "Ternar&y", 114, 58, 78, 16);
    controls[0].value = 1;
    for (int i = 0; i < KEYS_COUNT; i++) {
        put(i + 2, C_BUTTON, keys[i].id, keys[i].text, 12 + i % 4 * 51, 82 + i / 4 * 29, 45, 23);
    }
    window = window_open("Calculator", I_CALC, 0, 222, 233, calc_run, NULL);
    if (window) {
        window_menus(window, menus);
        window_controls(window, controls, 2 + KEYS_COUNT);
        window->focus = -1;            /* Enter means =, so no button has the keys until Tab gives them to one */
        choose_digits(0);
    }
}
