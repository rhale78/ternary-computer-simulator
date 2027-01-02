/* sys.h - the contract between TernDOS and its programs. Used by the kernel, the C library and programs. */
#ifndef SYS_H
#define SYS_H

#define NULL 0

/* System call numbers: number in A, arguments in B, C, D, E, INT 33, result in A. */
#define SYS_EXIT      1
#define SYS_SPAWN     2
#define SYS_WAIT      3
#define SYS_GETPID    4
#define SYS_KILL      5
#define SYS_SLEEP     6
#define SYS_YIELD     7
#define SYS_ALLOC     8
#define SYS_FREE      9
#define SYS_PROCINFO  10
#define SYS_MEMINFO   11
#define SYS_OPEN      12
#define SYS_CLOSE     13
#define SYS_READ      14
#define SYS_WRITE     15
#define SYS_SEEK      16
#define SYS_DELETE    17
#define SYS_RENAME    18
#define SYS_MKDIR     19
#define SYS_RMDIR     20
#define SYS_CHDIR     21
#define SYS_GETCWD    22
#define SYS_STAT      23
#define SYS_READDIR   24
#define SYS_SETATTR   25
#define SYS_DUP       26
#define SYS_PIPE      27
#define SYS_DISKINFO  28
#define SYS_SYNC      29
#define SYS_CONINFO   30
#define SYS_GOTOXY    31
#define SYS_SETCOLOR  32
#define SYS_CLEAR     33
#define SYS_CURSOR    34
#define SYS_READKEY   35
#define SYS_MOUSE     36
#define SYS_SETMODE   37
#define SYS_SCROLL    38
#define SYS_BREAKMODE 39
#define SYS_GETTIME   40
#define SYS_MILLIS    41
#define SYS_BEEP      42
#define SYS_VERSION   43
#define SYS_RANDOM    44
#define SYS_REBOOT    45
#define SYS_WINOPEN   46
#define SYS_WINCLOSE  47
#define SYS_WINSIZE   48
#define SYS_WINFOCUS  49
#define SYS_WINKEYS   50
#define SYS_WININFO   51
#define SYS_WINWAIT   52
#define SYS_DISCARD   53
#define SYS_NETINFO   54
#define SYS_NETNAME   55
#define SYS_NETOPEN   56
#define SYS_NETSEND   57
#define SYS_NETRECV   58
#define SYS_REPLACE   59
#define SYS_TEMPORARY 60
#define SYS_DELETED   61
#define SYS_UNDELETE  62
#define SYS_WINMOUSE  63
#define SYS_PICTURE   64
#define SYS_WINTYPE   65
#define SYS_PINMODE   66
#define SYS_PINWRITE  67
#define SYS_PINREAD   68
#define SYS_PINWAIT   69
#define SYS_COUNTSTART 70
#define SYS_COUNTSTOP 71
#define SYS_COUNTREAD 72
#define SYS_COUNTWAIT 73
#define SYS_BLOCKMOVE 74
#define SYS_BLOCKFIND 75
#define SYS_THREAD     76
#define SYS_THREADEXIT 77
#define SYS_THREADJOIN 78
#define SYS_THREADSELF 79
#define SYS_THREADINFO 80
#define SYS_MUTEXLOCK  81
#define SYS_MUTEXFREE  82
#define SYS_SEMWAIT    83
#define SYS_SEMPOST    84
#define SYS_CONDWAIT   85
#define SYS_CONDWAKE   86
#define SYS_MUTEXOPEN  87
#define SYS_MUTEXTAKE  88
#define SYS_MUTEXGIVE  89
#define SYS_MUTEXINFO  90
#define SYS_MOUSETIME  91
#define SYS_FILEFORM   92
#define SYS_INETOPEN   93
#define SYS_INETSEND   94
#define SYS_INETRECV   95
#define SYS_INETSTATE  96
#define SYS_INETINFO   97
#define SYS_SERIALRECV 98
#define SYS_SERIALSET  99
#define SYS_SERIALINFO 100
#define SYS_SERIALIP   101
#define SYS_FLIP       102
#define SYS_INETROUTE  103
#define SYS_SETTIME    104
#define SYS_STIR       105
#define SYS_WAITUNTIL  106
#define SYS_FENCE      107             /* the last page of a block from SYS_ALLOC belongs to nobody from now on, see heap.c */
#define SYS_FILECOPY   108             /* the disk copies from one open file of drive C to another, see dos_filecopy */
#define SYS_HELD       109             /* is the key with this code down? */
#define SYS_VOICE      110             /* side and envelope of a voice of the sound chip */
#define SYS_WATCHPLACE 111             /* the bus watcher, see watch.h */
#define SYS_WATCHWAIT  112
#define SYS_BUSCOUNT   113
#define SYS_OWNMEMORY  114             /* (behind, &length): the next stretch of memory that belongs to the program, or 0 */
#define SYS_CHECKSUM   115             /* (sum, bytes, count): CRC-32 with the binary coprocessor, see bin_crc32 */

