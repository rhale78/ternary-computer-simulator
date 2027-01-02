/* kbd.c - keyboard and mouse input. The interrupt handler puts key events into the queue of the visible
 * console; programs take them out with kbd_read(). */
#include "kernel.h"

#define DEAF 50         /* ticks after which a program that reads no keys has lost its right to all of them */

static int stalled;     /* the queue was full, so the keyboard interrupt is switched off */
static int stalled_at;  /* since this tick */
static char down[243];  /* 1 for each key that is pressed now, by its code */

static void enable_line(int bit, int on)
{
    int now = __in(PORT_ENABLE);
    __out(PORT_ENABLE, now - (now @ bit) + (on ? bit : 0));     /* clear the trit, then set it */
}

void put_key(struct console *c, int event)
{
    if (!c->stubborn) c->patient_until = 0;     /* a program that got a key will soon show something */
    c->keys[(c->key_head + c->key_count) % KEYQ] = event;
    c->key_count++;
    wakeup(c->keys);
}

/* Has this process started another one in the foreground, on the same console, that is still running? */
int has_foreground_child(struct proc *parent)
{
    for (int i = 1; i < NPROC; i++) {
        struct proc *p = &proctab[i];
        if (p->state && p->state != PROC_ENDED && p->parent == parent->pid && p->leader == p && !p->background
            && p->console == parent->console) return 1;
    }
    return 0;
}

/* Ctrl+C: ends the programs in the foreground of the visible console. A program that has started another
   one is left alone, and one that asked for it with breakmode(0) gets the key instead. */
static int stop_programs(struct console *c)
{
    int stopped = 0;
    int wants_key = 0;
    for (int i = 1; i < NPROC; i++) {
        struct proc *p = &proctab[i];
        if (p->state == 0 || p->state == PROC_ENDED) continue;
        if (p->base == 0 || p->leader != p || p->background || p->console != c->number) continue;
        if (has_foreground_child(p)) continue;
        if (p->nobreak) wants_key = 1;
        else if (!p->killed) {
            proc_kill(p);
            p->killed = stopped ? 1 : 2;        /* 2: this one prints ^C */
            stopped++;
        }
    }
    if (stopped) need_resched = 1;                          /* the user is waiting for it */
    return stopped > 0 && !wants_key;
}

/* Keys the system itself reacts to. Returns 1 when the key is used up. */
static int hot_key(int event)
{
    int code = KEY_CODE(event);
    if (HAS_ALT(event) && code >= KEY_F1 && code < KEY_F1 + NCON) {
        con_switch(code - KEY_F1);
        return 1;
    }
    if (HAS_CTRL(event) && code == 'C') {
        struct console *c = win_for_key(active, event);
        c->key_count = 0;                       /* what was typed ahead belonged to the ended program */
        return stop_programs(c);
    }
    return 0;
}

/* What somebody typed while the ROM was starting the machine. It has looked at these keys, because Esc and F2 mean something
   there, and has left them for us: TYPED in os/bios/rom.h. Once: the next start writes its own. */
#define TYPED    ((int *)-797160)
#define TYPED_IS 118098000

void kbd_init(void)
{
    int count = TYPED[0] - TYPED_IS;
    TYPED[0] = 0;
    for (int i = 0; i < count && count <= 27; i++) put_key(active, TYPED[1 + i]);
}

static int is_plain_modifier(int code)
{
    return code == 16 || code == 17 || code == 18 || code == 20;
}

/* A key can go to the visible screen or to the window that has the focus there. */
/* 2026-12-31: a program that asks which keys are down may never read the queue. For it the queue is never full; what finds no
   room is lost, but no release is. */
static int is_full(struct console *c)
{
    return c->key_count == KEYQ && !c->polls;
}

static int queue_full(void)
{
    return is_full(active) || is_full(win_for_key(active, 0));
}

static void take_key(void)
{
    int event = __in(PORT_KEYDATA);
    int code = KEY_CODE(event);
    int released = KEY_HIGH(event) > 6561 / 2;
    if (code >= 0) down[code] = !released;
    if (released) return;
    if (is_plain_modifier(KEY_CODE(event)) || hot_key(event)) return;
    struct console *c = win_for_key(active, event);
    if (c->key_count < KEYQ) put_key(c, event);
}

