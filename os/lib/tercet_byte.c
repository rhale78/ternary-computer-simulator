/* tercet_byte.c - bytes of Tercet: a list of int, each 0 to 255, and the numbers of binary computers in it. The work is done
   by binary.h. A form is a letter and a size, "u2", "s4" or "r8", with "big" behind it when the highest byte comes first. */
#include <tercet.h>
#include <binary.h>
#include <string.h>
#include "internal.h"

#define LIST(p) ((struct t_list *)(p))
#define TEXT(p) ((struct t_text *)(p))

struct form {
    int size;
    int how;
};

static int no_form(int form, int real, int line)
{
    int mark = t_open(line);
    t_putc('"');
    t_puts(TEXT(form)->at, TEXT(form)->length);
    t_puts("\" is no form of ", 16);
    if (real) {
        t_puts("a real: r2, r4, r8", 18);
    } else {
        t_puts("an int: u1 to u8, s1 to s8", 26);
    }
    t_puts(", and \"big\" behind it when the highest byte comes first", 55);
    t_kind = T_NUMBER;
    return t_fail(t_close(mark), line);
}

static int no_byte(int value, int line)
{
    t_kind = T_NUMBER;
    return t_failn("%d is no byte", value, 0, line);
}

static void read_form(struct form *f, int form, int real, int line)
{
    char *s = TEXT(form)->at;
    int length = TEXT(form)->length;
    f->how = 0;
    if (length == 6 && memcmp(s + 2, " big", 4) == 0) {
        f->how = BIN_BIG;
        length = 2;
    }
    f->size = length == 2 ? s[1] - '0' : 0;
    if (f->size < 1 || f->size > 8 || (real ? s[0] != 'r' || f->size != 2 && f->size != 4 && f->size != 8 : s[0] != 'u' && s[0] != 's')) {
        no_form(form, real, line);
    }
    if (s[0] == 's') {
        f->how += BIN_SIGNED;
    }
}

/* The bytes at a place of the list, one in each char. */
static void take(char *to, int list, int place, int size, int line)
{
    struct t_list *l = LIST(list);
    if (place < 0 || place > l->count - size) {
        int mark = t_open(line);
        t_put_int(place);
        t_puts(" is no place for ", 17);
        t_put_int(size);
        t_puts(size == 1 ? " byte: there are " : " bytes: there are ", size == 1 ? 17 : 18);
        t_put_int(l->count);
        t_kind = T_PLACE;
        t_fail(t_close(mark), line);
    }
    for (int i = 0; i < size; i++) {
        int value = l->at[place + i];
        if (value < 0 || value > 255) {
            no_byte(value, line);
        }
        to[i] = value;
    }
}

static int list_of_bytes(char *from, int count, int line)
{
    int list = t_list_new(count, 0, line);
    for (int i = 0; i < count; i++) {
        LIST(list)->at[i] = from[i];
    }
    return list;
}

int t_int_at(int list, int place, int form, int line)
{
    struct form f;
    char part[8];
    int value;
    read_form(&f, form, 0, line);
    take(part, list, place, f.size, line);
    if (!bin_read(&value, part, f.size, f.how)) {
        t_kind = T_NUMBER;
        t_failn("the number in these bytes does not fit an int", 0, 0, line);
    }
    return value;
}

int t_real_at(int list, int place, int form, int line)
{
    struct form f;
    char part[8];
    float value;
    read_form(&f, form, 1, line);
    take(part, list, place, f.size, line);
    bin_read_real(&value, part, f.size, f.how);
    return *(int *)&value;
}

int t_real_bytes(int real, int form, int line)
{
    struct form f;
    char part[8];
    read_form(&f, form, 1, line);
    bin_write_real(part, *(float *)&real, f.size, f.how);
    return list_of_bytes(part, f.size, line);
}