/* Errors */
#define E_FAILED   -1
#define E_NOTFOUND -2
#define E_EXISTS   -3
#define E_BADHANDLE -4
#define E_DENIED   -5
#define E_DISKFULL -6
#define E_NOTDIR   -7
#define E_ISDIR    -8
#define E_NOMEM    -9
#define E_FORMAT   -10
#define E_INTR     -11
#define E_MANYOPEN -12
#define E_INVALID  -13
#define E_NOTEMPTY -14
#define E_UNFIT    -15    /* drive H: a file of bytes takes 0 to 255, a text no negative characters */
#define E_DAMAGED  -16    /* drive H: a .TRB file whose head, length or check sum is wrong */
#define E_LIBRARY  -18    /* a shared library that the program was built with is not in C:\STORE, or is another one than it says */
#define E_MANYPROG -17    /* no process slot is free: 27 programs and threads at most */

/* open modes, seek origins, spawn flags */
#define O_READ    0
#define O_CREATE  1
#define O_RDWR    2
#define O_APPEND  3

/* One of these can be added to a mode. It says how drive H stores the trytes; on drive C it changes nothing. */
#define O_BYNAME  9       /* as the name says, and bytes when it says nothing */
#define O_TEXT    18      /* UTF-8, one character per tryte */
#define O_BYTES   27      /* one byte per tryte */
#define O_TRITS   36      /* .TRB: every tryte, five trits in a byte */

/* What dos_form() tells */
#define FORM_TEXT  2
#define FORM_BYTES 3
#define FORM_TRITS 4
#define FORM_RAW   5      /* .EXE .PIC .PAK: every tryte, two bytes each */

#define SEEK_SET  0
#define SEEK_CUR  1
#define SEEK_END  2
#define SPAWN_FOREGROUND 0
#define SPAWN_BACKGROUND 1
#define SPAWN_ON(console) (3 * (console))    /* start the program in this window; add it to one of the two above */

/* readkey: what to wait for */
#define KEY_NOWAIT   0
#define KEY_WAIT     1
#define KEY_OR_MOUSE 2      /* returns 0 when the mouse did something, the size of the screen has changed or a datagram came */

/* file attributes, added together */
#define ATTR_DIR      1
#define ATTR_READONLY 3
#define ATTR_HIDDEN   9
#define ATTR_SYSTEM   27

/* A directory entry, exactly as it is on the disk: 27 trytes. */
struct dirent {
    char name[16];
    char attr;
    int  cluster;
    int  size;
    int  date;      /* YYYYMMDD */
    int  time;      /* HHMMSS */
    char reserved[2];
};

#define CON_NO_PAGE 4374      /* second argument of SYS_CONINFO: only the size and the cursor */
struct coninfo  { int cols; int rows; int page; int attr; int col; int row; int console; };
struct mouse    { int col; int row; int buttons; int wheel; int px; int py; };
struct datetime { int year; int month; int day; int hour; int minute; int second; int weekday; int millis; };
/* The upper RAM, a second block of program memory that the caches do not keep. It gets what the RAM has no room for. */
#define UPPER_RAM  2391485

