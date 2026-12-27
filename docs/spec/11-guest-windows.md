# 11. Guest windows: programs of their own in WIN

The programs of WIN are parts of WIN. A guest is a process of its own that shows windows on the desktop. The library `<gui.h>` hides how: in WIN the program talks to WIN, on a text console it draws the same windows itself with characters.

## The library

Places and sizes are cells; in WIN a cell is 6 x 14 pixels. All functions return 0 or a number, or a negative error.

```c
int  gui_start(void);                          /* GUI_WIN or GUI_TEXT: where it runs */
int  gui_window(const char *title, int cols, int rows);                  /* -> window */
int  gui_title(int window, const char *title);
int  gui_close(int window);
int  gui_control(int window, int id, int kind, int x, int y, int cols, int rows, const char *text);
int  gui_text(int window, int id, const char *text);       /* label, button, field ... */
int  gui_value(int window, int id, int value);             /* check, choice, list row (-1 none), bar (0 to 100) */
int  gui_items(int window, int id, const char *lines);     /* list: rows, \n between them, \t between columns */
int  gui_enable(int window, int id, int on);
int  gui_focus(int window, int id);                        /* gives the control the keys */
int  gui_menu(int window, const char *lines);              /* "File\n Open\tCtrl+O\n Save\n": GUI_MENU gives the number of the line */
int  gui_message(const char *title, const char *text, const char *buttons);  /* "&Yes|&No" -> 0, 1 ...; Esc: the last */
int  gui_wait(struct gui_event *e, int milliseconds);      /* 1 there is one, 0 the time is over; -1 waits for ever */
int  gui_wake(void);                  /* from another thread: gui_wait() returns 0 at once, or the next one does */
void gui_end(void);

/* on a GUI_CANVAS; colours are those of sys.h; x and y in pixels, gui_canvas_size() tells how many */
int  gui_clear(int window, int id, int color);
int  gui_line(int window, int id, int x1, int y1, int x2, int y2, int color);
int  gui_fill(int window, int id, int x, int y, int width, int height, int color);
int  gui_circle(int window, int id, int x, int y, int radius, int color);        /* a negative radius: filled */
int  gui_draw(int window, int id, int x, int y, const char *text, int color);    /* each letter is 6 x 10; color + STYLE_BOLD + STYLE_UNDERLINE */
int  gui_dots(int window, int id, int x, int y, int count, const char *dots);    /* a row of pixels, three in a tryte */
int  gui_canvas_size(int window, int id, int *width, int *height);

/* made of the functions above */
int  gui_ask(const char *title, const char *text, char *answer, int size);       /* a line of text: 1 OK, 0 Esc */
int  gui_file(const char *title, char *path, const char *pattern, int saving);   /* a file: 1 OK, 0 Esc. "*.PIC;*.BMP": both kinds */
int  gui_copy(const char *text);               /* into the clipboard */
char *gui_load(const char *title, const char *path, int most, int *length);      /* a file as text, or NULL */
int  gui_save(const char *title, const char *path, const char *data, int length);     /* 1, or 0 when it failed */
void gui_help(const char *name);               /* the page C:\HELP\name.TXT */

struct gui_event { int kind; int window; int id; int a; int b; char text[82]; };
enum { GUI_TEXT = 1, GUI_WIN };
enum { GUI_CLICK, GUI_CHANGE, GUI_TAKEN, GUI_KEY, GUI_MOUSE, GUI_MENU, GUI_SIZE, GUI_CLOSE };
enum { GUI_LABEL, GUI_BUTTON, GUI_CHECK, GUI_CHOICE, GUI_FIELD, GUI_LIST, GUI_CANVAS, GUI_BAR };
```

| Event | Fields |
|---|---|
| `GUI_CLICK` | `id`: the button |
| `GUI_CHANGE` | `text`: what a field contains now; `a`: 1 or 0 of a check box or choice, the row of a list |
| `GUI_TAKEN` | Enter or a double click in a list; `a`: the row |
| `GUI_KEY` | a key that no control wanted; `a` as from `dos_readkey`, `id`: the control that has the keys. Enter in a field comes this way |
| `GUI_MOUSE` | a press, move or release on a canvas; `a`, `b`: the place; `text[0]`: the buttons that are down, left 1, right 3; `text[1]`: rows of the wheel |
| `GUI_MENU` | `a`: the number of the line in the text of `gui_menu`, from 0 |
| `GUI_SIZE` | `a`, `b`: the new cols and rows. Only for a window whose `cols` were given as cols + `GUI_GROWS` |
| `GUI_CLOSE` | the user wants to close the window. It is still there: the program decides |

