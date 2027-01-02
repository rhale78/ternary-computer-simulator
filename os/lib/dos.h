/* dos.h - every TernDOS system call as a function, and helpers for paths, wildcards and starting programs.
   All of them return the kernel's result: negative numbers are the E_ errors of sys.h; strerror() names them. */
#ifndef DOS_H
#define DOS_H

#include <sys.h>

#define PATH_MAX 162

/* --- processes --- */
int   dos_exit(int code);
int   dos_spawn(const char *path, char **argv, int flags, int *handles);   /* plain system call, no environment */
int   dos_wait(int pid);                         /* waits, returns the exit code */
int   dos_getpid(void);
int   dos_kill(int pid);
int   dos_sleep(int milliseconds);
int   dos_yield(void);
int   dos_breakmode(int on);                     /* 0: Ctrl+C becomes an ordinary key; returns the old mode */
int   dos_procinfo(int index, struct procinfo *info);

/* --- memory --- (malloc is usually the better choice) */
void *dos_alloc(int size);
int   dos_free(void *block);
int   dos_meminfo(struct meminfo *info);

int   dos_blockmove(const struct blockmove *move);        /* the block mover of the board copies or fills a rectangle:
                                                    2.4 cycles a tryte and 2200 for the call. memcpy uses it by itself.
                                                    E_INVALID: a row is not in our memory, and nothing was written */
int   dos_blockfind(const void *at, int count, int what, int how);      /* and looks for something. how: FIND_VALUE, FIND_OTHER:
                                                    the first tryte that is `what`, or is not. FIND_DIFFERENCE: the first one that
                                                    differs from the block at address `what`. -> trytes before it, count: none */

/* --- files --- */
int   dos_open(const char *path, int mode);      /* O_READ O_CREATE O_RDWR O_APPEND, for drive H also + O_TEXT ... */
int   dos_form(int handle);                       /* what drive H takes the file for: FORM_TEXT ...; 0 on other drives */
int   dos_opencopy(const char *path, int mode, int from);  /* for a copy of the open file `from`: bytes of drive H stay bytes */
int   dos_close(int handle);
int   dos_discard(int handle);                    /* closes, and an O_CREATE file has its old content again, or is gone */
int   dos_read(int handle, void *to, int count);
int   dos_write(int handle, const void *from, int count);
int   dos_seek(int handle, int offset, int from);
int   dos_filecopy(int from, int to, int count);  /* the disk copies up to count trytes by itself, from one open file of drive C to
                                                    another, and moves both places on. -> trytes, or 0 when it cannot: at the end
                                                    of `from`, for other drives and devices, or when a place is not the beginning
                                                    of a sector (a multiple of 729). Then dos_read and dos_write do it */
int   dos_delete(const char *path);
int   dos_deleted(const char *folder, int from, struct dirent *entry);     /* what was deleted there: from = 0, then
                                                    the last answer; 0 at the end. reserved[0] is 1 if it can come back */
int   dos_undelete(const char *path, int number);  /* number: the answer of dos_deleted. The name may be another one */
int   dos_rename(const char *from, const char *to);
int   dos_replace(const char *from, const char *to);       /* the same, but a file `to` may be there and is gone then */
int   dos_temporary(const char *path);            /* this file goes when the program ends, also with Ctrl+C */
int   dos_mkdir(const char *path);
int   dos_rmdir(const char *path);
int   dos_chdir(const char *path);
int   dos_getcwd(char *path);
int   dos_stat(const char *path, struct dirent *entry);
int   dos_readdir(const char *path, int index, struct dirent *entry);
int   dos_setattr(const char *path, int attributes);
int   dos_dup(int handle);
int   dos_pipe(int *handles);                    /* handles[0] reads, handles[1] writes */
int   dos_diskinfo(int drive, struct diskinfo *info);     /* 'C'; drive H has no size and gives E_FAILED */
int   dos_sync(void);

