/* output.c - the program and its symbols. Formats: docs/spec/03-toolchain.md. The two belong together: files of these
   names from an earlier run stay as they are until both new ones are complete. The system sees to that, as long as a file is
   not closed.
   Removed 2026-12-24: on drive H the new ones were called ASM7$$$.EXE and ASM7$$$.SYM at first, because H emptied a file at
   once. It does not any more, and when ASM was stopped these files stayed behind. */
#include "asm.h"

#define HEADER 27

/* --- writing in large pieces --- */

struct output {
    char path[PATH_MAX];
    int  handle;
};

static struct output outputs[2];
static int output_count;               /* so many of them are open; the last one is being written */
static char piece[6561];
static int filled;

static void open_output(const char *path)
{
    struct output *o = &outputs[output_count];
    path_full(o->path, path);
    filled = 0;
    o->handle = dos_open(o->path, O_CREATE);
    if (o->handle < 0) {
        fatal("Cannot write %s: %s.", path, strerror(o->handle));
    }
    output_count++;
}

/* Whatever was there before stays. */
void drop_output(void)
{
    while (output_count > 0) {
        struct output *o = &outputs[--output_count];
        dos_discard(o->handle);
    }
}

static void output_failed(struct output *o, int error)
{
    fatal("Cannot write %s: %s.", o->path, strerror(error));
}

/* Both files are complete and get their names. */
void keep_output(void)
{
    while (output_count > 0) {
        struct output *o = &outputs[--output_count];   /* the symbols first: drive H writes text only now, and it may not fit */
        int result = dos_close(o->handle);
        if (result < 0) {
            output_failed(o, result);
        }
    }
}

static void write_out(const char *from, int count)
{
    struct output *o = &outputs[output_count - 1];
    while (count > 0) {
        int written = dos_write(o->handle, from, count);
        if (written <= 0) {
            output_failed(o, written < 0 ? written : E_DISKFULL);
        }
        from += written;
        count -= written;
    }
}

static void flush(void)
{
    write_out(piece, filled);
    filled = 0;
}

static void put(const char *from, int count)
{
    if (filled + count > sizeof(piece)) {
        flush();
        if (count >= sizeof(piece)) {
            write_out(from, count);
            return;
        }
    }
    memcpy(piece + filled, from, count);
    filled += count;
}

static void put_char(int c)
{
    if (filled == sizeof(piece)) {
        flush();
    }
    piece[filled++] = c;
}

static void put_word(int value)
{
    put((char *)&value, 2);
}

static void put_zeros(int count)
{
    static char zeros[243];
    while (count > 0) {
        int part = count < sizeof(zeros) ? count : sizeof(zeros);
        put(zeros, part);
        count -= part;
    }
}

static void put_text(const char *text)
{
    put(text, strlen(text));
}

/* Symbol files are full of numbers and a division takes 20 cycles, so three digits come out of a table at once. */
static char digits[3000];

static char *add_digits(char *to, int n)
{
    int thousands = 0;
    char *p;
    if (n >= 1000) {
        thousands = n / 1000;
        n -= thousands * 1000;
        to = add_digits(to, thousands);
    }
    p = digits + 3 * n;
    if (thousands || n >= 100) {
        *to++ = *p;
    }
    if (thousands || n >= 10) {
        *to++ = p[1];
    }
    *to++ = p[2];
    return to;
}

static void put_number(int n)
{
    if (filled + 9 > sizeof(piece)) {
        flush();
    }
    filled = add_digits(piece + filled, n) - piece;
}

static void make_digits(void)
{
    char *p = digits;
    for (int a = '0'; a <= '9'; a++) {
        for (int b = '0'; b <= '9'; b++) {
            for (int c = '0'; c <= '9'; c++) {
                *p++ = a;
                *p++ = b;
                *p++ = c;
            }
        }
    }
}

/* --- the program --- */

static struct list relocations;

static void check_reach(struct fix *fix, int away)
{
    if (away > TRYTE_MAX || away < -TRYTE_MAX) {
        fail("The target is %d trytes away, but this form reaches %d. %s", away, TRYTE_MAX,
             fix->kind == K_SHORT ? "Leave out the suffix .I." : "Use JLT and JGT, which reach everything.");
    }
}

