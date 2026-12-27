/* text.h - the text of one file.

   The characters live in a chain of blocks. Typing moves only the rest of one block, so it takes the same time
   in a file of ten lines and in one of ten thousand, and no block ever has to grow. A position is an offset
   from the start of the text; lines count from 0 and are separated by '\n'. */
#ifndef TEXT_H
#define TEXT_H

#define BLOCK_TEXT 1458                /* two disk sectors, so that loading reads straight into the blocks */

struct block {
    struct block *next;
    struct block *prev;
    int  used;                         /* characters */
    int  lines;                        /* line feeds among them */
    int  state;                        /* syntax state in front of the first character, see syntax.c */
    int  changed;                      /* 1: the state behind the last character has to be worked out again */
    struct crate *crate;               /* where its memory comes from, see text.c */
    char text[BLOCK_TEXT];
};

struct text {
    struct block *first;
    int  length;                       /* characters */
    int  lines;                        /* line feeds; the number of lines is one more */
    int  changed;                      /* 1 when some block is marked as changed */
    struct block *at;                  /* the block found last: the next question is nearly always near it */
    int  at_offset;                    /* where that block begins ... */
    int  at_line;                      /* ... and how many line feeds come before it */
};

struct text *text_new(void);                                   /* NULL without memory, as below */
void text_free(struct text *t);
int  text_insert(struct text *t, int offset, const char *s, int count);   /* 0: no memory, nothing changed */
void text_delete(struct text *t, int offset, int count);
int  text_replace(struct text *t, int offset, int remove, const char *s, int insert);  /* 0: no memory, nothing changed */
struct block *text_append_block(struct text *t);               /* for loading: an empty block at the end */
void text_loaded(struct text *t, struct block *b, int used, int lines);   /* ... and what was put into it */

int  text_copy(struct text *t, int offset, char *to, int count);
int  text_char(struct text *t, int offset);                    /* '\n' behind the end */
char *text_after(struct text *t, int offset, int *count);      /* the characters from offset on, as far as they lie together */
char *text_before(struct text *t, int offset, int *count);     /* the same for those before it; points at the first of them */

int  text_line_of(struct text *t, int offset);
int  text_line_start(struct text *t, int line);                /* offset of a line; the last one when there is no such line */
int  text_start(struct text *t, int offset);                   /* start of the line that holds the offset */
int  text_end(struct text *t, int offset);                     /* offset of its '\n', or the length */
int  count_lines(const char *s, int count);

#endif
