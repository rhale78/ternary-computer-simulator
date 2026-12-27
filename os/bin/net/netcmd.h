/* netcmd.h - what the parts of NET know about each other.

   main.c     the command line and the page that NET alone shows
   share.c    NET SHARE: gives others a directory
   copy.c     NET DIR and NET COPY: the other side of NET SHARE
   part.c     a file that is not complete yet
   chat.c     NET CHAT

   NET SHARE is a server. A client opens a stream to port 5, says in one line of text what it wants, and gets one line back:
   "OK", or "NO" and the reason. The words of a line are separated by tabs.

       DIR  path               OK, then a line for every file: name, size, date, time, D for a directory
       GET  path               OK and the size, then the contents
       GET  path  B            OK, the size and B, then the contents as stream_write_bytes sends them
       PUT  path  name         OK; now the client sends the contents, and when they are safe comes a second OK
       PUTB path  name         the same, and the contents come from stream_write_bytes

   Every path begins at the shared directory. The end of the contents is the end of the stream.
   Stations from before 2026-12-25 do not know the B: to GET they answer without it, and to PUTB they say NO and that they
   do not understand. Then everything goes as it always did. */
#ifndef NETCMD_H
#define NETCMD_H

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>
#include <net.h>

#define SHARE_PORT 5
#define CHAT_PORT  7
#define LINE       243                     /* longest line of the protocol */
#define STRANGE    "I do not understand that"

int net_share(int argc, char **argv);
int net_dir(int argc, char **argv);
int net_copy(int argc, char **argv);
int net_chat(void);

/* A file on its way in. It has another name until all of it is there, so a broken transfer never replaces a good file. */
struct part {
    FILE *file;
    char  whole[PATH_MAX];                 /* what it will be called */
    char  unfinished[PATH_MAX];
    int   size;
};
int  part_begin(struct part *p, const char *path, char *why);    /* 1, or 0 and the reason; why has LINE trytes */
int  part_write(struct part *p, const char *data, int count);    /* 0 when the disk is full */
int  part_finish(struct part *p, char *why);
void part_give_up(struct part *p);

#endif
