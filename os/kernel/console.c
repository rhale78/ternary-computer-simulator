/* console.c - text screens, and what happens to characters written to them. Three have their page in video
 * memory; those in windows (window.c) have it in ordinary memory and may show less of it.
 *
 * A cell is one word: the character in the low tryte, the attribute in the high one. That lets a whole
 * screen be cleared or scrolled with word moves. Switching screens moves nothing: the video chip is told
 * to start reading at another page.
 */
#include "kernel.h"

#define VRAM       1594323
#define PAGE_SIZE  4374
/* Where things are in video memory, from its centre. The text pages stand at the upper end (before 2026-12-25 at the
   centre, where the BIOS still writes), because a fine picture needs 104,976 of the 177,147 trytes in one piece.
   It begins at the lower end; the 59,049 trytes between it and the text belong to the program that shows it.
   The picture of mode 1 lies in there, at its old place. */
#define FINE       (-88573)
#define GRAPHICS   19683
#define SECOND     FINE         /* the other picture of a program with two, in the room of the fine one */
#define PAGES      75452
/* While a program writes line after line, its picture slides through the memory between the two. */
#define SLIDE      (FINE + 104976)
#define SLIDE_SIZE 19683        /* for each screen: one page and room for 97 lines more */
#define SLOW_START 3            /* so many lines are still moved by copying: for one or two the way there and back would take longer */
#define PAGE_CELLS 2000
#define ESC_CHAR   27
#define WRITE_CHUNK 2187        /* a little more than a full screen */

struct console consoles[NCON + NWIN];
struct console *active;

static int bell_until;      /* tick at which the bell stops, 0 when it is silent */

static int cell_at(struct console *c, int col, int row)
{
    return c->page + 2 * (row * STRIDE + col);
}

static int blank(struct console *c)
{
    return ' ' + 19683 * c->attr;
}

/* Remembers which rows were written, for the program that shows this console in a window. */
void con_touch(struct console *c, int top, int bottom)
{
    if (top < c->first) c->first = top;
    if (bottom > c->last) c->last = bottom;
}

/* ---------------------------------------------------------------- the video chip */

/* The console that has the whole screen now */
static struct console *in_front(void)
{
    return active->full ? &consoles[active->full] : active;
}

static int home_of(struct console *c)
{
    return VRAM + PAGES + c->number * PAGE_SIZE;
}

static void show_page(struct console *c)
{
    if (c == active && !in_front()->graphics) __out(PORT_START, c->page - VRAM);
}

/* The picture goes back to where programs look for it. */
void con_home(struct console *c)
{
    int home = home_of(c);
    c->slid = 0;
    if (IS_WINDOW(c) || c->page == home) return;
    kcopy((void *)home, (void *)c->page, 2 * PAGE_CELLS);
    int f = irq_off();
    c->page = home;
    show_page(c);
    irq_restore(f);
}

/* All of them, before a program shows a picture: it may use all of that memory. */
void con_pages_home(void)
{
    for (int n = 0; n < NCON; n++) con_home(&consoles[n]);
}

/* May it slide? A program that knows its address would write beside it, and a picture of mode 1 or 2 may need the memory. */
static int may_slide(struct console *c)
{
    if (IS_WINDOW(c) || c->manager || c->writers) return 0;
    for (int n = 0; n < NCON; n++) {
        if (consoles[n].graphics || consoles[n].manager) return 0;
    }
    return 1;
}

/* One or several lines up, for the whole screen: the chip begins to read further on, and only the new lines are written.
   At the end of the room the screen is copied back to its beginning. Returns 0 when that is not possible now. */
static int slide(struct console *c, int lines)
{
    int shift = lines * 2 * STRIDE;
    int kept = 2 * PAGE_CELLS - shift;
    int base = VRAM + SLIDE + c->number * SLIDE_SIZE;
    if (!may_slide(c)) {
        con_home(c);
        return 0;
    }
    if (c->page == home_of(c) && (c->slid += lines) <= SLOW_START) return 0;
    int to = c->page + shift;
    if (c->page == home_of(c) || to + 2 * PAGE_CELLS > base + SLIDE_SIZE) {
        kcopy((void *)base, (void *)to, kept);
        to = base;
    }
    kfill((void *)(to + kept), blank(c), lines * STRIDE);
    int f = irq_off();
    c->page = to;
    show_page(c);
    irq_restore(f);
    return 1;
}

