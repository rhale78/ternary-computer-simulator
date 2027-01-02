/* kernel.h - shared by every file of the TernDOS kernel. docs/spec/04-os.md is the contract behind it. */
#ifndef KERNEL_H
#define KERNEL_H

#include <sys.h>

#define VERSION_MAJOR 1
#define VERSION_MINOR 0

#define HZ        100       /* timer ticks per second */
#define SLICE     9         /* ticks a program may run before the next one gets a turn */
#define NPROC     27
#define NHANDLE   27        /* per process */
#define NCON      3         /* screens, Alt+F1 to F3 */
#define NWIN      9         /* consoles in windows; their numbers follow those of the screens */
#define STRIDE    80        /* cells from one row of a text page to the next, whatever is visible of it */
#define NFILE     81        /* open files in the whole system */
#define NNODE     54        /* different disk files open at once */
#define NPIPE     9
#define NLOCK     9
#define NBUF      81        /* disk cache, in sectors */
#define SECTOR    729
#define DIRENTS   27        /* directory entries in a sector */
#define NAMELEN   16
#define PATHMAX   162
#define KSTACK    2187      /* kernel stack of a process, in trytes */
#define PIPESIZE  2187
#define KERNEL_LOAD  -729360
#define PAGE         729        /* what the page guard of the processor can tell apart */
#define USER_LOW     365        /* page 1. Page 0 lies around address 0 and belongs to nobody */
#define USER_HIGH    797161
#define UPPER_LOW    2391485    /* page 3281. The upper RAM; small machines and old snapshots do not have it */
#define UPPER_HIGH   7174453    /* the end of page 9841 */
#define UPPER_SIZE   (UPPER_HIGH - UPPER_LOW + 1)

/* ---- ports, see docs/spec/02-machine.md ---- */
#define PORT_FOUND     -13
#define PORT_TOADD     -12
#define PORT_FROMADD   -11
#define PORT_MOVEVALUE -10
#define PORT_MOVER     -9
#define PORT_MOVEFROM  -8
#define PORT_MOVETO    -7
#define PORT_MOVECOUNT -6
#define PORT_MOVEROWS  -5
#define PORT_PENDING   9
#define PORT_ENABLE    10
#define PORT_PENDING2  126                 /* U24: the same for the lines 9 to 17 */
#define PORT_ENABLE2   127
#define PORT_TIMELEFT  18
#define PORT_RELOAD    19
#define PORT_TIMER     20
#define PORT_KEYDATA   27
#define PORT_KEYSTATUS 28
#define PORT_KEYMODS   29
#define PORT_PY        34
#define PORT_PX        35
#define PORT_COL       36
#define PORT_ROW       37
#define PORT_BUTTONS   38
#define PORT_WHEEL     39
#define PORT_MOUSEEVT  40
#define PORT_BORDER    42
#define PORT_PALDATA   43
#define PORT_PALINDEX  44
#define PORT_MODE      45
#define PORT_START     46
#define PORT_CURSOR    47
#define PORT_SHAPE     48
#define PORT_FRAME     49
#define PORT_DISKSIZE  53
#define PORT_DISKCMD   54
#define PORT_DISKSEC   55
#define PORT_DISKADDR  56
#define PORT_DISKCNT   57
#define PORT_DISKSTAT  58
#define PORT_HOSTGO    63
#define PORT_HOSTREQ   64
#define PORT_TIMECTL   68                  /* U23: + switches on, - off, 0 leaves it as it is */
#define   TIME_HOLD    1                   /* the clock stands, to be set */
#define   TIME_ALARM   3                   /* 69 to 76 are the alarm, not the time */
#define   TIME_ARMED   9
#define   TIME_RANG    27
#define   TIME_HOST    81                  /* the time of the host again */
#define PORT_WEEKDAY   69
#define PORT_YEAR      70
#define PORT_MONTH     71
#define PORT_MILLIS    72
#define PORT_SECOND    73
#define PORT_MINUTE    74
#define PORT_HOUR      75
#define PORT_DAY       76
#define PORT_VOICE     81
#define PORT_FREQ      82
#define PORT_VOLUME    83
#define PORT_WAVE      84
#define PORT_SIDE      85
#define PORT_ENVELOPE  80
#define PORT_EVENT     98
#define PORT_DEBUG     99
#define PORT_POST      100
#define PORT_SECRET    97
#define PORT_RANDOM    101
#define PORT_STATION   107
#define PORT_POWER     102
#define PORT_KHZ       103