**Limits:** 5 windows at the same time with those of `gui_message`; 60 controls in a window; 81 letters in a field; 30,000 letters and 2,000 rows in a list, 9 tabs in a row; 9 menus with 20 entries; coordinates of a canvas from -9841 to 9841; 20 canvases in a program. In WIN a window has at most 105 x 32 cells, and with a menu 30 rows of them fit on the screen. One of up to 78 x 22 cells fits on both.

**Controls.** The same id again puts a control elsewhere, cols 0 takes it away. A list keeps its rows then, a canvas becomes white. An `&` in a text marks the letter of its key; that of a label is for the control that follows. Choices that were made one after the other belong together. Leave a row free between buttons that stand one above the other: in WIN they are a little higher than their cells. A menu entry whose text is `-` is a line; the key behind a tab (`Ctrl+O`, `F3`, `Shift+Del`) works by itself.

`gui_load` and `gui_save` tell the user themselves what went wrong. The pixels of `gui_dots` lie as in a `.PIC` file: the left one of three in the lowest trits.

**On a text screen** a pixel of a canvas becomes half a cell, 6 x 7 pixels, and letters stand in the nearest cell. The clipboard is only for the program itself there.

## Between the program and WIN

**A shared page, not pipes.** The kernel has nine pipes for all programs, reading one blocks, and a program that is started in a window gets no handles of its starter. So the two sides use memory: the page of a console in a window is ordinary memory that every program may read and write. WIN opens such a console and shows it in no window. The upper three rows stay a text screen of 80 x 3 for what the program prints and for the last words of the kernel; behind them lies `struct gui_share` (`os/lib/guishare.h`) with two rings of records, requests to WIN and events from WIN. The writer of a ring moves only its own index, so no lock is needed.

**Waking.** The program wakes WIN with a call for its own cursor that changes nothing, which the kernel reports to the manager of the window. It does so only when it is about to wait or when its ring is full. WIN wakes the program with `dos_winmouse`, because the program sleeps in `dos_readkey(KEY_OR_MOUSE)`. For a wait with a time limit WIN gets the time and wakes it then.

**Which program is a guest.** `gui_start` contains `.equ __windows, 1`; the assembler puts it into the header of the `.EXE` ([03-toolchain.md](03-toolchain.md)). WIN reads the header.

| Started | What happens |
|---|---|
| in Programs or Files, or with Run and a line without `\| < > & %` or `/?` | WIN sees the mark and starts the program in a console that no window shows |
| from a terminal of WIN, also by a batch file or another program | the variable `GUI=WIN` is in the environment. `gui_start` opens a console with one column; the rows are the number of its own console. WIN recognizes this, prepares the page and types its negative address into the terminal, which no keyboard can do. What the program prints still goes to the terminal |
| anywhere else, or when WIN does not answer within three seconds | windows made of characters |

**What WIN keeps.** The controls, lists and fields, and each canvas as a picture in memory, not as a list of what was drawn: so a window can be painted again without asking the program, and a program that draws without end needs no more memory. The rule that only `W_PAINT` draws holds.

**A bad guest does no harm.**

| The guest | WIN |
|---|---|
| does not read its events | never waits. 270 events are kept beside the ring (27 until 2026-12-26), and when they are full, keys stay in the queue of the kernel for up to five seconds; the oldest mouse movements go first, movements that follow each other become one, and `GUI_CLOSE` is never lost |
| does not answer for 2 seconds after its window should have closed | writes "(no answer)" into the title, and asks at the next attempt whether to end the program |
| floods | spends at most 50 ms on it before the user has his turn |
| sends a wrong record | ends it and says so. Every number is checked, and each record is copied before it is looked at |
| wants more than 200,000 trytes for lists and pictures | ends it and says so |
| ends, crashes or is killed | takes its windows away. What it printed last is shown in a window, unless it runs in a terminal |

While a menu is open or a frame follows the mouse, WIN lets the requests wait. A new window waits while a question of WIN is open. When WIN ends, the kernel ends the programs in its consoles.