struct meminfo  { int total; int free; int largest; int kernel; int upper; int upper_free; };   /* upper: how much of `total` is upper RAM, 0 on a machine without it */
struct diskinfo { int total; int free; int sector; char label[17]; };   /* label: "" when there is none */
/* watch_wait() tells: something has touched a place that is watched. */
struct touch {
    int address;            /* where the transfer began */
    int place;              /* -1, 0 or 1 */
    int direction;          /* 1 it was read, -1 written */
    int by_chip;            /* 1: by the disk controller, the network or the block mover. Then the rest says who was running meanwhile */
    int pid;
    int thread;             /* what thread_self() says there */
    int code;               /* a few instructions behind the one that did it, or 0: the system did it for the program */
    int more;               /* 1: there were others since. They are not kept */
};

struct procinfo { int pid; int parent; int state; int console; int base; int size; int ticks; char *name; };

/* What blockfind(at, count, what, how) looks for */
#define FIND_VALUE  1       /* the first tryte that is `what` */
#define FIND_OTHER -1       /* the first tryte that is anything else */
#define FIND_DIFFERENCE 0   /* the first place where the block at address `what` differs */

/* A copy or a fill of `rows` rows with `count` trytes each, done by the block mover of the board. A step leads from the
   beginning of a row to the beginning of the next one and may be negative; for a single row it does not matter. */
struct blockmove {
    int to;                 /* address of the first row */
    int from;               /* the same for the source; not used by a fill */
    int count;              /* trytes in a row */
    int rows;
    int to_step;
    int from_step;
    int fill;               /* 0 copy, 1 fill with value */
    int value;              /* one tryte */
};

/* Threads. <thread.h> has functions for all of this. */
struct newthread {
    void *start;            /* where it begins, a function that never returns and gets the next two: */
    void *function;
    void *argument;
    int stack;              /* trytes; rounded up to whole pages */
    void *swap;             /* the exchange of thread.asm: a thread that is interrupted in it, before `swapped`, */
    void *swapped;          /* starts again at `swap` when others have run in between */
    int *own;               /* a word that every thread has for itself: errno */
};
struct threadinfo { int thread; int program; int state; int ticks; int waits; int address; int holder; };
#define WAITS_MUTEX     1   /* threadinfo.waits; address is that of the mutex, holder the thread that has it */
#define WAITS_SEMAPHORE 2
#define WAITS_CONDITION 3
#define WAITS_THREAD    4   /* for the end of the thread `holder` */
#define WAITS_OTHERS    5   /* the main thread after thread_exit(): for the end of all others */
#define WAITS_SHARED    6   /* a mutex with a name; address as in mutexinfo. holder is 0 when the wait ends by itself */

/* A mutex with a name, which several programs share */
#define MUTEX_STAYS 1       /* it stays locked when the program that has it ends */
struct mutexinfo {
    int address;            /* another one for each mutex */
    int owner;              /* the thread that has it, 0 when it is free, -1 when that one has ended */
    int opened;             /* how many have it open */
    int stays;              /* 1: it was opened with MUTEX_STAYS */
    int waiting;            /* how many wait for it */
    char name[16];
};

/* A console in a window, for the program that manages windows. */
struct wininfo {
    int page;               /* address of the first cell; rows are 80 cells apart */
    int cols;               /* visible size */
    int rows;
    int col;                /* cursor; its shape is -1 hidden, 0 underline, 1 block */
    int row;
    int shape;
    int first;              /* rows written since the last call; first > last means none */
    int last;
    int maybe;              /* 1: a program that knows the page address has run, so any cell may be new */
    int front;              /* pid of the program in the foreground, 0 when nothing runs there any more, -1 not yet */
    char *name;             /* and its name */
    int programs;           /* how many run there, in the foreground and in the background */
    int waiting;            /* 1: the one in the foreground waits for a key */
    int fullscreen;         /* 1: it draws a screen of its own, as programs that use <conio.h> do */
    int graphics;           /* 1: it has the whole screen, in graphics mode */
};

/* What winwait() tells, added together */
#define WIN_INPUT   1       /* a key or the mouse */
#define WIN_OUTPUT  3       /* something may be new in a window: ask wininfo */
#define WIN_CHANGE  9       /* a program has started or ended, or a program has opened a window by itself */
#define WIN_SPOILED 27      /* somebody else has written to the screen of the window manager */