/* Interrupt lines, as the trit each one has in PENDING and ENABLE. */
#define LINE_TIMER 0
#define LINE_KBD   1
#define LINE_DISK  2
#define LINE_MOUSE 3
#define LINE_SERIAL 5
#define LINE_NET   6
#define LINE_COUNTERS 7
#define LINE_PINS  8
#define LINE_BLOCKS 10
#define LINE_WATCH 12
#define LINE_ALARM 9                        /* from here on in U24, whose trits begin with 1 again */
#define BIT_TIMER  1
#define BIT_KBD    3
#define BIT_DISK   9
#define BIT_MOUSE  27
#define BIT_SERIAL 243
#define BIT_NET    729
#define BIT_COUNTERS 2187
#define BIT_PINS   6561
#define BIT2_ALARM 1
#define BIT2_BLOCKS 3
#define BIT2_WATCH 27

/* ---- trap.asm ---- */
/* What trap_entry leaves on the kernel stack. */
struct trapframe { int efl; int epc; int e; int d; int c; int b; int a; int x; int y; int fp; int sp; };

int  irq_off(void);
int  checksum(int *result, char *bytes, int count);          /* binary.c */
void irq_restore(int flags);
void irq_on(void);
void cpu_idle(void);
void flush_caches(void);
void halt_forever(void);
void context_switch(int *save_sp, int new_sp);
void kcopy(void *to, void *from, int n);
void kfill(void *to, int word, int words);
int  put_run(int cell, char *text, int n, int attr);
void trap_exit(void);
void guard_clear(void);
void irq_init(void);                /* irq.c */
void beam_watch(void);
int  tick_left(void);
void kthread_entry(void);
void idle_hlt(void);
extern int kernel_end[];

/* ---- block.c: the block mover for programs ---- */
int  block_move(struct blockmove *m);       /* 0, or E_INTR when it had to stop half way */
void block_interrupt(void);
extern char moving;                         /* the chip works, and who gave the order is asleep */
void block_settle(void);                    /* then, before memory changes hands: it may still write there */
int  may_move(struct blockmove *m);         /* syscall.c: every row belongs to the current program */
int  block_find(int at, int count, int what, int how);      /* a place from 0 to count, or E_INTR */
int  may_look(int at, int count, int what, int how);        /* syscall.c, too */

/* ---- sched.c: processes and locks ---- */
struct file;

/* One line of the process table `proctab`. The first eight words are struct procinfo of sys.h.
   The web debugger reads this table from memory; the layout is documented in docs/spec/04-os.md. */
struct proc {
    int pid;                /*  0 */
    int parent;             /*  2 */
    int state;              /*  4  0 free, else PROC_... */
    int console;            /*  6 */
    int base;               /*  8  load address, 0 for kernel processes */
    int size;               /* 10  of the whole block: image, variables, stack */
    int ticks;              /* 12  processor time used */
    char *name;             /* 14 */
    int channel;            /* 16  address of the thing it sleeps on, 0 when awake */
    int lock;               /* 18  1 + index in locktab of the lock it waits for, 0 none */
    int wake_at;            /* 20  tick at which sleep() ends, 0 none */
    int exitcode;           /* 22 */
    int killed;             /* 24  must end as soon as it leaves the kernel */
    int background;         /* 26 */
    int nobreak;            /* 28  Ctrl+C is an ordinary key for it */
    int ksp;                /* 30  saved kernel stack pointer */
    int kstack;             /* 32  lowest address of its kernel stack */
    int stackfloor;         /* 34  end of its variables: SP must stay above */
    int slice;              /* 36  ticks left before others get a turn */
    int interruptible;      /* 38  a kill may cut its sleep short */
    int uses;               /* 40  USES_..., added together */
    char nametext[18];      /* 42 */
    struct file *handles[NHANDLE];
    char cwd[PATHMAX];
    int trusted;            /* 276  it may do everything, see exec.c */
    struct proc *leader;    /* 278  the main thread of its program. What all threads share is there only: handles, cwd, uses, nobreak */
    int threads;            /* 280  leader: how many others there are that have not ended */
    int ending;             /* 282  leader: 1 the program is ending, 2 it was cut short. exitcode is decided */
    int stacktop;           /* 284  SP must stay at or below */
    int waits;              /* 286  WAITS_... for something in the memory of the program, 0 none */
    int *wait_at;           /* 288  the address of that */
    int wait_turn;          /* 290  who has the lowest number waits longest */
    int *wait_mutex;        /* 292  the mutex it wants back after a condition */
    int swap, swapped;      /* 294, 296  leader: see before_user() */
    int *own;               /* 298  leader: the word that every thread has for itself */
    int own_value;          /* 300  its value while the thread does not run */
    int *me;                /* 302  leader: where each thread finds its name for mutexes, NULL in programs from before 2026-12-25, 16:00 */
    int got;                /* 304  what the call returns that waits: 1 with a mutex whose owner has ended */
};