/* Every change ends with a call of this function, so it is also the place where the window manager is told. */
void con_cursor(struct console *c)
{
    if (IS_WINDOW(c)) win_output(c, 1);
    else if (c->manager && c->manager != this_program && !c->graphics) win_spoiled(c);
    if (c != active) return;
    int col = c->col < c->cols ? c->col : c->cols - 1;
    __out(PORT_CURSOR, c->row * STRIDE + col);
    __out(PORT_SHAPE, c->shape);
}

/* The chip has 27 colours for text and fine graphics together. A fine picture has colours of its own; they come and
   go with it, so that text on the other screens keeps its look. */
static struct console *coloured;        /* the console whose colours are in the chip, NULL for those of the text */
static char text_colours[27];           /* those of the text, while others are in the chip */

static void use_colours(struct console *c)
{
    if (c == coloured) return;
    char *old = coloured ? coloured->colours : text_colours;
    char *new = c ? c->colours : text_colours;
    int index = __in(PORT_PALINDEX);
    for (int i = 0; i < 27; i++) {
        __out(PORT_PALINDEX, i - 13);
        old[i] = __in(PORT_PALDATA);
        __out(PORT_PALDATA, new[i]);
    }
    __out(PORT_PALINDEX, index);        /* a program may be between its two instructions for one colour */
    coloured = c;
}

/* An ordinary program writes to the ports for colours. It means its own console, on show or not. */
void con_colour(int port, int value)
{
    struct console *c = &consoles[current->console];
    struct console *own = c->graphics == 2 ? c : NULL;
    int f = irq_off();
    if (port == PORT_PALINDEX) c->colour = value - (value >> 3 << 3);
    else {
        char *colours = own ? own->colours : text_colours;
        colours[c->colour + 13] = value;
        if (own == coloured) {
            __out(PORT_PALINDEX, c->colour);
            __out(PORT_PALDATA, value);
        }
    }
    irq_restore(f);
}

/* --- two pictures of mode 1 ---
   A program with two of them draws in one while the other is on show, see con_flip(). Only one program at a time has
   that, and only while no other console shows graphics: then nobody else draws in either place. */
static struct console *doubled;         /* the console of that program, NULL when there is none ... */
static int doubled_by;                  /* ... and its pid */
static int shown = GRAPHICS;            /* the picture on show; without a second one always this */
int flipping;                           /* the other one is finished and waits for the pause of the beam */

static void one_picture(void)
{
    doubled = NULL;
    shown = GRAPHICS;
    if (flipping) {
        flipping = 0;
        wakeup(&flipping);
    }
}

/* There is one memory for pictures. It belongs to the program whose picture was on the screen last. A window manager that
   shows graphics, such as WIN, draws only while it owns it, and hears when it has it back and must draw again. */
static struct console *painter;

int con_picture(void)
{
    struct console *c = &consoles[current->console];
    if (c->manager != this_program) return painter == c;
    c->drawing = painter == c && !c->lending;
    if (!c->drawing) wakeup(&c->drawing);
    return c->drawing;
}

/* Shows console n. Keys can do that at any time, therefore without interrupts: half a switch inside another would mix them. */
void con_switch(int n)
{
    int f = irq_off();
    active = &consoles[n];
    struct console *c = in_front();
    use_colours(c->graphics == 2 ? c : NULL);
    __out(PORT_START, c->graphics == 2 ? FINE : c->graphics ? shown : active->page - VRAM);
    __out(PORT_MODE, c->graphics);
    c->mouse.px = __in(PORT_PX);        /* its pixels may have another size now */
    c->mouse.py = __in(PORT_PY);
    con_cursor(active);
    if (c->graphics && painter != c) {
        painter = c;
        if (c->manager && !IS_WINDOW(c)) win_spoiled(c);
    }
    irq_restore(f);
}

void con_setmode(struct console *c, int graphics)
{
    if (graphics) con_pages_home();
    if (graphics == 2 && c->graphics != 2) {
        int f = irq_off();
        for (int i = 0; i < 27; i++) {
            if (coloured == NULL) {
                __out(PORT_PALINDEX, i - 13);
                text_colours[i] = __in(PORT_PALDATA);
            }
            c->colours[i] = text_colours[i];
        }
        irq_restore(f);
    }
    c->graphics = graphics;
    if (c == doubled) one_picture();
    if (IS_WINDOW(c)) win_graphics(c);
    else if (c == active) con_switch(c->number);
    else if (graphics && painter && painter != c && painter->manager) win_spoiled(painter);     /* it draws unseen */
}

