/* classic.c - statements and functions of the old BASICs that reach into the system: SHELL, MKDIR, ENVIRON, NAME, COMMAND$;
   and those that change a part of a text: LSET, RSET and MID$ = */
#include "basic.h"

char command_words[243];               /* COMMAND$ */

/* --- directories and names of files --- */

/* path, 'M' MKDIR, 'C' CHDIR or 'R' RMDIR */
union cell *do_directory(union cell *sp)
{
    int what = sp->whole;
    char *path = text_at(sp[-1].text);
    int result = what == 'M' ? dos_mkdir(path) : what == 'C' ? dos_chdir(path) : dos_rmdir(path);
    if (result == E_NOTFOUND && what != 'M') {
        failf("There is no directory %.80s", path);
    }
    if (result < 0) {
        failf("I cannot %s %.80s: %s", what == 'M' ? "make" : what == 'C' ? "go to" : "remove", path, strerror(result));
    }
    text_drop(sp[-1].text);
    return sp - 2;
}

/* NAME old$ AS new$ */
union cell *do_name(union cell *sp)
{
    int result = dos_rename(text_at(sp[-1].text), text_at(sp->text));
    if (result < 0) {
        failf("I cannot rename %.80s: %s", text_at(sp[-1].text), strerror(result));
    }
    text_drop(sp->text);
    text_drop(sp[-1].text);
    return sp - 2;
}

/* --- other programs --- */

/* SHELL "DIR": the exit code stays on the stack */
union cell *do_shell_value(union cell *sp)
{
    char *line = text_at(sp->text);
    char *shell = getenv("COMSPEC");
    int result;
    need_screen();
    if (graphics) {
        fail("SHELL needs the text screen: SCREEN 0 first");
    }
    out_flush();
    result = *line ? system(line) : spawnl(P_WAIT, shell ? shell : "C:\\COMMAND.EXE", "COMMAND", NULL);
    screen_again();
    if (result == E_NOTFOUND || result == E_NOMEM || result == E_MANYPROG) {
        failf("I cannot start COMMAND.EXE: %s", strerror(result));
    }
    text_drop(sp->text);
    sp->whole = result;
    return sp;
}

union cell *do_shell(union cell *sp)
{
    return do_shell_value(sp) - 1;
}

/* ENVIRON "NAME=value", and "NAME=" removes it. The programs that SHELL starts see it, and the shell that started us does not. */
union cell *do_environ(union cell *sp)
{
    char name[81];
    char *text = text_at(sp->text);
    char *sign = strchr(text, '=');
    int length = sign ? sign - text : 0;
    if (length < 1 || length > 80) {
        fail("ENVIRON needs a text such as \"NAME=value\"");
    }
    memcpy(name, text, length);
    name[length] = 0;
    if (setenv(name, sign + 1) < 0) {
        fail("There is not enough memory for the environment");
    }
    text_drop(sp->text);
    return sp - 1;
}

static void give(union cell *sp, const char *text)
{
    sp->text = text && *text ? text_from(text, strlen(text)) : NULL;
}

/* ENVIRON$("PATH") */
union cell *do_environ_value(union cell *sp)
{
    struct text *name = sp->text;
    give(sp, name ? getenv(name->at) : NULL);
    text_drop(name);
    return sp;
}

/* ENVIRON$(1): the first one, with its name */
union cell *do_environ_number(union cell *sp)
{
    if (sp->whole < 1) {
        fail("The variables of the environment have the numbers from 1 on");
    }
    give(sp, envstring(sp->whole - 1));
    return sp;
}

union cell *do_command_words(union cell *sp)
{
    give(++sp, command_words);
    return sp;
}

/* FRE(0): trytes that are free for arrays and texts */
union cell *do_free(union cell *sp)
{
    struct meminfo info;
    dos_meminfo(&info);
    sp->whole = info.free;
    return sp;
}

union cell *do_free_text(union cell *sp)
{
    text_drop(sp->text);
    return do_free(sp);
}

/* DRAW "X" + VARPTR$(a$): other BASICs give the place of the text here. We give the text itself, which does the same, and no
   wrong place can stop the machine. DRAW and PLAY pass over the X. */
union cell *do_text_place(union cell *sp)
{
    sp->text = text_join(text_from(";", 1), text_join(sp->text, text_from(";", 1)));
    return sp;
}

/* --- parts of a text --- */

/* The text at this place as a text of our own, with the length it has. NULL when that is 0. */
static struct text *taken(char *place, int fixed)
{
    struct text *old = *(struct text **)place;
    int have = text_length(old);
    int length = fixed > 0 ? fixed : have;
    struct text *new;
    if (length == 0) {
        return NULL;
    }
    new = text_make(length);
    memset(new->at, ' ', length);
    memcpy(new->at, text_at(old), have < length ? have : length);
    return new;
}

/* LSET a$ = b$: address, its fixed length or 0, the value, 1 for RSET */
union cell *do_justify(union cell *sp)
{
    struct text *from = sp[-1].text;
    char *place = sp[-3].place;
    union cell value;
    value.text = taken(place, sp[-2].whole);
    if (value.text) {
        int length = value.text->length;
        int count = text_length(from) < length ? text_length(from) : length;
        memset(value.text->at, ' ', length);
        memcpy(value.text->at + (sp->whole ? length - count : 0), text_at(from), count);
        store(place, TEXT, &value);
    }
    text_drop(from);
    return sp - 4;
}

/* MID$(a$, start, count) = b$: address, fixed, start, count or -1, the value. The length of a$ stays. */
union cell *do_set_middle(union cell *sp)
{
    struct text *from = sp->text;
    char *place = sp[-4].place;
    int start = sp[-2].whole;
    int count = sp[-1].whole;
    union cell value;
    int length;
    value.text = taken(place, sp[-3].whole);
    length = text_length(value.text);
    if (start < 1 || count < -1) {
        fail("The first character has the number 1, and a number of characters cannot be negative");
    }
    if (start > length) {
        failf("This text has only %d characters", length);
    }
    if (count < 0 || count > text_length(from)) {
        count = text_length(from);
    }
    if (count > length - start + 1) {
        count = length - start + 1;
    }
    memcpy(value.text->at + start - 1, text_at(from), count);
    store(place, TEXT, &value);
    text_drop(from);
    return sp - 5;
}