#define this_program (current->leader)
#define MAIN_THREAD 1       /* the name of every main thread for mutexes; the others have their number, and 1 is SYSTEM */

#define USES_GRAPHICS 1     /* it switched its console to graphics */
#define USES_PAGE     3     /* it asked for the address of its text page, so it may write there by itself */
#define USES_MOUSE    9     /* it asked for the mouse, as every full-screen program does */
#define USES_WINDOWS  27    /* it manages windows */

/* A sleeping mutex, one line of `locktab`. Exactly 27 trytes. */
struct lock {
    char name[16];          /*  0 */
    int owner;              /* 16  pid, meaningful while held */
    int waiters;            /* 18  processes asleep on it now */
    int acquired;           /* 20  times taken */
    int contended;          /* 22  times somebody had to wait for it */
    int since;              /* 24  tick when it was taken */
    char held;              /* 26 */
};

extern struct proc proctab[NPROC];
extern struct lock locktab[NLOCK];
extern struct proc *current;
extern struct proc *proc_end;       /* behind the last line of proctab that was ever used */
extern int sharing;                 /* the running program has several threads: this_program->threads, at hand */
extern int tick_cycles;             /* timer period in processor cycles */
extern int ticks;
extern int need_resched;

#define tfs_lock     (&locktab[0])
#define disk_lock    (&locktab[1])
#define host_lock    (&locktab[2])
#define sound_lock   (&locktab[3])
#define load_lock    (&locktab[4])
#define con_lock(n)  (&locktab[5 + ((n) < NCON ? (n) : NCON)])       /* all windows share one */

void sched_init(void);
struct proc *proc_new(char *name, int console);
int  proc_room(void);
struct proc *proc_find(int pid);
void proc_start_kernel(struct proc *p, void (*entry)(void));
void proc_start_user(struct proc *p, int entry, int sp, int argc, int argv);
void proc_exit(int code, int cut_short);        /* cut_short: it did not want to end */
void proc_ending(int code, int cut_short);
void proc_kill(struct proc *p);                 /* with all threads of its program */
int  proc_wait(int pid);
void schedule(void);
void yield(void);
int  others_ready(void);
void wake(struct proc *p);
void thread_end(int code);
int  sleep_on(void *channel, int interruptible);
int  sleep_ticks(int n);
void wakeup(void *channel);
void timer_tick(int from_user);
void lock(struct lock *l);
void unlock(struct lock *l);

/* ---- mem.c ---- */
struct arena;
extern struct arena kernel_heap;
extern struct arena user_heap;      /* all program memory: the RAM and, for what does not fit there, the upper RAM */
#define LIBRARY -2          /* the owner of the code of shared libraries: everybody may read it, only trusted programs change it. trap.asm knows the number, too */
#define BEING_LOADED -1     /* the owner of a program that is still on its way into memory: nobody. Until 2027-01-01 it was 1, everybody */
extern char page_owner[];           /* of the pages 0 to 1093 and behind them 3281 to 9841: 0 nobody, 1 everybody, else a pid */
#define UPPER_PAGE   3281
#define LOW_PAGES    1094
#define UPPER_PAGES  6561
#define OWNER_AT(page) ((page) < LOW_PAGES ? (page) : (page) - UPPER_PAGE + LOW_PAGES)   /* its place in page_owner[] */
#define PAGE_OF(address) ((address) >> 6)       /* rounds to the nearest, and so do pages */
void mem_init(void);
int  is_memory(int address);        /* trap.asm */
int  mem_alloc(struct arena *a, int size, int owner);
int  mem_alloc_high(struct arena *a, int size, int owner);
int  mem_free(struct arena *a, int address, int owner);
int  mem_fence(int address, int owner);
int  mem_own(int behind, int *length, int owner);
void mem_free_owner(struct arena *a, int owner);
void mem_give(int address, int owner);
int  mem_repair(struct arena *a, int owner);
void mem_info(struct meminfo *info);
int  mem_size(int address);
int  mem_stack(int size, int owner, int *top);
int  mem_free_stack(int floor, int owner);
int  kalloc(int size);              /* cleared; panics when the kernel heap is empty */
int  slen(char *s);
void scopy(char *to, char *from, int max);
int  same_name(char *a, char *b);
int  upper(int c);