void con_init(void)
{
    __out(PORT_PALINDEX, GREY);             /* a little lighter than half, for comfortable reading */
    __out(PORT_PALDATA, 5 * 729 + 5 * 27 + 5);
    __out(PORT_BORDER, BLACK);
    for (int n = 0; n < NCON; n++) {
        struct console *c = &consoles[n];
        c->number = n;
        c->page = VRAM + PAGES + n * PAGE_SIZE;
        c->cols = STRIDE;
        c->rows = PAGE_CELLS / STRIDE;
        c->attr = DEFAULT_ATTR;
        c->history = (char *)kalloc(HISTORY * (LINEMAX + 1));
        con_clear(c);
    }
    for (int n = NCON; n < NCON + NWIN; n++) consoles[n].number = n;
    con_switch(0);
}

/* A fresh start for a new shell: text mode, plain colours, visible cursor. */
void con_reset(struct console *c)
{
    c->attr = DEFAULT_ATTR;
    c->reversed = 0;
    c->esc = 0;
    c->shape = 0;
    c->line_pos = c->line_len = 0;
    con_setmode(c, 0);
}

/* After a program that was stopped half-way: its last output may have been half an escape sequence, a
   hidden cursor or white on white. */
void con_rescue(struct console *c)
{
    c->attr = DEFAULT_ATTR;
    c->reversed = 0;
    c->esc = 0;
    c->shape = 0;
    con_cursor(c);
}

/* ---------------------------------------------------------------- moving and clearing */

void con_goto(struct console *c, int col, int row)
{
    if (col < 0) col = 0;
    if (col >= c->cols) col = c->cols - 1;
    if (row < 0) row = 0;
    if (row >= c->rows) row = c->rows - 1;
    c->col = col;
    c->row = row;
}

/* The whole page, with the part that a small window does not show. */
void con_clear(struct console *c)
{
    kfill((void *)c->page, blank(c), PAGE_CELLS);
    con_touch(c, 0, c->rows - 1);
    con_goto(c, 0, 0);
    con_cursor(c);
}

/* Moves the rows top..bottom up (lines > 0) or down (lines < 0) and clears what becomes free. */
void con_scroll(struct console *c, int top, int bottom, int lines)
{
    if (top < 0) top = 0;
    if (bottom >= c->rows) bottom = c->rows - 1;
    if (top > bottom) return;               /* compare first: the difference of two wild numbers can wrap */
    int height = bottom - top + 1;
    int count = lines < 0 ? -lines : lines;
    if (count > height) count = height;
    int first = cell_at(c, 0, top);
    int shift = count * 2 * STRIDE;
    int kept = (height - count) * 2 * STRIDE;
    con_touch(c, top, bottom);
    if (lines > 0 && top == 0 && height == PAGE_CELLS / STRIDE && count < height && slide(c, count)) return;
    first = cell_at(c, 0, top);             /* it may just have gone home */
    if (lines > 0) {
        kcopy((void *)first, (void *)(first + shift), kept);
        kfill((void *)(first + kept), blank(c), count * STRIDE);
    } else if (lines < 0) {
        kcopy((void *)(first + shift), (void *)first, kept);
        kfill((void *)first, blank(c), count * STRIDE);
    }
}

static void line_feed(struct console *c)
{
    if (c->row < c->rows - 1) c->row++;
    else con_scroll(c, 0, c->rows - 1, 1);
}

/* How many more lines the rest of a text will certainly scroll. Colour changes do no harm, but any other
   escape sequence may move the cursor, so counting stops there. */
static int lines_ahead(struct console *c, char *text, int n)
{
    char *end = text + n;
    int lines = 0;
    while (text < end && lines < c->rows - 2) {
        int ch = *text++;
        if (ch == '\n') lines++;
        else if (ch == ESC_CHAR) {
            while (text < end && (*text == '[' || *text == ';' || *text >= '0' && *text <= '9')) text++;
            if (text == end || *text != 'm') break;
        }
    }
    return lines;
}

/* A new line on the last row, with n more characters to come. Moving the screen is the slowest part of
   all output, so a long text moves it once by many lines and then fills them in. While the picture slides, a line costs less
   than looking how many there will be. */
