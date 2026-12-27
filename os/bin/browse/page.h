/* page.h - what the parts of BROWSE know of each other. WEB, the browser with a window (os/bin/web), has the first five, too.

   url.c       addresses
   http.c      asks for a page, and hears the answer
   entity.c    &amp; and what the letters of the Internet become here
   html.c      a page as lines with links and fields
   visit.c     where to go: back, forward, forms, bookmarks, saving

   Only BROWSE has the others (ui.h):
   main.c      start, events, keys, fields
   menus.c     the menus, the dialogs and the commands
   show.c      the screen
   screen.c, dialog.c, menu.c, files.c   what EDIT has

   Whatever comes from the network may have been written to do harm. So every length has a limit here, nothing calls itself
   as often as a page likes, and a page that is too much is cut and says so. */
#ifndef PAGE_H
#define PAGE_H

#include <dos.h>
#include <image.h>

#define URL_MOST   2000                /* letters in an address, with the 0 */
#define PART_MOST  81                  /* what stands behind the # */
#define HOST_MOST  254
#define TITLE_MOST 101

/* --- url.c --- An address is a text: http://name:port/path?question, or the full path of a file here. */
enum { URL_BAD, URL_FILE, URL_HTTP, URL_HTTPS, URL_FOREIGN, URL_FORBIDDEN, URL_LONG };

int  url_kind(const char *url);        /* one of the first four, for an address made by the next two */
/* What `ref` means on the page `base`. to: URL_MOST, part: PART_MOST trytes. Returns the kind. URL_FOREIGN: another way
   than http, such as mailto:. URL_FORBIDDEN: a page from the network leads to a file of this computer. */
int  url_resolve(char *to, char *part, const char *base, const char *ref);
int  url_typed(char *to, char *part, const char *text);    /* what a user has typed: also a file, or a name without http:// */
int  url_split(const char *url, char *host, int *port, const char **path);    /* the kind. Only for http and https */
int  url_same_host(const char *a, const char *b);          /* the same name and port, whether http or https */

/* For the eyes. Of a name that is too long the end stays, because that says whose it is. */
#define PLACE_MOST 54
char *url_place(char *to, const char *url);                /* "name:port", PLACE_MOST trytes */
char *url_short(char *to, const char *url, int most);      /* at most so many letters, and a 0. Good from 60 on */

/* --- entity.c --- */
int  entity(const char *text, int *at, int end, int strict);     /* *at is behind the &. The character, or 0: it is only an & */
int  known_letter(int c);              /* a character of the page as we show it: 0 for nothing, never a control character */
int  put_utf8(char *to, int c);        /* returns how many bytes */
void clean_text(char *text);           /* a line from a stranger: control characters go */
int  to_letters(char *text, int count, const char *charset, int html);        /* bytes to characters in place; how many */

/* --- html.c --- */

/* A page as it is shown. text has the letters of all lines without anything between them; negative trytes change the looks:
   STYLE_CODE(s) from here on this style, SPOT_CODE(n) from here on spot n, NO_SPOT none. Every line begins with neither. */
#define STYLE_CODE(s) (-1 - (s))
#define SPOT_CODE(n)  (-101 - (n))
#define NO_SPOT       -100
#define IS_SPOT(c)    ((c) < -100)
#define SPOT_OF(c)    (-101 - (c))         /* page_spot() looks whether there is such a one */
#define STYLE_OF(c)   (-1 - (c))
enum { S_TEXT, S_HEAD1, S_HEAD2, S_FIXED, S_NOTE, S_BOLD, S_THIN, S_STYLES };    /* S_THIN: emphasis. S_NOTE: words of BROWSE */

enum { SPOT_LINK, SPOT_FRAME, SPOT_ONWARD, SPOT_PICTURE, SPOT_BUTTON, SPOT_RESET, SPOT_FIELD, SPOT_SECRET, SPOT_CHECK, SPOT_RADIO,
       SPOT_CHOICE, SPOT_HIDDEN };

struct spot {                          /* something that can be used */
    char kind;
    char on;                           /* a check box or button of a group; the number of an option */
    int  line;                         /* where it begins; -1: it cannot be seen */
    char col;
    char width;                        /* of a field, with its two brackets */
    int  at;                           /* where its tag begins in the source. Names, values and addresses are read there */
    int  form;                         /* where the tag of its form begins, or -1 */
    char *typed;                       /* what the user has written, or NULL: still what the page says */
    /* only of a picture: */
    int  link;                         /* it is inside a link whose tag is here, + 1; or 0 */
    char rows;                         /* lines that are kept free for it. 0: it is only a text, because its size is not known */
    char wide;                         /* its size there, in pixels of a canvas (gui.h) */
    char high;
    int  shown;                        /* visit.c: which one it is of those that have been fetched, 0 not looked for, -1 none */
};

struct line { int start; int at; };    /* in text, and where in the source it comes from */

enum { PICTURES_NONE, PICTURES_TEXT, PICTURES_DOTS };   /* only words, words that can be chosen, or places for the pictures */

#define P_CUT      1                   /* flags: the page is longer than we can show */
#define P_BROKEN   3                   /* the connection broke off */
#define P_STOPPED  9                   /* the user did not want to wait */
#define P_SPOTS    27                  /* it has too many links */