/* ---- library.c ---- */
struct library;
struct binding {                    /* a shared library in use by a program */
    struct library *library;
    int *word;                      /* its base word: schedule() puts the next number there */
    int variables;                  /* where this program has its variables */
};
#define NBINDING 9                  /* libraries of one program */
extern struct binding bindings[][NBINDING + 1];     /* of every process, behind them a NULL. Not in struct proc: debuggers know its size */
#define BINDINGS(p) (bindings[(p) - proctab])
struct library_record {             /* a library in a list of those that are needed. Behind it stand its three lists of places */
    char id[12];                    /* name and version */
    int checksum, variables, calls, addresses, own;
    char digest[16];                /* half a SHA-256, for STORE */
};
int  library_bind(struct library_record *want, int at, int room, struct binding *bound);
int  library_address(struct library *l);
void library_leave(struct binding *bound);
int  library_forget(void);
int  library_used(struct proc *p, int page);
int  read_all(struct file *f, char *to, int n);     /* exec.c */

/* ---- console.c, line.c ---- */
#define KEYQ     81
#define LINEMAX  243
#define HISTORY  16

#define CLICKS    9
#define CLICK_AGE 5000              /* milliseconds */

/* Consoles 0 to NCON - 1 are the screens, with their pages in video memory. The others are windows: their pages
   lie in ordinary memory, and a program, the window manager, shows them on its own screen. */
struct console {
    int number, page;               /* page: address of its first cell. Kernel only: programs ask dos_coninfo, which calls con_home */
    int col, row;                   /* col = cols means: wrap before the next character */
    int attr, shape, graphics;      /* graphics: the video mode, 0 for text */
    int reversed;                   /* ESC[7m is on: the colours in attr are swapped */
    int esc, nparam, param[9], private;
    int saved_col, saved_row;
    int keys[KEYQ], key_head, key_count;
    int polls;                      /* pid of the program that asks which keys are down, see kbd_held(); 0 for none */
    struct mouse mouse;
    struct mouse clicks[CLICKS];    /* what buttons did and the program has not asked for yet, the oldest first */
    int click_times[CLICKS], click_count;
    int mouse_user;                 /* pid of the program that asks for the mouse, 0 for none */
    int reading;                    /* pid of the process that edits a line here */
    char line[LINEMAX + 3];
    int line_len, line_pos;         /* finished line waiting to be fetched, and how far */
    char *history;                  /* HISTORY lines of LINEMAX + 1 */
    int hist_count, hist_next;
    int shell;                      /* pid of its COMMAND.EXE */
    int line_owner;                 /* pid of the process that read the first piece of the line */
    int cols, rows;                 /* visible size */
    int line_col, line_row;         /* where the line begins on the screen */
    int stirred, wants_mouse;       /* the mouse or the size changed; somebody waits for that */
    char colours[27];               /* of its fine picture, while that is not on show */
    int colour;                     /* the one its program has chosen to change */
    int held;                       /* a mouse button went down here, so the mouse stays ours until it is up */

    /* a screen with a window manager, see window.c */
    struct proc *manager;           /* also in each of its windows */
    int focus;                      /* the window that gets the keys, 0 for none */
    int mouse_time;                 /* when the event that its program has asked for last has happened, in milliseconds */
    int full;                       /* the window whose program shows graphics on the whole screen */
    int own_keys[27], own_count;    /* keys that never go to a window */
    int waiting;                    /* the manager sleeps in winwait() */
    int writers;                    /* programs here that know the address of the page: then it stays where it is */
    int slid;                       /* lines that were moved since the page was at home, up to SLOW_START */
    int got_mouse, got_change, got_writing;     /* what it will be told */
    int output_at;                  /* tick from which it may be told of new output, or NEVER */
    int last_look;                  /* tick at which it was told the last time */
    int drawing;                    /* it has asked for the picture memory and may be drawing in it, until it waits again */
    int lending;                    /* a program in a window wants to show graphics: no more drawing */

