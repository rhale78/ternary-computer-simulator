/* image.h - pictures: reads PNG, GIF, BMP and .PIC, changes them, and turns them into the colours of a screen.

   A picture has one tryte for each pixel, as in graph.h: 729 * red + 27 * green + blue, each part -13 (off) to 13 (full).
   So 0 is the middle grey, and -p is p with its colours turned round. 27 steps for each part are fewer than the 256 of
   most files; that is all TernDOS keeps.

       struct image im;
       if (image_load(&im, "CAT.PNG", 500000, IMAGE_WHITE) == 1) {
           image_blur(&im);
           image_save(&im, "SOFT.BMP");
           image_free(&im);
       }

   Files may come from strangers: every size and place in them is looked at. Functions that return a number give 1, or a
   negative error for image_error(). One thread at a time. */
#ifndef IMAGE_H
#define IMAGE_H

struct image {
    int width;
    int height;
    char *dots;                        /* from malloc(), rows from the top, one behind the other. NULL: no picture */
    int step;                          /* image_read: only every nth pixel of the file is here */
    int part;                          /* 1: the file was damaged or ended early, and the rest is the colour behind */
    int full_width;                    /* image_read: the size in the file */
    int full_height;
};

#define IMAGE_WHITE 9841
#define IMAGE_BLACK -9841
#define IMAGE_SIDE  9841               /* no picture is wider or higher */

/* Errors, beside those of sys.h */
#define IMAGE_UNKNOWN -9001            /* it is none of the kinds */
#define IMAGE_DAMAGED -9002
#define IMAGE_LARGE   -9003
#define IMAGE_JPG     -9004
#define IMAGE_KIND    -9005            /* a .BMP of a rare kind */
const char *image_error(int error);    /* "the picture is damaged" */

int  image_new(struct image *im, int width, int height);       /* the dots are not set */
void image_free(struct image *im);     /* a second time does no harm, nor for one that was refused */
int  image_copy(struct image *to, const struct image *from);

/* read(with, to, most) puts the next bytes of the file there, one in each tryte, and returns how many; 0: the end.
   most: so many pixels at most. A larger picture loses pixels: im->step. Only a GIF is IMAGE_LARGE then, because it cannot be
   unpacked without all of its pixels. behind: the colour where it is transparent. */
int  image_read(struct image *im, int (*read)(void *with, char *to, int most), void *with, int most, int behind);
int  image_load(struct image *im, const char *path, int most, int behind);
int  image_most(void);                 /* so many pixels have room now, with a second picture of this size beside them */
/* By the ending of the path: .PIC with 27 colours and its dots mixed, else a .BMP. That one gets a table of colours, and a
   third of the size, when the picture has at most 243 colours. */
int  image_save(const struct image *im, const char *path);

/* --- changing: imagework.c --- */
void image_light(struct image *im, int more, int contrast);    /* more: -26 to 26 steps; contrast in percent, 100 as it is */
void image_invert(struct image *im);
void image_grey(struct image *im);
int  image_blur(struct image *im);     /* each pixel becomes the mean of nine. Again for more */
int  image_sharpen(struct image *im);
int  image_edges(struct image *im);    /* bright where neighbours differ, else black */
enum { IMAGE_RIGHT, IMAGE_LEFT, IMAGE_HALF, IMAGE_MIRROR, IMAGE_FLIP };        /* a quarter right, left, two; left and right, top and bottom change */
int  image_turn(struct image *im, int how);
int  image_resize(struct image *im, int width, int height);    /* each new pixel is the mean of nine places */
void image_fit(int *width, int *height, int most_width, int most_height);      /* the size that fits, never larger, the same shape */
int  image_crop(struct image *im, int x, int y, int width, int height);        /* what lies outside is cut off; 1, or IMAGE_LARGE when nothing is left */

/* --- fewer colours: imagedots.c --- */
struct image_colors {
    int count;                         /* 1 to 27 */
    char pens[27];                     /* what stands for them in the result, -13 to 13 */
    char values[27];                   /* and how they look, as a pixel of a picture */
    int cube;                          /* they are the 27 of fine graphics, or most of them */
    char near[729];
};
enum { IMAGE_NEAREST, IMAGE_PATTERN, IMAGE_SPREAD };           /* how to mix: not at all, in squares of 4 x 4, or by handing on the error */

void image_standard(struct image_colors *c);                   /* the 27 colours of fine graphics and text */
void image_paint(struct image_colors *c);                      /* the 21 of them that WIN leaves to Paint, View and guests */
int  image_choose(struct image_colors *c, const struct image *im, int count);  /* the `count` that suit this picture, pens -13 on */
int  image_reduce(struct image *im, const struct image_colors *c, int how);    /* the picture itself has only these then */
/* One row of (width + 2) / 3 trytes behind the other, three pixels in each, the left one lowest: .PIC, gui_dots, gr_draw */
int  image_dots(const struct image *im, const struct image_colors *c, int how, char *to);
int  image_from_dots(struct image *im, const char *dots, int width, int height);

/* --- imageshow.c --- on the whole screen until a key comes; S changes between many colours and many pixels */
int  image_show(const struct image *im);

#endif