/* Fills in one place. code is where the buffer holds it, address where the program will. */
static void fill_in(struct fix *fix, char *code, int address)
{
    int bases;
    int value = fix_value(fix, &bases);
    if (fix->kind <= K_BRANCH2) {
        if (bases != 0 && bases != 1) {
            fail("The target of a jump is a label, or a label plus or minus a constant.");
        }
        if (space) {
            if (fix->kind != K_GROWN && fix->kind != K_LONG || space % 2 == 0) {
                fail("The target is in another library. Only CALL, JMP, DJNZ and the jumps with a condition reach it, in the long form, and only code.");
            }
            shared_place(space - 1, address + 1, 1);
        }
        value -= address + (fix->kind == K_JUMP || fix->kind == K_SHORT ? 2 : 3);
    }
    switch (fix->kind) {
    case K_JUMP:
        code[1] = value;
        break;
    case K_GROWN:                      /* the high tryte follows separately */
        code[0] += 6561;
        code[1] = value;
        code[2] = value >> 9;
        break;
    case K_SHORT:
        check_reach(fix, value);
        code[1] = value;
        break;
    case K_LONG:
        *(int *)(code + 1) = value;
        break;
    case K_BRANCH:
        check_reach(fix, value);
        code[1] = value;
        break;
    case K_BRANCH2:
        check_reach(fix, value);
        code[2] = value;
        break;
    case K_WORD:
        if (bases == 1 && space) {
            shared_place(space - 1, address, 0);
        } else if (bases == 1) {
            *(int *)add_item(&relocations) = address;
        } else if (bases) {
            fail("Only label + constant, label - constant or label - label can be used, because the loader decides where the program goes.");
        }
        *(int *)code = value;
        break;
    case K_TRYTE:
        if (bases) {
            fail("An address takes a word. Use .word.");
        }
        if (value > TRYTE_MAX || value < -TRYTE_MAX) {
            fail("%d does not fit: .tryte takes 9 trits here, -%d to %d.", value, TRYTE_MAX, TRYTE_MAX);
        }
        *code = value;
        break;
    case K_IMMEDIATE: {
        int op = (*code + 40) / 81;
        op = *code >> 4;
        if (bases) {
            fail("This instruction cannot take an address, because an address needs a whole word (form L).");
        }
        if (value > TRYTE_MAX || value < -TRYTE_MAX) {
            fail("%d does not fit: the instruction takes 9 trits here, -%d to %d.", value, TRYTE_MAX, TRYTE_MAX);
        }
        check_short(op, value);
        code[1] = value;
        break;
    }
    }
}

static int current_fix;
static int current_section;
static int moved;                      /* address minus offset, here */
static int next_block;

/* Writes one block. A grown jump needs a tryte that the buffer has no room for, and gaps are not in the buffer. */
static void put_block(struct block *b, int s)
{
    char *buffer = buffers[s];
    char *from = buffer + b->from[s];
    int last = b->fix_to[s];
    if (current_fix < b->fix_from[s]) {
        current_fix = b->fix_from[s];
    }
    while (current_fix < last) {
        struct fix *fix = (struct fix *)fixes[s].items + current_fix++;
        char *code = buffer + fix->at;
        fixing = fix->at;
        fixing_section = s;
        if (fix->kind >= K_SPACE) {
            int size = fix->add;
            if (fix->kind == K_ALIGN) {
                size = final_address(s, fix->at + 1) - final_address(s, fix->at);
            }
            put(from, code - from);
            put_zeros(size);
            moved += size - 1;
            from = code + 1;
        } else if (fix->kind == K_GROWN) {
            int next = code[2];
            int high;
            fill_in(fix, code, fix->at + moved);
            high = code[2];
            code[2] = next;
            put(from, code + 2 - from);
            put_char(high);
            moved++;
            from = code + 2;
        } else {
            fill_in(fix, code, fix->at + moved);
        }
    }
    put(from, buffer + b->to[s] - from);
}

static void put_blocks(void)
{
    for (; current_section < BSS; current_section++) {
        while (next_block < blocks.count) {
            struct block *b = (struct block *)blocks.items + next_block++;
            if (b->kept && b->from[current_section] < b->to[current_section]) {
                moved = final_address(current_section, b->from[current_section]) - b->from[current_section];
                put_block(b, current_section);
            }
        }
        next_block = 0;
        current_fix = 0;
    }
    fixing = -1;
}

