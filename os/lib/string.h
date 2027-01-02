/* string.h - strings are char arrays that end with a 0 tryte. */
#ifndef STRING_H
#define STRING_H

#include <stddef.h>

void *memcpy(void *to, const void *from, int count);
void *memmove(void *to, const void *from, int count);
void *memset(void *to, int value, int count);
int   memcmp(const void *a, const void *b, int count);
void *memchr(const void *s, int value, int count);

int   strlen(const char *s);
char *strcpy(char *to, const char *from);
char *strncpy(char *to, const char *from, int count);
char *strlcpy(char *to, const char *from, int size);    /* always terminated; size counts the 0 */
char *strlcat(char *to, const char *from, int size);
char *strcat(char *to, const char *from);
char *strncat(char *to, const char *from, int count);
int   strcmp(const char *a, const char *b);
int   strncmp(const char *a, const char *b, int count);
int   stricmp(const char *a, const char *b);            /* ignores case */
int   strnicmp(const char *a, const char *b, int count);
char *strchr(const char *s, int c);
char *strrchr(const char *s, int c);
char *strstr(const char *s, const char *find);
char *stristr(const char *s, const char *find);         /* ignores case */
int   strspn(const char *s, const char *set);
int   strcspn(const char *s, const char *set);
char *strpbrk(const char *s, const char *set);
char *strtok(char *s, const char *separators);
char *strdup(const char *s);
char *strupr(char *s);
char *strlwr(char *s);
char *strtrim(char *s);                                 /* takes blanks, tabs and line ends off both ends; returns s */
int   strreplace(char *to, const char *from, const char *old, const char *new, int size);
                                                        /* every old becomes new. Always terminated; returns the whole length, so
                                                           size or more means that something is missing. INT_MAX at most */
int   strlike(const char *s, const char *pattern);      /* 1 when all of s fits: ? one character, * any number of them, # a digit,
                                                           [a-z_] one of these, [!a-z] none of these */
char *strerror(int error);                              /* text for a negative system call result */

#endif