    /* a window */
    int screen;                     /* the console on which it is shown */
    int left, top;                  /* the place of its first cell there, while it has the focus */
    int closing;                    /* it goes away with its last program */
    int first, last;                /* rows written since the manager looked */
    int maybe;                      /* a program that writes into the page by itself has run ... */
    int patient_until;              /* ... which the manager wants to know only from this tick on */
    int stubborn;                   /* not even a key makes that earlier */
    int stale;                      /* front and programs must be counted again */
    int opener;                     /* pid of the program that has opened it, until something runs there */
    int coming;                     /* programs for it that are being read from the disk */
    struct proc *front;
    int programs;
};

#define NEVER 193710244

extern struct console consoles[NCON + NWIN];
extern struct console *active;

void con_init(void);
int  con_write(struct console *c, char *text, int n);
void con_puts(struct console *c, char *text);
void con_number(struct console *c, int n);
void con_switch(int n);
void con_home(struct console *c);
void con_pages_home(void);
void con_cursor(struct console *c);
void con_goto(struct console *c, int col, int row);
void con_scroll(struct console *c, int top, int bottom, int lines);
void con_clear(struct console *c);
void con_setmode(struct console *c, int graphics);
void con_colour(int port, int value);
int  con_flip(int how);
void con_flipped(void);
int  con_reserved(struct console *c);
extern int flipping;                /* a finished picture waits for the pause of the beam */
void con_reset(struct console *c);
void con_rescue(struct console *c);
void con_forget_line(struct console *c, int pid);
int  con_readline(struct console *c, char *buf, int n);
void panic(char *message, int value);
void klog(char *text);
void sound_start(int hz);
void sound_stop(void);
void sound_tick(void);

void con_touch(struct console *c, int top, int bottom);

#define DEFAULT_ATTR ATTR(GREY, BLACK)

/* ---- window.c ---- */
#define IS_WINDOW(c) ((c)->number >= NCON)
struct console *win_for_key(struct console *s, int event);
int  win_mouse(struct console *s, struct mouse *now);
void keep_click(struct console *c, struct mouse *now);
int  next_click(struct console *c, struct mouse *m, int pid);
int  win_hand_on(int n, struct mouse *m);
int  con_picture(void);
int  win_type(int n, int event);
void win_lend(struct console *w);
void put_key(struct console *c, int event);
void win_output(struct console *w, int sure);
void win_ran(struct proc *p);
void win_spoiled(struct console *s);
void win_graphics(struct console *w);
struct proc *win_early(void);
void win_started(int console);
void win_left(int console);
void win_manager_ends(void);
void win_opener_ends(int pid);
void win_coming(int console, int n);
int  win_may_start(int console);
int  win_open(int cols, int rows);
int  win_close(int n);
int  win_size(int n, int cols, int rows);
int  win_focus(int n, int col, int row);
int  win_keys(int *keys, int count);
int  win_info(int n, struct wininfo *info, int patience);
int  win_wait(int ms);

/* ---- kbd.c ---- */
void kbd_init(void);
void kbd_interrupt(void);
void kbd_tick(void);
int  kbd_read(struct console *c, int wait);
int  kbd_held(struct console *c, int code);
int  kbd_wait_in_vain(void);
void mouse_interrupt(void);
void con_stir(struct console *c);
int  has_foreground_child(struct proc *parent);

/* ---- disk.c ---- */
struct buf { int sector; int dirty; int used; int late; char data[SECTOR + 1]; };   /* one spare: cleared by words */
void disk_init(void);
void disk_interrupt(void);
int  disk_transfer(int command, int sector, void *address, int count);
struct buf *buf_get(int sector);        /* reads it when it is not cached */
int buf_failed(struct buf *b);          /* the disk could not read it; the data are zeros */
struct buf *buf_new(int sector);        /* cleared, not read */
struct buf *buf_cached(int sector);     /* NULL when it is not cached */
void buf_dirty(struct buf *b);          /* set b->late as well for a sector of a directory */
int  buf_save(struct buf *b);           /* to the disk now, if it is dirty */
int  buf_aside(int from, int to, int count);    /* before the disk copies sectors by itself */
void buf_drop(int sector);              /* its cluster was freed: forget it, even if dirty */
int  buf_flush(void);
extern int disk_dirty_count, disk_last_write;