/* The network. A datagram goes to a port of a station; <net.h> has streams and finds stations by name. */
#define NET_STATIONS 13     /* they have the numbers 1 to 13; 0 means all */
#define NET_DATA     359    /* most trytes of data in a datagram */
#define NET_KERNEL   1      /* the port at which every TernDOS answers by itself: */
#define NET_PING     1      /* the first tryte of a datagram for it; the rest comes back behind ... */
#define NET_PONG     2
#define NET_WHO      3      /* what is your name? */
#define NET_IAM      4      /* ... with the name behind it, without a 0 at the end */
struct netmsg  { int station; int port; int length; char data[NET_DATA]; };     /* to whom, or from whom */
struct netinfo { int station; int sent; int received; int damaged; int lost; char name[17]; };  /* station 0: no cable */

/* What open() takes for a device in every directory, so that no file can be called so. The kernel and path_isdevice() both
   have it from here; TfsEntry.cs, for the tools of the other computer, is compared with it by a test. */
#define DEVICE_NAMES { "CON", "NUL", "COM1" }
#define NDEVICE      3

/* The serial port: open("COM1"), read, write, close, and dos_serialrecv() with a time limit. One program at a time has it. */
struct serialinfo {
    int plug;               /* in the socket: -1 nothing, 0 a loopback plug, 1 a cable to another computer */
    int rate;               /* cycles per trit; a character has 12 of them */
    int round;              /* 1: the two wires are joined inside the chip */
    int pid;                /* who has the port, 0 for nobody */
    int waiting;            /* trytes that have come and nobody has read */
    int unsent;             /* and those that still have to go out */
    int received, sent;     /* since the start of the computer, */
    int damaged;            /* of these with a wrong check: the chip has thrown them away */
    int lost;               /* the chip had no room: the kernel came too late */
    int full;               /* our queue had no room: the program came too late */
};

/* TCP/IP: docs/spec/13-internet.md. The kernel carries single datagrams between a port and the network; <inet.h> has
   connections and names. Bytes are loose, one in each tryte. An address is 4 of them. */
#define NET_INET     4      /* IP datagrams travel between the ports 4 of the stations */
#define INET_ICMP    1      /* protocols. With ICMP a port is the number that tells one PING from another */
#define INET_TCP     6
#define INET_UDP     17
#define INET_MTU     576    /* most bytes in a datagram, */
#define INET_DATA    556    /* in one without the header of IP, */
#define INET_BLOCK   548    /* without that of UDP or ICMP, */
#define INET_SEGMENT 536    /* and without that of TCP */
struct inetmsg {
    char ip[4];             /* to whom, or from whom */
    int  port;              /* the port there; ICMP: the running number of the question */
    int  ttl;               /* sending: how many computers may pass it on, 0 for the usual 64. Received: what is left of it */
    int  error;             /* received: 0, or what ip says about a datagram that did not arrive: 256 * type + code of ICMP.
                               Then port is the one it was sent to and data how it began, with its IP header */
    int  length;
    char data[INET_DATA];   /* TCP: with its header, in which the kernel sets the ports and the check sum */
};

/* What inetstate() tells the kernel about a connection, so that it can do the right thing when the program has gone.
   The names are those of RFC 793. */
#define TCP_CLOSED       0
#define TCP_LISTEN       1
#define TCP_SYN_SENT     2
#define TCP_SYN_RECEIVED 3
#define TCP_ESTABLISHED  4
#define TCP_FIN_WAIT_1   5
#define TCP_FIN_WAIT_2   6
#define TCP_CLOSE_WAIT   7
#define TCP_CLOSING      8
#define TCP_LAST_ACK     9
#define TCP_TIME_WAIT    10

