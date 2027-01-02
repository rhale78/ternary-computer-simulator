/* rom.h - what the parts of the ROM know of each other.
 *
 *   bios.asm     the start: processor, memory, screen, disk, boot sector. The vectors, and the way into the services
 *   service.c    the services of INT 16, and the few calls of TernDOS that simple programs need
 *   screen.c     text on the screen, and keys
 *   load.c       finds programs in C:\BOOT and brings them into memory; the settings
 *   menu.c       the start menu and the page of settings
 *   monitor.c    looks into the memory and runs code
 *
 * Nobody can write to a ROM. So there are no variables of the file here, only constants: everything that changes is in
 * struct vars, which has its place at the low end of the RAM. */
#include <sys.h>

#define VARS       ((struct vars *)-797000)
#define ASKED      ((int *)-797100)         /* ASKS and a key: what a program of TernDOS wants after the restart. os/bin/restart */
#define ASKS       118098711
#define TYPED      ((int *)-797160)         /* TYPED_IS + n, and n keys that were typed during the start, for TernDOS: kbd.c */
#define TYPED_IS   118098000
#define FAT_PART   ((char *)-796000)        /* two sectors of the FAT */
#define DIR_PART   ((char *)-794000)        /* one sector of a directory */
#define BOOT_PART  ((char *)-793000)        /* sector 0, for the settings */
#define SCREEN     ((int *)1594323)
#define PROGRAMS   1094                     /* page 2: programs begin here */
#define RAM_TOP    797161

#define COLS 80
#define ROWS 25
#define SECTOR 729
#define ATTR(fg, bg) ((fg) + 27 * (bg))
#define PLAIN  ATTR(0, -13)
#define BRIGHT ATTR(13, -13)
#define TITLE  ATTR(4, -13)
#define GOOD   ATTR(-7, -13)
#define CHOSEN ATTR(-13, 4)
#define ALARM  ATTR(13, -4)

#define PORT_KEYDATA    27
#define PORT_KEYSTATUS  28
#define PORT_VMODE      45
#define PORT_VSTART     46
#define PORT_CURSOR     47
#define PORT_SHAPE      48
#define PORT_DISKSIZE   53
#define PORT_DISKCMD    54
#define PORT_DISKSECTOR 55
#define PORT_DISKADDR   56
#define PORT_DISKCOUNT  57
#define PORT_DISKSTATUS 58
#define PORT_TIMECTL    68
#define PORT_WEEKDAY    69
#define PORT_YEAR       70
#define PORT_MONTH      71
#define PORT_MILLIS     72
#define PORT_SECOND     73
#define PORT_MINUTE     74
#define PORT_HOUR       75
#define PORT_DAY        76
#define PORT_ENVELOPE   80
#define PORT_VOICE      81
#define PORT_FREQUENCY  82
#define PORT_VOLUME     83
#define PORT_WAVE       84
#define PORT_SIDE       85
#define PORT_RANDOM     101
#define PORT_POWER      102
#define PORT_CLOCK      103

#define KEYQ  27
#define MOST  20                            /* programs in the menu */
#define NAME  17

/* They stand in sector 0, behind the boot code. TfsVolume.InstallBoot keeps them. */
#define SETTINGS_AT 700
struct settings {
    char magic[2];                          /* "SE" */
    char start;                             /* START_ */
    char memory;                            /* 1: a short test */
    char sound;                             /* 1: a tone when the machine is ready */
    char name[NAME];                        /* START_PROGRAM: which one */
};
enum { START_SYSTEM, START_MENU, START_MONITOR, START_PROGRAM };

struct vars {
    int  registers[9];                      /* of a program that went wrong: A B C D E X Y FP SP. bios.asm writes here */
    int  epc;
    int  cause;
    int  back;                              /* 1: a program or a mistake has come back. bios.asm writes here, too */
    int  col, row, attr;
    int  shape;
    int  key_head, key_count;
    int  keys[KEYQ];
    char down[243];
    int  fat_sector;                        /* the first one in FAT_PART, 0: none */
    int  first_free;                        /* memory behind the program */
    int  heap;                              /* what of it nobody has yet */
    int  line_left;                         /* of the line that read() gives out piece by piece */
    int  line_at;
    char line[COLS + 1];
    char running[NAME];                     /* the program, "" when there is none */
    int  asked;                             /* F2 or Esc was pressed */
    struct settings settings;
    int  count;                             /* programs in C:\BOOT */
    struct { char name[NAME]; int cluster; int size; } programs[MOST];
};

/* bios.asm */
int  rom_cycles(void);
void rom_flush(void);                       /* new code is in memory */
int  rom_call(int address);                 /* runs code that ends with RET -> A */
int  rom_start(int entry, int stack, int argc, int argv);     /* a program. It never comes back */
int  rom_picture(void);                     /* the name of the machine and its colours */
int  rom_again(void);                       /* an empty stack, and then rom_menu() */

/* screen.c */
int  put(int c);
int  text(char *s);
int  text_in(char *s, int attr);
int  number(int n);
int  padded(int n, int width);              /* right aligned */
int  go(int col, int row);
int  clear(int attr);
int  blank_rows(int from, int to);
int  cursor(int shape);
int  poll(void);                            /* takes the keys out of the keyboard */
int  key(int wait);                         /* an event as in TernDOS, or 0 */
int  read_line(char *to, int size);         /* -> letters, without the end of the line; -1: Esc */
int  wait_ms(int ms);
int  same(char *a, char *b);                /* letters of both sizes are the same */
int  copy_name(char *to, char *from, int size);

/* load.c */
int  disk(int order, int sector, int address, int count);     /* READ or WRITE -> 0 or -1 */
#define READ  1
#define WRITE 2
int  find_programs(void);
int  load_program(int which);               /* starts it. Comes back only with a mistake: a text */
int  read_settings(void);
int  write_settings(void);                  /* 0 or -1 */

/* service.c */
int  get_time(struct datetime *t);
int  set_time(struct datetime *t);          /* -1: there is no such time */
int  sound(int voice, int hertz, int volume);
int  quiet(void);

/* menu.c, monitor.c */
int  rom_menu(void);                        /* returns when TernDOS shall start */
int  rom_settings(void);
int  rom_monitor(void);
int  rom_any_key(void);                     /* waits; 1: it was F2 or Esc */
int  ready_tone(void);
int  is_short_test(void);
