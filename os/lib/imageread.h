/* imageread.h - what the readers of image.h share: image.c, imagepng.c, imagegif.c, imagebmp.c. */
#ifndef IMAGEREAD_H
#define IMAGEREAD_H

#include <image.h>

/* The bytes of the file. After the end or something that is no byte __image_byte() gives 0 and __image_bad is 1. */
extern const char *__image_in;
extern const char *__image_end;
extern int __image_bad;
int  __image_more(void);               /* the next piece: 0 at the end */
int  __image_byte(void);
int  __image_bytes(char *to, int count);           /* 0 when there are fewer */
void __image_skip(int count);

extern struct image *__image;          /* that is being made */
extern int __image_most;
extern int __image_behind;

int  __image_begin(int width, int height);         /* 1, or an error: the size is not possible, or no memory */
/* A row of the file with its colours: pixel x + i * dx of row y. */
void __image_row(const char *colors, int count, int x, int dx, int y);
int  __image_level(int value);         /* 0..255 to -13..13 */
int  __image_color(int red, int green, int blue);
void __image_unpack(char *to, const char *bytes, int count, int depth, const char *colors);    /* 1, 2, 4 or 8 bits for a pixel, first the highest */
void __image_look(char *to, int three);                                    /* three pixels of fine graphics, in one tryte */

int  __image_png(void);
int  __image_gif(void);
int  __image_bmp(void);

#endif