/* ---- file.c ---- */
#define F_FREE    0
#define F_CONSOLE 1
#define F_NULL    2
#define F_DISK    3
#define F_HOST    4
#define F_PIPEIN  5     /* the end one reads from */
#define F_PIPEOUT 6
#define F_NET     7     /* a port of the network; con is its place in the table of ports */
#define F_MUTEX   8     /* a mutex with a name; con is its place in the table of shared.c */
#define F_INET    9     /* a port of TCP/IP; con is its place in the table of inet.c */
#define F_SERIAL  10    /* the serial port */

struct node;
struct pipe { int readers; int writers; int head; int count; int data; };

struct file {
    int kind, refs, mode, pos;
    struct node *node;
    struct pipe *pipe;
    int host;                       /* handle of the host bridge */
    int undo;                       /* host: closing brings the old file back; 2: and removes a new one */
    int con;
    int chain_index, chain_cluster; /* where the last access was, so that reading on is quick */
};

int  device_name(char *path);
int  file_open(char *path, int mode, struct file **result);
struct file *file_console(int con);
struct file *file_of(int kind, int place);          /* F_NET, F_MUTEX, F_INET */
void file_ref(struct file *f);
int  file_close(struct file *f);
int  file_discard(struct file *f);
int  file_undo(struct file *f, int also_new);
int  file_read(struct file *f, char *buf, int n);
int  file_write(struct file *f, char *buf, int n);
int  file_seek(struct file *f, int offset, int from);
int  file_pipe(struct file **ends);
void delete_temporaries(int pid);       /* syscall.c */
int  make_path(char *out, char *path);  /* absolute, tidy; returns 0 for C:, 1 for H:, or an error */

/* ---- tfs.c ---- */
int  tfs_mount(void);
int  tfs_open(char *path, int mode, struct file *f);
int  tfs_close(struct file *f);
int  tfs_undo(struct file *f, int also_new);
int  tfs_read(struct file *f, char *buf, int n);
int  tfs_write(struct file *f, char *buf, int n);
int  tfs_copy(struct file *from, struct file *to, int n);
int  tfs_size(struct file *f);
int  tfs_delete(char *path);
int  tfs_rename(char *from, char *to);
int  tfs_replace(char *from, char *to);
int  tfs_mkdir(char *path);
int  tfs_rmdir(char *path);
int  tfs_stat(char *path, struct dirent *entry);
int  tfs_readdir(char *path, int index, struct dirent *entry);
int  tfs_setattr(char *path, int attr);
int  tfs_deleted(char *path, int from, struct dirent *entry);
int  tfs_undelete(char *path, int number);
int  tfs_sync(void);
int  tfs_settle(void);
int  tfs_dirty(void);
void tfs_info(struct diskinfo *info);
int  inside(char *path, char *dir);     /* is path the directory dir or something below it? */

/* ---- net.c ---- */
void net_init(void);
void net_interrupt(void);
int  net_info(struct netinfo *info);
int  net_name(char *name);
int  net_open(int number);
void net_close(int port);
int  net_send(int port, struct netmsg *m);
int  net_receive(int port, struct netmsg *m, int ms);
#define NETFRAME 364                   /* the longest frame with its check tryte */
#define NETHEAD  4                     /* stations and ports in front of the data */
struct packet { struct packet *next; int length; int local; char data[NETFRAME]; };        /* local: only for inet.c */
#define FROM_NET  0                     /* values of local: from another station, */
#define FROM_SELF 1                     /* a datagram that has never left the computer, */
#define FROM_LINE 2                     /* from the serial line */
struct packet *net_arriving(void);              /* for something that has arrived; NULL: there is none */
struct packet *net_packet(int wait);            /* to send something; NULL: there is none, or the program was ended */
void net_free(struct packet *p);
void net_ship(struct packet *p, int station);   /* an IP datagram to the port 4 there */

/* ---- inet.c ---- */
int  inet_begin(void);
int  inet_pid(void);
void inet_arrive(struct packet *p);
int  inet_open(int protocol, int port, char *ip, int other);
void inet_close(int index);
int  inet_send(int index, struct inetmsg *m);
int  inet_receive(int index, struct inetmsg *m, int ms);
int  inet_state(int index, int state);
int  inet_info(int what, int index, void *to);
void wall_time(struct datetime *t);     /* walltime.c */
int  set_wall_time(struct datetime *t);
int  wait_until(struct datetime *when);
void alarm_interrupt(void);
int  inet_route(int what, int value);