static void jump_feed(struct console *c, char *text, int n)
{
    if (!IS_WINDOW(c) && c->page != home_of(c)) {
        line_feed(c);
        return;
    }
    int lines = c->row == c->rows - 1 ? lines_ahead(c, text, n) : 0;
    if (lines == 0) {
        line_feed(c);
        return;
    }
    con_scroll(c, 0, c->rows - 1, lines + 1);
    c->row -= lines;
}

/* ---------------------------------------------------------------- escape sequences */

/* ANSI colours 0..7 as ternary ones: half brightness for 30-37, full for 90-97. */
static char dark[8] = { BLACK, DARKRED, DARKGREEN, OLIVE, DARKBLUE, PURPLE, DARKCYAN, GREY };
static char bright[8] = { GREY, RED, GREEN, YELLOW, BLUE, MAGENTA, CYAN, WHITE };

/* An attribute is three groups of three trits. A mask of 111 at the right place picks one group. */
static void set_part(struct console *c, int weight, int value)
{
    c->attr = c->attr - (c->attr @ (13 * weight)) + value * weight;
}

static int get_part(struct console *c, int weight)
{
    return (c->attr @ (13 * weight)) / weight;
}

static void swap_colours(struct console *c)
{
    int fg = get_part(c, 1);
    set_part(c, 1, get_part(c, 27));
    set_part(c, 27, fg);
    c->reversed = !c->reversed;
}

static void set_colour(struct console *c, int background, int colour)
{
    if (c->reversed) background = !background;
    set_part(c, background ? 27 : 1, colour);
}

/* The style group has three trits: underline or struck through (weight 1), blink or italic (3), bold or dim (9). */
static void set_style(struct console *c, int weight, int value)
{
    int style = get_part(c, 729);
    set_part(c, 729, style - (style @ weight) + value * weight);
}

static void sgr(struct console *c, int n)
{
    if (n == 0) {
        c->attr = DEFAULT_ATTR;
        c->reversed = 0;
    }
    else if (n == 1) set_style(c, 9, 1);
    else if (n == 2) set_style(c, 9, -1);
    else if (n == 3) set_style(c, 3, -1);
    else if (n == 4) set_style(c, 1, 1);
    else if (n == 5) set_style(c, 3, 1);
    else if (n == 9) set_style(c, 1, -1);
    else if (n == 7 && !c->reversed) swap_colours(c);
    else if (n == 22) set_style(c, 9, 0);
    else if (n == 24 || n == 29) set_style(c, 1, 0);
    else if (n == 23 || n == 25) set_style(c, 3, 0);
    else if (n == 27 && c->reversed) swap_colours(c);
    else if (n >= 30 && n <= 37) set_colour(c, 0, dark[n - 30]);
    else if (n == 39) set_colour(c, 0, GREY);
    else if (n >= 40 && n <= 47) set_colour(c, 1, dark[n - 40]);
    else if (n == 49) set_colour(c, 1, BLACK);
    else if (n >= 90 && n <= 97) set_colour(c, 0, bright[n - 90]);
    else if (n >= 100 && n <= 107) set_colour(c, 1, bright[n - 100]);
}

static void erase_line(struct console *c, int how)
{
    int col = c->col < c->cols ? c->col : c->cols - 1;
    int from = how == 0 ? col : 0;
    int to = how == 1 ? col : STRIDE - 1;
    con_touch(c, c->row, c->row);
    kfill((void *)cell_at(c, from, c->row), blank(c), to - from + 1);
}

static void erase_screen(struct console *c, int how)
{
    int here = c->row * STRIDE + (c->col < c->cols ? c->col : c->cols - 1);
    con_touch(c, 0, c->rows - 1);
    if (how == 2) con_clear(c);
    else if (how == 1) kfill((void *)c->page, blank(c), here + 1);
    else kfill((void *)(c->page + 2 * here), blank(c), PAGE_CELLS - here);
}

/* The last character of a sequence says what to do; the numbers before it are in param[]. */
static void run_sequence(struct console *c, int final)
{
    int p = c->param[0];
    int n = p > 0 ? p : 1;
    int col = c->col < c->cols ? c->col : c->cols - 1;
    if (c->private) {
        if (p == 25 && final == 'l') c->shape = -1;
        if (p == 25 && final == 'h') c->shape = 0;
        return;
    }
    switch (final) {
        case 'A': con_goto(c, col, c->row - n); break;
        case 'B': con_goto(c, col, c->row + n); break;
        case 'C': con_goto(c, col + n, c->row); break;
        case 'D': con_goto(c, col - n, c->row); break;
        case 'G': con_goto(c, n - 1, c->row); break;
        case 'H':
        case 'f': con_goto(c, (c->param[1] > 0 ? c->param[1] : 1) - 1, n - 1); break;
        case 'J': erase_screen(c, p); break;
        case 'K': erase_line(c, p); break;
        case 's': c->saved_col = col; c->saved_row = c->row; break;
        case 'u': con_goto(c, c->saved_col, c->saved_row); break;
        case 'm':
            for (int i = 0; i <= c->nparam; i++) sgr(c, c->param[i]);
            break;
    }
}