int t_int_bytes(int value, int form, int line)
{
    struct form f;
    char part[8];
    if (TEXT(form)->length && TEXT(form)->at[0] == 'r') {
        return t_real_bytes(__ffrom(value), form, line);
    }
    read_form(&f, form, 0, line);
    if (!bin_write(part, value, f.size, f.how)) {
        int mark = t_open(line);
        t_put_int(value);
        t_puts(" does not fit ", 14);
        t_puts(TEXT(form)->at, 2);
        t_kind = T_NUMBER;
        t_fail(t_close(mark), line);
    }
    return list_of_bytes(part, f.size, line);
}

/* --- numbers that may be too large for an int --- */

int t_big_at(int list, int place, int form, int line)
{
    struct form f;
    char part[8];
    int value = t_big_from(0);
    int by = t_big_from(256);
    int first;
    read_form(&f, form, 0, line);
    take(part, list, place, f.size, line);
    first = f.how & BIN_BIG ? 0 : f.size - 1;
    for (int i = 0; i < f.size; i++) {
        value = t_big_add(t_big_mul(value, by, line), t_big_from(part[first ? first - i : i]), line);
    }
    if (f.how >= BIN_SIGNED && f.how != BIN_BIG && part[first] > 127) {
        value = t_big_sub(value, t_big_power(by, f.size, line), line);
    }
    return value;
}

int t_big_bytes(int value, int form, int line)
{
    struct form f;
    char part[8];
    int by = t_big_from(256);
    int rest = value;
    int most;
    int good;
    read_form(&f, form, 0, line);
    most = t_big_power(by, f.size, line);
    if (f.how == BIN_SIGNED || f.how == BIN_SIGNED + BIN_BIG) {
        most = t_big_div(most, t_big_from(2), line);
        good = t_compare_big(value, most, NULL) < 0 && t_compare_big(value, t_big_neg(most), NULL) >= 0;
        if (t_big_sign(value) < 0) {
            rest = t_big_add(value, t_big_mul(most, t_big_from(2), line), line);
        }
    } else {
        good = t_big_sign(value) >= 0 && t_compare_big(value, most, NULL) < 0;
    }
    if (!good) {
        int mark = t_open(line);
        t_put_big(value);
        t_puts(" does not fit ", 14);
        t_puts(TEXT(form)->at, 2);
        t_kind = T_NUMBER;
        t_fail(t_close(mark), line);
    }
    for (int i = 0; i < f.size; i++) {
        part[f.how == BIN_BIG || f.how == BIN_SIGNED + BIN_BIG ? f.size - 1 - i : i] = t_int_of_big(t_big_mod(rest, by, line), line);
        rest = t_big_div(rest, by, line);
    }
    return list_of_bytes(part, f.size, line);
}

/* --- files --- */

/* A text with one character for each byte, which is what a file of them holds. */
static int packed(int list, int line)
{
    int mark = t_open(line);
    for (int i = 0; i < LIST(list)->count; i++) {
        int value = LIST(list)->at[i];
        if (value < 0 || value > 255) {
            no_byte(value, line);
        }
        t_putc(value);
    }
    return t_close(mark);
}

int t_save_bytes(int name, int list, int line)       { return t_save(name, packed(list, line), line); }
int t_append_bytes(int name, int list, int line)     { return t_append(name, packed(list, line), line); }

int t_file_bytes(int name, int line)
{
    int text = t_file_text(name);
    if (text == 0) {
        return 0;
    }
    for (int i = 0; i < TEXT(text)->length; i++) {
        int value = TEXT(text)->at[i];
        if (value < 0 || value > 255) {
            int mark = t_open(line);
            t_puts(TEXT(name)->at, TEXT(name)->length);
            t_puts(": ", 2);
            t_put_int(value);
            t_puts(" is no byte", 11);
            t_kind = T_FILE;
            t_error_code = 0;
            t_fail(t_close(mark), line);
        }
    }
    return list_of_bytes(TEXT(text)->at, TEXT(text)->length, line);
}