/* ---- pins.c ---- */
void pins_interrupt(void);
void counters_interrupt(void);
int  pins_mode(int which);
int  pins_write(int which, int levels);
int  pins_read(void);
int  pins_wait(int which, int ms);
int  counter_start(int n, int period, int compare, int how);
int  counter_stop(int n);
int  counter_read(int n);
int  counter_wait(int n, int ms);
void pins_leave(int pid);
void voices_leave(int pid);

/* ---- watch.c ---- */
int  watch_place(int place, int address, int trytes, int kind);
int  watch_wait(struct touch *to, int ms);
int  watch_count(int which);
void watch_interrupt(int epc);
void watch_leave(int pid);
void watch_freed(int address, int trytes, int owner);

void side_back(void);
int  sys_beep(int hz, int ms, int volume, int voice);
int  sys_voice(int voice, int what, int value);
int  sys_sleep(int ms);
void counter_lend(int first, int period);
void counter_return(void);

/* ---- serial.c ---- */
#define NO_TRYTE -20000                 /* no tryte has this value */
extern int serial_user;                 /* 0: the port is free */
void serial_interrupt(void);
void serial_tick(void);
void serial_go(void);
int  serial_open(int user);             /* a pid, or SERIAL_IP */
void serial_close(void);
int  serial_receive(char *to, int n, int ms);
int  serial_send(char *from, int n);
int  serial_set(int rate, int round);
int  serial_info(struct serialinfo *info);

/* ---- serialip.c ---- */
#define SERIAL_IP -1                    /* the port belongs to TCP/IP */
int  serialip_switch(int on);
int  serialip_side(void);
int  serialip_next(void);
void serialip_hear(int tryte);
void serialip_tick(void);
int  serialip_wait(void);
int  serialip_full(void);
void serialip_ship(struct packet *p);

/* ---- host.c ---- */
#define HOST_OPEN    1
#define HOST_CLOSE   2
#define HOST_READ    3
#define HOST_WRITE   4
#define HOST_SEEK    5
#define HOST_STAT    6
#define HOST_LIST    7
#define HOST_DELETE  8
#define HOST_MKDIR   9
#define HOST_RMDIR   10
#define HOST_RENAME  11
#define HOST_REPLACE 12
#define HOST_SETATTR 13
#define HOST_DISCARD 14
#define HOST_FORM    15
int  host_call(int op, int handle, void *p1, int n, void *p2);
int  host_path_call(int op, char *path, int n, void *p2);
int  host_rename(int op, char *from, char *to);     /* HOST_RENAME or HOST_REPLACE */
int  host_open(char *path, int mode, int form);      /* form: O_BYNAME to O_TRITS, or 0 */

/* ---- exec.c ---- */
int  spawn(char *path, char **argv, int background, int *handles, int console);
void announce(int kind, struct proc *p, char *path);
void announce_now(int kind, struct proc *p, char *path);
void announce_library(int kind, int base, int size, char *path);

/* ---- thread.c: threads, and what they wait for ---- */
int  thread_start(struct newthread *wanted, int *me);
int  thread_exit(int code);
int  thread_join(int number);
int  thread_self(void);
int  thread_info(int index, struct threadinfo *info);
int  thread_uses(int from, int size);
void thread_note(int writes, int from, int size);
void thread_done(void);
void thread_leaves(void);                   /* the mutexes of a thread that ends go to those who wait */
int  mutex_lock(int *m, int trying);
int  mutex_free(int *m);
int  sem_wait(int *s);
int  sem_post(int *s);
int  cond_wait(int *c, int *m);
int  cond_wake(int *c, int all);
void hand_over(struct proc *p, int got);        /* it has what it waited for */

/* ---- shared.c: mutexes with a name ---- */
int  shared_open(char *name, int how);
void shared_close(struct file *f);
int  shared_take(struct file *f, int ms);
int  shared_give(struct file *f);
void shared_leaves(void);
struct proc *shared_owner(struct proc *p);
int  shared_info(int index, struct mutexinfo *info);

/* ---- syscall.c ---- */
int  bad_buffer(void *address, int n);
int  bad_source(void *address, int n);
int  not_readable(void *address, int n);
int  bad_name(char *name);
int  now_millis(void);

#endif