/* States: 1 after ESC, 2 inside ESC[ ... */
static void escape(struct console *c, int ch)
{
    if (c->esc == 1) {
        c->esc = ch == '[' ? 2 : 0;
        c->nparam = 0;
        c->private = 0;
        kfill(c->param, 0, 9);
    }
    else if (ch >= '0' && ch <= '9') c->param[c->nparam] = c->param[c->nparam] * 10 + ch - '0';
    else if (ch == ';') { if (c->nparam < 8) c->nparam++; }
    else if (ch == '?') c->private = 1;
    else {
        c->esc = 0;
        run_sequence(c, ch);
    }
}

static void control(struct console *c, int ch)
{
    switch (ch) {
        case '\r': c->col = 0; break;
        case '\b': if (c->col > 0) c->col--; break;
        case '\t':
            do {
                if (c->col >= c->cols) { c->col = 0; line_feed(c); }
                con_touch(c, c->row, c->row);
                put_run(cell_at(c, c->col, c->row), " ", 1, c->attr);
                c->col++;
            } while (c->col % 8 && c->col < c->cols);
            break;
        case '\a': sound_start(880); bell_until = ticks + 10; break;
        case ESC_CHAR: c->esc = 1; break;
    }
}

/* ---------------------------------------------------------------- writing */

static void put_text(struct console *c, char *text, int n)
{
    while (n > 0) {
        if (c->esc) {
            escape(c, *text++);
            n--;
            continue;
        }
        if (*text < 32) {
            int ch = *text++;
            n--;
            if (ch == '\n') {
                c->col = 0;
                jump_feed(c, text, n);
            }
            else control(c, ch);
            continue;
        }
        if (c->col >= c->cols) {                /* the wrap that was put off until now */
            c->col = 0;
            line_feed(c);
        }
        int room = c->cols - c->col;
        con_touch(c, c->row, c->row);
        int done = put_run(cell_at(c, c->col, c->row), text, n < room ? n : room, c->attr);
        c->col += done;
        text += done;
        n -= done;
    }
}

/* Nothing interrupts the kernel while it draws, so a long text is written in pieces, and between two of
   them others may run and Ctrl+C is noticed. */
int con_write(struct console *c, char *text, int n)
{
    struct lock *l = con_lock(c->number);
    int left = n;
    /* The short way for one ordinary character, which is what an editor and putchar() write (2026-12-26: 1,999 cycles before,
       with the call). Nobody has the lock, and nothing interrupts the kernel, so there is no need to take it. */
    if (n == 1 && *text >= 32 && !l->held && !c->esc && c->col < c->cols) {
        *(int *)(c->page + 2 * (c->row * STRIDE + c->col)) = *text + 19683 * c->attr;
        if (c->row < c->first) c->first = c->row;
        if (c->row > c->last) c->last = c->row;
        c->col++;
        con_cursor(c);
        return 1;
    }
    for (;;) {
        int part = left < WRITE_CHUNK ? left : WRITE_CHUNK;
        lock(l);
        put_text(c, text, part);
        con_cursor(c);
        unlock(l);
        text += part;
        left -= part;
        if (left <= 0) return n;
        if (current->killed) return E_INTR;
        if (need_resched) yield();
    }
}

void con_puts(struct console *c, char *text)
{
    con_write(c, text, slen(text));
}

static char *number_text(int n)
{
    static char digits[14];
    int i = 13;
    int negative = n < 0;
    if (negative) n = -n;
    digits[i] = 0;
    do {
        digits[--i] = '0' + n % 10;
        n /= 10;
    } while (n);
    if (negative) digits[--i] = '-';
    return &digits[i];
}

void con_number(struct console *c, int n)
{
    con_puts(c, number_text(n));
}

/* ---------------------------------------------------------------- messages of last resort */