/* inetinfo(what, index, to): 1, or 0 behind the last one */
#define INET_COUNTS  0      /* struct inetcounts; one for the whole computer */
#define INET_LINKS   1      /* struct inetlink: the ways out */
#define INET_PORTS   2      /* struct inetport: who listens and who talks with whom */
/* inetroute(what, value): which way datagrams take. value -1 only asks */
#define INET_ROUTER  0      /* 1: this computer passes datagrams on between the serial line and the network, 0: it does not */
#define INET_VIA     1      /* the station behind which the serial line of others is; 0: none */
#define INET_PASSED  2      /* how many datagrams have been passed on */
#define INET_WAY     3      /* value: the address of 4 trytes. The number of the link that leads there, as in INET_LINKS */
struct inetcounts {
    int received;           /* datagrams that came for us */
    int sent;
    int damaged;            /* dropped: a wrong length, version or check sum, */
    int fragments;          /* a piece of a larger one, */
    int strange;            /* an address that cannot be true, */
    int nobody;             /* no program has the port, */
    int full;               /* or its program does not keep up */
};
struct inetlink {
    char name[9];
    char ip[4];
    char mask[4];
    char gateway[4];        /* 0.0.0.0 when this way leads no further */
    int  up;                /* 0: nothing is plugged in */
    int  mtu;
};
struct inetport {
    int  protocol;
    int  port;
    char ip[4];             /* the other side; 0.0.0.0 for anybody */
    int  other;
    int  state;             /* TCP_...; 0 for UDP and ICMP */
    int  waiting;           /* messages that the program has not fetched yet */
    int  pid;               /* 0: the program has gone, the kernel keeps the rest of the connection */
};

/* Process states in procinfo.state */
#define PROC_READY    1
#define PROC_RUNNING  2
#define PROC_SLEEPING 3
#define PROC_WAITING  4
#define PROC_ENDED    5

/* A key event as readkey returns it: character + 19683 * (code + modifiers). */
#define KEY_CHAR(k)   ((k) - KEY_HIGH(k) * 19683)
#define KEY_HIGH(k)   (((k) + 9841) / 19683)
#define KEY_CODE(k)   (KEY_HIGH(k) % 243)
#define KEY_MODS(k)   (KEY_HIGH(k) / 243)
#define MOD_SHIFT 1
#define MOD_CTRL  3
#define MOD_ALT   9
#define HAS_SHIFT(k)  (KEY_MODS(k) % 3 == 1)
#define HAS_CTRL(k)   (KEY_MODS(k) / 3 % 3 == 1)
#define HAS_ALT(k)    (KEY_MODS(k) / 9 % 3 == 1)

#define KEY_BACKSPACE 8
#define KEY_TAB       9
#define KEY_ENTER     13
#define KEY_ESC       27
#define KEY_SPACE     32
#define KEY_PGUP      33
#define KEY_PGDN      34
#define KEY_END       35
#define KEY_HOME      36
#define KEY_LEFT      37
#define KEY_UP        38
#define KEY_RIGHT     39
#define KEY_DOWN      40
#define KEY_INS       45
#define KEY_DEL       46
#define KEY_F1        96

/* Text attributes: fg + 27 * bg + 729 * style. A colour is 9 * red + 3 * green + blue, each -1, 0 or 1. */
#define RGB3(r, g, b)     (9 * (r) + 3 * (g) + (b))
#define ATTR(fg, bg)      ((fg) + 27 * (bg))
#define STYLE_UNDERLINE   729
#define STYLE_BLINK       2187
#define STYLE_BOLD        6561
#define STYLE_STRIKE     (-729)           /* the other side of the same trits: not with STYLE_UNDERLINE, */
#define STYLE_ITALIC     (-2187)          /* not with STYLE_BLINK, */
#define STYLE_DIM        (-6561)          /* not with STYLE_BOLD */
#define BLACK      -13
#define DARKBLUE   -12
#define BLUE       -11
#define DARKGREEN  -10
#define DARKCYAN   -9
#define GREEN      -7
#define CYAN       -5
#define DARKRED    -4
#define PURPLE     -3
#define OLIVE      -1
#define GREY       0
#define LIGHTBLUE  1
#define LIGHTGREEN 3
#define LIGHTCYAN  4
#define RED        5
#define MAGENTA    7
#define ORANGE     8
#define PINK       9
#define YELLOW     11
#define CREAM      12
#define WHITE      13

#endif