/* Returns 0 when there were errors. */
int write_program(const char *path, int entry, int stack)
{
    jmp_buf again;
    list_start(&relocations, sizeof(int), 200);
    open_output(path);
    put_zeros(HEADER);
    recover = &again;
    setjmp(again);                     /* after an error the next fix follows, to find more */
    put_blocks();
    if (errors) {
        drop_output();
        return 0;
    }
    put(relocations.items, 2 * relocations.count);
    if (sharing) {
        shared_settle();
        shared_write(put);
    }
    flush();
    dos_seek(outputs[0].handle, 0, SEEK_SET);
    put_char('T');
    put_char('X');
    put_word(1);
    put_word(entry);
    put_word(data_end);
    put_word(bss_end - data_end);
    put_word(stack);
    put_word(relocations.count);
    put_word(text_end);
    put_word(trusted);
    put_word(has_windows);
    put_word(checked);
    put_char(shared_count);
    put_word(shared_variables);
    flush();
    return 1;
}

/* --- the symbols --- */

static char *numbers;                  /* what each file is called in the .SYM file, 0 for not yet */
static int known;

/* From this address on, the code comes from this line. The files are named in a first pass. */
static void put_line(int address, struct spot *spot, int naming)
{
    static int last_line;
    static int last_file = -1;
    int file = spot->file;
    if (naming) {
        if (numbers[file] == 0) {
            numbers[file] = ++known;
            put_text("F ");
            put_number(known);
            put_char(' ');
            put_text(file_name(file));
            put_char('\n');
        }
        return;
    }
    if (spot->line == last_line && file == last_file) {
        return;
    }
    last_line = spot->line;
    last_file = file;
    put_text("L ");
    put_number(address);
    put_char(' ');
    put_number(numbers[file]);
    put_char(' ');
    put_number(last_line);
    put_char('\n');
}

static void put_notes(void)
{
    for (int i = 0; i < 3; i++) {
        struct note *note = (struct note *)notes[i].items;
        for (int left = notes[i].count; left > 0; left--, note++) {
            struct block *b = (struct block *)blocks.items + note->block;
            struct fix *fix = (struct fix *)fixes[i].items + b->fix_to[i] - 1;
            int address;
            if (!b->kept) {
                continue;
            }
            if (note->at == b->to[i] && note->at > b->from[i]) {
                /* The end of a block belongs to it, and not to the next one, which may be gone. */
                address = final_address(i, note->at - 1) + 1;
                address += b->fix_to[i] > b->fix_from[i] && fix->kind == K_GROWN && fix->at == note->at - 2;
            } else {
                address = final_address(i, note->at);
            }
            put_char(*note->text);
            put_char(' ');
            put_number(address);
            put(note->text + 1, note->length - 1);
            put_char('\n');
        }
    }
}

void write_symbols(const char *path)
{
    struct spot *end = (struct spot *)spots[TEXT].items + spots[TEXT].count;
    numbers = get_memory(files.count);
    memset(numbers, 0, files.count);
    make_digits();
    open_output(path);
    for (int naming = 1; naming >= 0; naming--) {
        struct spot *spot = (struct spot *)spots[TEXT].items;
        struct spot *waiting = NULL;   /* written when something follows it: an empty .space is no line */
        int from = 0;
        for (int i = 0; i < blocks.count; i++) {
            struct block *b = (struct block *)blocks.items + i;
            int to = b->to[TEXT];
            for (; spot < end && spot->at < to; spot++) {
                int address;
                if (!b->kept) {
                    continue;
                }
                address = final_address(TEXT, spot->at);
                if (waiting && address > from) {
                    put_line(from, waiting, naming);
                }
                waiting = spot;
                from = address;
            }
        }
        if (waiting && text_end > from) {
            put_line(from, waiting, naming);
        }
    }
    if (known) {
        put_text("L ");
        put_number(text_end);
        put_text(" 0 0\n");
    }
    for (int i = 0; i < 3; i++) {
        for (struct sym *s = labels[i]; s; s = s->next) {
            if (((struct block *)blocks.items + s->block)->kept) {
                put_text("S ");
                put_number(final_address(i, s->value));
                put_char(' ');
                put(s->name->text, s->name->length);
                put_char('\n');
            }
        }
    }
    for (int i = 0; i < 3; i++) {
        struct mark *mark = (struct mark *)marks[i].items;
        for (int left = marks[i].count; left > 0; left--, mark++) {
            struct group *group = (struct group *)groups.items + mark->first;
            if (!((struct block *)blocks.items + mark->block)->kept) {
                continue;
            }
            put_text("T ");
            put_number(final_address(i, mark->at));
            put_char(' ');
            put_number(mark->repeat);
            for (int k = mark->groups; k > 0; k--, group++) {
                put_char(' ');
                put_text(data_kinds[group->kind]);
                put_char(' ');
                put_number(group->count);
            }
            put_char('\n');
        }
    }
    put_notes();
    flush();
}