void kbd_interrupt(void)
{
    while (__in(PORT_KEYSTATUS) > 0) {
        if (queue_full()) {        /* leave the rest in the keyboard until there is room */
            if (!stalled) stalled_at = ticks;
            stalled = 1;
            enable_line(BIT_KBD, 0);
            return;
        }
        take_key();
    }
}

static void unstall(void)
{
    if (stalled) {
        stalled = 0;
        enable_line(BIT_KBD, 1);
    }
}

/* With a full queue neither Ctrl+C nor Alt+F2 would ever be seen. Someone who holds Ctrl or Alt in that
   situation wants to get out, so the typed-ahead keys are given up. On a screen with windows the keys of the
   window manager must get through as well: when the program in the window has not read anything for a while,
   what is typed for it is lost, and the rest goes where it belongs. Keys for the manager itself wait until it has time:
   nothing would be won if they were lost. */
void kbd_tick(void)
{
    if (!stalled) return;
    if (__in(PORT_KEYMODS) >= MOD_CTRL) {
        active->key_count = 0;
        win_for_key(active, 0)->key_count = 0;
    }
    if (!queue_full()) unstall();
    else if (active->manager && win_for_key(active, 0) != active && ticks - stalled_at > DEAF) {
        while (__in(PORT_KEYSTATUS) > 0) take_key();
    }
}

/* Wakes a program that waits with KEY_OR_MOUSE. */
void con_stir(struct console *c)
{
    c->stirred = 1;
    if (c->wants_mouse) wakeup(c->keys);
}

/* For a program in the background that wants a key or a line. The keys belong to the prompt, so none will come: it waits until
   somebody ends it. */
int kbd_wait_in_vain(void)
{
    int f = irq_off();
    while (sleep_on(&stalled_at, 1) == 0) ;                 /* nobody wakes this channel */
    irq_restore(f);
    return E_INTR;
}

/* The next key event of a console; 0 when there is none and wait is KEY_NOWAIT, or when KEY_OR_MOUSE was asked
   for and it is something else that happened. A program in the background hears no keys. */
int kbd_read(struct console *c, int wait)
{
    if (current->background && wait != KEY_NOWAIT && wait != KEY_OR_MOUSE) return kbd_wait_in_vain();
    int f = irq_off();
    int result = 0;
    if (wait == KEY_WAIT && c->polls) {                     /* somebody reads again, so every key counts */
        if (c->polls != this_program->pid) c->key_count = 0;        /* these were meant for the game that has ended */
        c->polls = 0;
    }
    while (c->key_count == 0 || current->background) {
        if (wait == KEY_NOWAIT || wait == KEY_OR_MOUSE && c->stirred || result < 0) {
            if (wait == KEY_OR_MOUSE) c->stirred = 0;       /* who only looks for a key has not been told about the mouse */
            irq_restore(f);
            return result;
        }
        c->wants_mouse = wait == KEY_OR_MOUSE;
        if (sleep_on(c->keys, 1) < 0) result = E_INTR;
        c->wants_mouse = 0;
    }
    int event = c->keys[c->key_head];
    c->key_head = (c->key_head + 1) % KEYQ;
    c->key_count--;
    unstall();
    irq_restore(f);
    return event;
}

/* SYS_HELD: 1 when the key is down and what is typed goes to this program, otherwise 0. */
int kbd_held(struct console *c, int code)
{
    if (code < 0 || code >= sizeof(down)) return E_INVALID;
    if (current->background) return 0;      /* the keys are not its own, and it must not change what happens to them */
    c->polls = this_program->pid;
    unstall();
    return win_for_key(active, 0) == c && down[code];
}

/* The mouse belongs to the visible console as well, or to a window on it. */
void mouse_interrupt(void)
{
    struct mouse now;
    __in(PORT_MOUSEEVT);                        /* reading this ends the interrupt request */
    now.col = __in(PORT_COL);
    now.row = __in(PORT_ROW);
    now.buttons = __in(PORT_BUTTONS);
    now.wheel = __in(PORT_WHEEL);
    now.px = __in(PORT_PX);
    now.py = __in(PORT_PY);
    if (active->manager && win_mouse(active, &now)) return;
    keep_click(active, &now);
    now.wheel += active->mouse.wheel;           /* it adds up until the program asks */
    active->mouse = now;
    con_stir(active);
}
