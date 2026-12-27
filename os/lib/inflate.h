/* inflate.h - unpacks what PNG, ZIP and GZIP have packed: DEFLATE, RFC 1951, and the frame ZLIB around it, RFC 1950. */
#ifndef INFLATE_H
#define INFLATE_H

/* The packed bytes come from more(): it lets *piece point to the next ones, one in each tryte, and returns how many, 0 at
   the end. The unpacked ones go to take(), in pieces of up to 32,768; it returns 0 when it needs no more.
   framed: 1 with the frame ZLIB, whose sum is checked, 0 without.
   1: all is unpacked, or take() had enough. 0: the data is damaged; what came before was given to take(). E_NOMEM: it needs
   75,000 trytes, for itself, and gives them back. One at a time in a program. */
int inflate(int (*more)(void *with, const char **piece), int (*take)(void *with, const char *bytes, int count), void *with, int framed);

#endif
