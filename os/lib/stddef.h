/* stddef.h - sizes and NULL. There is no unsigned type in balanced ternary, so size_t is a plain int. */
#ifndef STDDEF_H
#define STDDEF_H

#ifndef NULL
#define NULL 0
#endif

typedef int size_t;
typedef int ptrdiff_t;

#define offsetof(type, member) ((int)&((type *)0)->member)

#endif
