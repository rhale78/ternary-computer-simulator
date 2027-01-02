/* bios.h - the services of the ROM, for programs that run without TernDOS.

   Translate such a program into C:\BOOT, for example with  CC HELLO.C -o C:\BOOT\HELLO.EXE , start the machine again and press Esc
   while it counts its memory. Under TernDOS these functions do not work.

   Most of the C library works there, too: printf, malloc, strings, floats, dos_readkey, dos_sleep, conio.h. What needs files,
   other programs or the network gets E_INVALID. Nothing protects the machine from a mistake: INT, ports and all memory are open. */
#ifndef BIOS_H
#define BIOS_H

#include <sys.h>

/* Foreground and background, -13 (black) to 13 (white). A colour of 0 means: as before */
#define BIOS_COLOR(fg, bg) ((fg) + 27 * (bg))

enum { BIOS_VERSION, BIOS_KHZ, BIOS_RAM, BIOS_UPPER, BIOS_SECTORS, BIOS_FREE };    /* BIOS_FREE: where the memory behind the program begins */
int bios_info(int what);

int bios_char(int c, int color);            /* at the cursor, which goes on. \n \r \b \t work */
int bios_text(const char *text, int color);
int bios_number(int n);
int bios_cursor(int col, int row);          /* col -1: -> 80 * row + col */
int bios_shape(int shape);                  /* -1 hidden, 0 underline, 1 block */
int bios_clear(int color);

int bios_key(int wait);                     /* an event, see KEY_CODE and KEY_CHAR in sys.h; 0 when none waits */
int bios_held(int code);                    /* 1 while this key is down */

int bios_read(int sector, void *to, int count);            /* 729 trytes each. 0, or -1 */
int bios_write(int sector, const void *from, int count);   /* careful: also over the files of TernDOS */

int bios_time(struct datetime *t);
int bios_settime(const struct datetime *t); /* -1: there is no such time */
int bios_millis(void);                      /* since the machine was switched on */
int bios_wait(int milliseconds);
int bios_sound(int voice, int hertz, int volume);          /* voice -1, 0 or 1; until 0 hertz */
int bios_random(void);

int bios_exit(int code);                    /* back to the start menu */
int bios_power(int what);                   /* 1 off, 2 start again */

#endif
