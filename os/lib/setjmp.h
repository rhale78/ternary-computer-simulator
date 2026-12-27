/* setjmp.h - jump back out of many function calls at once. */
#ifndef SETJMP_H
#define SETJMP_H

typedef int jmp_buf[5];            /* X, Y, FP, SP and the return address */

int  setjmp(jmp_buf where);        /* 0 the first time, longjmp's value after a jump */
void longjmp(jmp_buf where, int value);

#endif