/* To the log of the computer that runs the simulator. */
void klog(char *text)
{
    while (*text) __out(PORT_DEBUG, *text++);
}

void panic(char *message, int value)
{
    irq_off();
    klog("PANIC: ");
    klog(message);
    klog(" ");
    klog(number_text(value));
    klog("\n");
    struct console *c = active ? active : &consoles[0];
    if (c->page == 0) c->page = VRAM;       /* so early the chip still shows the page of the BIOS */
    c->esc = 0;
    c->attr = ATTR(WHITE, DARKRED);
    put_text(c, "\n Kernel panic: ", 16);
    put_text(c, message, slen(message));
    put_text(c, " ", 1);
    char *n = number_text(value);
    put_text(c, n, slen(n));
    put_text(c, " \n The system has stopped. ", 27);
    halt_forever();
}

/* ---------------------------------------------------------------- sound */

void sound_start(int hz)
{
    __out(PORT_VOICE, 0);
    __out(PORT_ENVELOPE, 0);
    __out(PORT_WAVE, -1);
    __out(PORT_VOLUME, 6);
    __out(PORT_SIDE, 0);
    __out(PORT_FREQ, hz);
}

void sound_stop(void)
{
    __out(PORT_FREQ, 0);
    side_back();
}

/* From the timer: ends the bell of '\a', which nobody waits for. */
void sound_tick(void)
{
    if (bell_until && ticks >= bell_until) {
        bell_until = 0;
        sound_stop();
    }
}

/* ---------------------------------------------------------------- two pictures */

/* The beam is below the picture: irq.c calls this without interrupts. */
void con_flipped(void)
{
    flipping = 0;
    shown = GRAPHICS + SECOND - shown;
    if (in_front() == doubled) __out(PORT_START, shown);
    wakeup(&flipping);
}

/* Another program with two pictures: nobody else may open one now, he would draw into them. */
int con_reserved(struct console *c)
{
    return doubled && doubled != c;
}

/* A second picture for the running program, black. A window manager that shows graphics on the screen of its window is
   no obstacle: it is told to stop, and paints everything again when it has the screen back. */
static int second_picture(struct console *c)
{
    struct console *manager = IS_WINDOW(c) ? &consoles[c->screen] : NULL;
    win_lend(c);
    if (c->graphics != 1) return E_INVALID;             /* it may have slept */
    for (struct console *other = consoles; other < &consoles[NCON + NWIN]; other++) {
        if (other->graphics && other != c && other != manager) return E_DENIED;
    }
    if (con_reserved(c) || manager && manager->drawing) return E_DENIED;
    kfill((void *)(VRAM + SECOND), -9841 * 19684, 243 * 162 / 2);
    painter = c;
    doubled = c;
    doubled_by = this_program->pid;
    return VRAM + SECOND;
}

/* Sleeps until the picture that waits is on show. */
static int flip_done(void)
{
    int f = irq_off();
    int result = 0;
    while (flipping && result == 0) result = sleep_on(&flipping, 1);
    irq_restore(f);
    return result;
}

static int is_doubled(struct console *c)
{
    return doubled == c && doubled_by == this_program->pid;
}

/* how 1: shows the picture that was just drawn from the start of the next frame on, and returns the address of the
   other one. The first time that is a new one. 0: back to one picture at the usual place, with what is on show now. */
int con_flip(int how)
{
    struct console *c = &consoles[current->console];
    int result;
    if (how < 0 || how > 1 || c->graphics != 1 || __trit(this_program->uses, 0) != 1) return E_INVALID;
    if (this_program->background) return E_DENIED;
    if (doubled != c) return how ? second_picture(c) : VRAM + GRAPHICS;
    if (doubled_by != this_program->pid) return E_DENIED;
    result = flip_done();                               /* another thread was first */
    if (result < 0) return result;
    if (!is_doubled(c)) return E_INVALID;
    if (how == 0 && shown == SECOND) {
        kcopy((void *)(VRAM + GRAPHICS), (void *)(VRAM + SECOND), 243 * 162);
    }
    if (how || shown == SECOND) {
        int f = irq_off();
        flipping = 1;
        beam_watch();
        irq_restore(f);
        result = flip_done();
        if (result < 0) return result;
        if (!is_doubled(c)) return E_INVALID;
    }
    if (how) return VRAM + GRAPHICS + SECOND - shown;
    if (shown == GRAPHICS) one_picture();               /* else another thread has asked for the opposite */
    return VRAM + GRAPHICS;
}
