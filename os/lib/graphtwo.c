/* graphtwo.c - two pictures of 243 x 162 pixels: one is on the screen, and in the other one the program draws. */
#include <graph.h>
#include <dos.h>

#define FIRST 1614006                      /* the usual place: VRAM centre 1,594,323 + 19,683 */

extern int __gr_picture;                   /* graph.c */
extern int __gr_two;

int gr_double(int on)
{
    int place;
    if ((on != 0) != __gr_two) {
        place = dos_flip(on != 0);
        __gr_two = on && place > 0;
        __gr_picture = place > 0 ? place : FIRST;
    }
    return __gr_two;
}

void gr_show(void)
{
    if (__gr_two) {
        int place = dos_flip(1);
        if (place > 0) {
            __gr_picture = place;
            return;
        }
        gr_double(0);                      /* a program that we have started has used the screen */
    }
    gr_waitframe();
}
