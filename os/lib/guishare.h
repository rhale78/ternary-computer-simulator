/* guishare.h - what a program with windows and WIN tell each other. Only for os/lib/gui*.c and os/bin/win/guest.c.

   Both read and write the text page of a console in a window that shows nothing. The kernel lets everybody use such pages.
   In it are two rings of records: requests from the program, events from WIN. Whoever writes a ring moves only `sent` or
   `posted`, whoever reads it only `taken` or `seen`, so no lock is needed. The upper three rows of the page stay free for
   what the program prints and for the last words of the kernel when it crashes. */
#ifndef GUISHARE_H
#define GUISHARE_H

#define GUI_SHARE_AT    480            /* trytes behind the start of the page */
#define GUI_TEXT_ROWS   3
#define GUI_MAGIC       123456789      /* WIN has prepared the page */
#define GUI_REQUESTS    2780
#define GUI_EVENTS      700
#define GUI_RECORD      540            /* the longest record */
#define GUI_PART        480            /* the longest text in one; lists and menus may come in several */

struct gui_share {
    int magic;
    int number;                        /* of the console */
    int sent;                          /* the program will write its next request here ... */
    int taken;                         /* ... and WIN has read up to here */
    int posted;                        /* the same for events: WIN writes ... */
    int seen;                          /* ... and the program has read */
    int wake_at;                       /* dos_millis() at which the program wants to be woken, 0 never */
    int full;                          /* 1: it waits for room in the ring */
    char requests[GUI_REQUESTS];
    char events[GUI_EVENTS];
};

/* A request: its length, what, window, id, so many numbers as gui_numbers says, and a text up to the end. All are trytes.
   A value takes two numbers. The parts of a long text say with FIRST and LAST where they belong. */
enum { R_WINDOW = 1, R_TITLE, R_CLOSE, R_CONTROL, R_TEXT, R_VALUE, R_ITEMS, R_ENABLE, R_MENU, R_CLEAR, R_LINE, R_FILL,
       R_CIRCLE, R_DRAW, R_ABOVE, R_COPY, R_DOTS, R_FOCUS,
       R_KINDS };
#define GUI_NUMBERS { 0, 2, 0, 0, 5, 0, 2, 1, 1, 1, 1, 5, 5, 4, 3, 0, 1, 3, 0 }
#define GUI_HEAD  4
#define PART_FIRST 1
#define PART_LAST  3

/* An event: its length, kind, window, id, a and b with two trytes each, and the text. */
#define GUI_EVENT_HEAD 8

/* Used by both sides, guikey.c */
int  __gui_key(const char *name);      /* "Ctrl+O" -> code + 243 * MOD_, as KEY_HIGH() of its event; 0: no such key */

/* The text screen, guitext.c, takes the same records and makes the same events. */
int  __guitext_start(void);
void __guitext_take(const char *record);
int  __guitext_wait(struct gui_event *e, int until, int forever);
void __guitext_end(void);
void __guitext_draw(void);

extern int __gui_woken;                /* gui_wake() was called */

#endif