/* --- console --- (conio.h has more) */
int   dos_coninfo(struct coninfo *info);
int   dos_consize(struct coninfo *info);         /* the same without the page, which is 0: a long output is four times as fast then */
int   dos_gotoxy(int col, int row);              /* both from 0 */
int   dos_setcolor(int attribute);
int   dos_clear(void);
int   dos_cursor(int shape);                     /* -1 hidden, 0 underline, 1 block */
int   dos_readkey(int wait);                     /* KEY_NOWAIT KEY_WAIT KEY_OR_MOUSE */
int   dos_mouse(struct mouse *info);
int   dos_held(int code);                         /* 1 while the key with this KEY_ code is down and the program is in front, otherwise 0 */
int   dos_stir(void);                            /* a thread that waits in dos_readkey(KEY_OR_MOUSE) gets 0 */
int   dos_mousetime(void);                       /* when what dos_mouse() told last has happened, as dos_millis() counts */
int   dos_setmode(int mode);                     /* 0 text, 1 graphics, 2 fine graphics */
int   dos_flip(int how);                         /* graphics: 1 shows what was drawn and returns the other picture, 0 ends that */
int   dos_scroll(int top, int bottom, int lines);

/* --- consoles in windows --- for a window manager such as DESK. A window is a console with a number above 2 whose
   page lies in ordinary memory. Programs start in it with the flag SPAWN_ON(window) of dos_spawn and spawn_with.
   A program that runs in a window may open another one; the manager is told and takes it over. */
int   dos_winopen(int cols, int rows);           /* returns its number; the caller becomes the manager */
int   dos_winclose(int window);                  /* ends the programs in it */
int   dos_winsize(int window, int cols, int rows);
int   dos_winfocus(int window, int col, int row);        /* gets the keys and the mouse; its first cell is there. 0: nobody */
int   dos_winkeys(const int *keys, int count);   /* at most 27 keys that always come to the manager: WIN_KEY(code, mods) */
int   dos_wininfo(int window, struct wininfo *info, int patience);       /* see docs/spec/04-os.md */
int   dos_winwait(int milliseconds);             /* sleeps until something happens; -1 for ever; returns WIN_ flags */
#define WIN_KEY(code, mods) ((code) + 243 * (mods))
int   dos_winmouse(int window, const struct mouse *info);        /* a manager in graphics mode gets the whole mouse and
                                                    hands on what belongs to a program; col and row in its window */
int   dos_wintype(int window, int key);         /* gives the program in it a key as from the keyboard; 0: no room now */
int   dos_picture(void);                         /* 1 while the picture memory is ours, 0 while another program shows its
                                                    picture. A manager gets WIN_SPOILED when it has it back */

/* --- network --- (net.h has more) */
int   dos_netinfo(struct netinfo *info);
int   dos_netname(const char *name);             /* at most 16 characters; "" for none */
int   dos_netopen(int port);                     /* 2 to 9841, or 0 for any; returns a handle for dos_close */
int   dos_netsend(int handle, const struct netmsg *message);     /* station 0: to all the others */
int   dos_netrecv(int handle, struct netmsg *message, int milliseconds);   /* sleeps; -1 for ever; 1 when there was one, else 0 */
/* TCP/IP datagrams (inet.h has more). port 0: any. ip and other: only from and to this address and port, or NULL, 0 */
int   dos_inetopen(int protocol, int port, const char *ip, int other);     /* a handle; dos_close resets a connection */
int   dos_inetsend(int handle, const struct inetmsg *message);
int   dos_inetrecv(int handle, struct inetmsg *message, int milliseconds); /* as dos_netrecv */
int   dos_inetstate(int handle, int state);      /* TCP: how far the connection is */
int   dos_inetinfo(int what, int index, void *to);
int   dos_inetroute(int what, int value);        /* INET_ROUTER, INET_VIA, INET_PASSED: -1 asks; INET_WAY: (int)ip */

/* The serial port: dos_open("COM1", O_RDWR); -5 when another program has it. dos_read waits for ever, dos_write until all is queued */
int   dos_serialrecv(int handle, void *to, int count, int milliseconds);    /* up to count trytes as soon as there are any; 0: none came */
int   dos_serialset(int handle, int rate, int round);      /* 27 to 9841 cycles per trit (81); round 1: back inside the chip */
int   dos_serialinfo(struct serialinfo *info);             /* also without the port */
int   dos_serialip(int on);                      /* 1: TCP/IP over the line; -3: it is on already, -5: a program has the port. 0: off */

/* --- the rest --- */
int   dos_gettime(struct datetime *now);
int   dos_settime(const struct datetime *now);     /* 1980 to 2099, for all programs. The clock goes on from there, also while
                                                      the computer is off. NULL: the time of the computer that runs the simulation again */
