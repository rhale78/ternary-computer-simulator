/* graph.h - graphics mode: 243 x 162 pixels, one tryte each.
   A pixel holds red, green and blue with three trits each, from -13 (off) over 0 (half) to 13 (full).

   Fine graphics (gr_openfine) has 648 x 486 square pixels, three per tryte, the leftmost one in the lowest trits.
   A pixel is one of 27 colours, -13 to 13, the same as for text; gr_palette changes them. All functions work in both
   modes; only the constants for colours and the size are for the first one. */
#ifndef GRAPH_H
#define GRAPH_H

#define GR_WIDTH  243
#define GR_HEIGHT 162
#define GR_RGB(r, g, b) (729 * (r) + 27 * (g) + (b))
#define GR_BLACK  -9841
#define GR_GREY   0
#define GR_WHITE  9841
#define GR_RED    GR_RGB(13, -13, -13)
#define GR_GREEN  GR_RGB(-13, 13, -13)
#define GR_BLUE   GR_RGB(-13, -13, 13)
#define GR_YELLOW GR_RGB(13, 13, -13)
#define GR_CYAN   GR_RGB(-13, 13, 13)
#define GR_PINK   GR_RGB(13, -13, 13)
#define GR_ORANGE GR_RGB(13, 0, -13)
#define GR_CELLW  6                   /* room one character takes */
#define GR_CELLH  8

#define GR_FINE_WIDTH  648
#define GR_FINE_HEIGHT 486
#define GR_FINE_ROW    216            /* trytes from one row to the next */
#define GR_PEN(r, g, b) (9 * (r) + 3 * (g) + (b))    /* colour of fine graphics, each part -1, 0 or 1 */
#define GR_NONE   19683               /* as a background: leave what is there */
#define GR_SPARE  1610726             /* 59,049 trytes of video memory behind the fine picture, free for the program */

extern int gr_width;                  /* the size of the picture that is open */
extern int gr_height;

/* A font: letters of up to 6 pixels (strips 1) or 12 pixels (strips 2), each as gr_makemask makes it, one behind the other */
struct gr_font {
    int height;
    int first, count;                 /* the characters it has; for others it shows its '?' */
    int width;                        /* the room a letter takes ... */
    const char *widths;               /* ... or one number for each, else NULL */
    int strips;
    const int *masks;
};

int  gr_openfine(void);               /* switches to fine graphics; the picture is black */
int  gr_open(void);                   /* switches to graphics and clears the picture to black */
void gr_close(void);                  /* back to text */
void gr_clear(int color);
char *gr_address(int x, int y);       /* where a pixel lives, for fast loops; rows are 243 (fine: 216) trytes apart */
void gr_pixel(int x, int y, int color);
int  gr_get(int x, int y);
void gr_line(int x1, int y1, int x2, int y2, int color);
void gr_hline(int x, int y, int width, int color);
void gr_vline(int x, int y, int height, int color);
void gr_box(int x, int y, int width, int height, int color);    /* outline */
void gr_fill(int x, int y, int width, int height, int color);
void gr_circle(int cx, int cy, int radius, int color);
void gr_disc(int cx, int cy, int radius, int color);            /* filled circle */
void gr_char(int x, int y, int c, int color);
int  gr_text(int x, int y, const char *text, int color);        /* returns the next x */
void gr_clip(int x, int y, int width, int height);              /* drawing changes nothing outside of this rectangle */
void gr_noclip(void);                 /* the whole picture again */
void gr_copy(int x, int y, int width, int height, int to_x, int to_y);      /* within the picture; may overlap */
int  gr_size(int width, int height);  /* trytes that gr_save needs */
void gr_save(int x, int y, int width, int height, char *to);
void gr_draw(int x, int y, int width, int height, const char *from);        /* puts back or elsewhere what gr_save took */
void gr_makemask(int *mask, const char *bits, int width, int height);
                                      /* bits: a trit per pixel, leftmost lowest, a new tryte for each row.
                                         mask: (width + 5) / 6 * height words */
void gr_stamp(int x, int y, int width, int height, const int *mask, int color, int back);
void gr_sprite(int x, int y, int width, int height, const char *bits, int plus, int zero, int minus);
                                      /* bits as for gr_makemask. Each trit chooses one of three colours, and GR_NONE leaves
                                         what is there: gr_sprite(..., GR_WHITE, GR_NONE, GR_BLACK) is white, black, nothing */
int  gr_print(int x, int y, const char *text, int color, int back, const struct gr_font *font);
                                      /* font NULL: the built-in one. Returns the next x */
int  gr_textwidth(const char *text, const struct gr_font *font);
const struct gr_font *gr_smallfont(void);
int  gr_hue(int step);                /* a colour of the rainbow, 0..161, wraps around */
int  gr_double(int on);               /* 1: draw in a second picture, unseen until gr_show(). -> 1, or 0 when there is none:
                                         in fine graphics, or while another screen shows a picture. 0: back to one */
void gr_show(void);                   /* shows what was drawn, from the next frame on. The other picture, the one from before,
                                         is then the one to draw in. Without a second one it is gr_waitframe() */
void gr_waitframe(void);              /* until the screen has been drawn once more: 60 per second */
void gr_palette(int color, int value);     /* text and fine graphics: gives colour -13..13 a new 9-trit value */

#endif