struct page {
    char *source;                      /* characters, malloc() */
    int  size;
    int  plain;                        /* no HTML */
    int  early;                        /* so many lines are shown with ui_early() while the others are laid out; 0: none */
    int  flags;                        /* a sum of the P_ */
    char title[TITLE_MOST];
    int  base;                         /* where the tag <base> is, or -1 */
    char *text;
    int  used;
    int  room;
    struct line *lines;
    int  count;
    int  most;
    struct spot *spots;
    int  spot_count;
    int  spot_room;
    int  pictures;                     /* one of the PICTURES_ */
    int  (*size_of)(int at, int *wide, int *high);         /* 1: the picture with this tag is here and so large. NULL: none are */
};

#define FIELD_MOST 400                 /* letters in a field */

int  has_flag(int flags, int flag);
void page_layout(struct page *p, int width);     /* the source to lines of this width. Fields keep what was typed */
void page_free(struct page *p);        /* all but the source */
int  page_end(struct page *p, int line);         /* where the line ends in text */
int  page_part(struct page *p, const char *part);          /* the line with this name, or -1 */
int  page_line_at(struct page *p, int at);       /* the line that shows this place of the source */
/* An attribute of the tag at this place: its length, or -1 when the tag does not have it. The value is cut to fit. */
int  tag_value(struct page *p, int at, const char *name, char *to, int size);
int  spot_value(struct page *p, int spot, char *to, int size);        /* what a field contains now */
int  page_spot(const struct page *p, int code);         /* the spot a code of a line stands for, or -1: none */
int  spot_letter(struct page *p, int spot, int place, int from);      /* what a field shows there; from: its first letter in view */
int  spot_long(struct page *p, int spot);        /* a <textarea>: may have several lines */
int  spot_set(struct page *p, int spot, const char *text);            /* 0: no memory */
void spot_choose(struct page *p, int spot, int on);        /* a check box, a button of a group, an option */
/* What an option shows and what it sends, each cut to the size of its own room; NULL: not wanted. 0 behind the last one.
   2026-12-26: had one size for both, and a caller whose rooms were not equal. */
int  choice_option(struct page *p, int spot, int option, char *text, int text_size, char *value, int value_size);
void page_reset(struct page *p, int form);       /* the fields as the page has them */
int  page_find(struct page *p, const char *what, int line, int step, int *col);         /* the next line with it, or -1 */

/* --- http.c --- */

#define ANSWER_KIND 61

struct answer {
    char url[URL_MOST];                /* what was asked, or where redirects have led */
    char part[PART_MOST];
    int  posted;                       /* 1: the last question was a POST, so what the form contains has gone to `url` */
    int  code;                         /* 200 */
    char word[61];                     /* "Not Found" */
    char kind[ANSWER_KIND];            /* "text/html", small letters, or "" */
    char charset[21];
    int  length;                       /* as announced, or -1 */
    int  taken;                        /* bytes that http_read has given */
    int  how;                          /* a sum of P_BROKEN and P_STOPPED */
    char why[240];                     /* what went wrong, in words; "" when the user wanted to stop */
};

/* Asks for url and hears the head of the answer, also over some redirects. form: what a form sends (POST), or NULL.
   1, or 0 and a->why. Then http_read() until it gives 0, and http_close(). */
int  http_open(struct answer *a, const char *url, const char *part, const char *form);
extern int http_stay;                  /* 1: a redirect may not lead to another server */
int  http_read(struct answer *a, char *to, int most);
void http_close(void);

/* --- visit.c --- */

extern struct page page;               /* what is on the screen */
extern struct answer now;              /* and where it comes from: url, code and word */
extern int page_width;
extern int page_early;                 /* so many lines are shown before the whole page is laid out; 0: none */
extern int top;                        /* first line in view */
extern int chosen;                     /* the spot that has the keys, or -1 */
#define SAY_MOST 161
extern char say[];                     /* one line for the user about what was done last, or "" */

int  visit_start(const char *url, const char *part);
int  visit(const char *url, const char *part, const char *form);      /* 1: another page is there */
int  visit_typed(const char *text);
int  visit_back(int step);             /* -1 back, 1 forward */
int  visit_can(int step);
int  visit_again(void);                /* asks for the page once more */
void visit_layout(int width);          /* the window has another size */
void visit_source(void);               /* the page or its HTML */
int  visit_shows_source(void);
int  visit_spot(int spot);             /* Enter or a click. 1: something has changed */
int  visit_submit(int form, int button);
int  visit_target(int spot, char *url, char *part);        /* where a link leads: the kind */
int  visit_save_page(void);
int  visit_save_target(int spot);
int  visit_mark(void);                 /* a bookmark for this page */
int  visit_marks(void);                /* shows them */
/* Pictures. They are fetched with the same rules as pages, and only when one of these is called. */
int  visit_pictures(int near);         /* all of the page; near: only those of the same server. 1: something has changed */
const char *visit_dots(int spot);      /* wide x high pixels for gui_dots(), or NULL: it is not here */
extern void (*visit_show)(const struct image *im);     /* a browser without places for pictures shows one with this */
int  chosen_kind(void);                /* the kind of the chosen spot; -1: none, or it is not there (yet) */
void visit_end(void);

/* What a browser does in its own way */
void ui_wait(const char *what, int bytes, int all);        /* tells how far a page is. all -1: nobody knows */
void ui_early(void);                   /* the first lines of a long page are ready: they can be shown, not used */
int  ui_stop(void);                    /* 1: the user does not want to wait any longer */
int  ui_ask(const char *title, const char *text, const char *buttons);         /* "&Yes|&No": 0 or 1, and Esc is the last */
int  ui_name(char *path, const char *title);     /* a file to write, which may exist; PATH_MAX. 0: no */
int  ui_choose(int spot);              /* lets the user choose an option */

#endif