int   dos_wait_until(const struct datetime *when);         /* sleeps until the clock shows this time or a later one, also when somebody
                                                      sets it meanwhile. As exact as a second. weekday and millis do not count */
int   date_read(const char *text, struct datetime *t);     /* "12-26-2026", "12/26/26" or "2026-12-26"; 0: it is none */
int   time_read(const char *text, struct datetime *t);     /* "13", "13:45" or "13:45:00". dos_settime() checks the numbers */
int   dos_millis(void);
int   dos_beep(int hertz, int milliseconds);
int   dos_voice(int voice, int hertz, int wave, int volume);         /* see system-calls.md; silent when the program ends */
int   dos_side(int voice, int side);             /* -1 left, 0 both, 1 right */
int   dos_envelope(int voice, int steps, int speed);                 /* after dos_voice(): what the volume does by itself. 16 trits, the
                                                      lowest one first: 1 louder, 0 stay, -1 softer. 0tT0TT is softer, softer, stay,
                                                      softer. speed: -4 (0.4 ms for a step) over 0 (35 ms) to 4 (2.9 s) */
int   dos_note(int hertz, int milliseconds, int side, int steps);     /* like dos_beep(), on this side; the 16 steps of this envelope
                                                      take as long as the note. With steps it begins at full volume */
int   dos_version(int *version);                 /* {major, minor} */
int   dos_random(void);
int   dos_reboot(int kind);                      /* 1 power off, 2 restart */

/* --- starting programs --- The child gets our environment. */
#define P_WAIT   0                               /* returns the exit code */
#define P_NOWAIT 1                               /* returns the process number at once */
int   spawnv(int mode, const char *path, char **argv);
int   spawnl(int mode, const char *path, ...);   /* argument strings, argv[0] first, then NULL */
int   spawn_with(const char *path, char **argv, int flags, int *handles);

/* 1 when a handle is the keyboard or the screen, 0 for a file, a pipe or NUL. */
int   isatty(int handle);

/* For the start of main: when one argument is /? this shows C:\HELP\name.TXT and returns 1. */
int   help_wanted(int argc, char **argv, const char *name);

/* --- paths and wildcards --- */
int   path_match(const char *pattern, const char *name);   /* * and ?; ignores case; *.* matches everything */
int   path_haswild(const char *path);
char *path_name(const char *path);               /* points at the part after the last \ / or : */
char *path_extension(const char *path);          /* points at the last '.', or at the end */
void  path_folder(const char *path, char *folder);         /* "C:\A\B.TXT" -> "C:\A\" */
void  path_join(char *to, const char *folder, const char *name);
void  path_full(char *full, const char *path);    /* "..\\A.C" -> "C:\\WORK\\A.C"; full has PATH_MAX trytes */
int   path_inside(const char *root, const char *path, char *full);      /* for servers: 1 when path, such as A\B.TXT, can only
                                                    lead to something below root, and then full is where. "" is root itself */
int   path_hidden(const char *root, const char *path);     /* for servers, after path_inside: 1 when path or a directory on
                                                    the way to it is hidden, so that nobody may hear of it */
int   path_isdevice(const char *name, int length);     /* is this one part of a path, with at most length trytes, a device: CON,
                                                    NUL, COM1? Nothing can be saved under such a name */
int   path_isdir(const char *path);
int   path_exists(const char *path);
int   path_program(const char *name, char *found);         /* looks for .EXE then .BAT, here and along PATH */
void  entry_name(const struct dirent *entry, char *name);  /* 17 trytes; a name in an entry may lack the final 0 */

/* Walks through all names that match a pattern such as "C:\LIB\*.H":
       for (ok = find_first(&f, "*.C"); ok; ok = find_next(&f)) { puts(f.path); }   */
struct find {
    char folder[PATH_MAX];
    char pattern[PATH_MAX];                      /* may be longer than any name: *A*B*C*D*E*F*G*H.TXT */
    char name[17];
    char path[PATH_MAX];                         /* folder and name together */
    struct dirent entry;
    int  index;
};
int   find_first(struct find *f, const char *pattern);     /* 1 found, 0 nothing, negative error */
int   find_next(struct find *f);

#endif
