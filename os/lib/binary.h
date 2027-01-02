/* binary.h - bytes, numbers and texts of binary computers. The formats are in docs/spec/12-binary.md.

   Bytes here are loose: one byte, 0 to 255, in each tryte. Whatever comes from outside may be wrong, so every function
   looks at every value it reads. What is no byte is an error and never cut to one. */
#ifndef BINARY_H
#define BINARY_H

/* --- whole numbers of 1 to 8 bytes --- how is a sum of these; 0: from 0 up, the lowest byte first */
#define BIN_SIGNED 1                   /* two's complement */
#define BIN_BIG    3                   /* the highest byte first, as the Internet does it */

/* They return 1, or 0 when the number does not fit or something is no byte; then nothing was changed. A word ends at
   193,710,244, which is less than 32 bits. The others use numbers of several words (wide.h): 2 hold every number of 4
   bytes, 3 every number of 8. */
int bin_read(int *value, const char *bytes, int size, int how);
int bin_write(char *bytes, int value, int size, int how);
int bin_read_wide(int *r, int words, const char *bytes, int size, int how);
int bin_write_wide(char *bytes, const int *a, int words, int size, int how);

/* --- real numbers --- IEEE 754 with 2, 4 or 8 bytes; of how only BIN_BIG counts */
#define REAL_NUMBER   0                /* the nearest number there is */
#define REAL_LARGE    1                /* too large: the largest float, or infinity in the bytes */
#define REAL_SMALL    2                /* nearer to 0 than to any other number, and 0 now */
#define REAL_INFINITE 3                /* the bytes were infinity: the largest float */
#define REAL_NAN      4                /* the bytes were no number: 0 */
#define REAL_ROUNDED  5                /* only bin_read_digits: more digits would be needed */
/* and -1: the size is another one, or something is no byte */
int bin_read_real(float *value, const char *bytes, int size, int how);
int bin_write_real(char *bytes, float value, int size, int how);

/* A float has 6 decimal digits and a double 15 to 17. This way nothing is lost: the value is the wide number r times
   base to the power of exponent, base 10 or 3. Reading takes as many digits as r can hold (2 words: 16 or 17 decimal
   ones) and leaves out zeros at the end; REAL_NUMBER means that it is the very same number. Writing gives the nearest. */
int bin_read_digits(int *r, int words, int *exponent, const char *bytes, int size, int how, int base);
int bin_write_digits(char *bytes, const int *a, int words, int exponent, int size, int how, int base);

/* --- arithmetic as on a machine with 32 bits --- A number is int x[2]: its lower 16 bits, then its upper 16 bits, each
   0 to 65535. What does not fit in 32 bits is lost, as there. r may be the same number as a or b. */
void u32_set(int *r, int high, int low);
void u32_add(int *r, const int *a, const int *b);
void u32_sub(int *r, const int *a, const int *b);
void u32_mul(int *r, const int *a, const int *b);
void u32_and(int *r, const int *a, const int *b);
void u32_or(int *r, const int *a, const int *b);
void u32_xor(int *r, const int *a, const int *b);
void u32_not(int *r, const int *a);
void u32_shl(int *r, const int *a, int n);       /* 0 to 32 places */
void u32_shr(int *r, const int *a, int n);
void u32_rol(int *r, const int *a, int n);       /* round in a circle: what falls off comes in on the other side */
void u32_ror(int *r, const int *a, int n);
void u32_div(int *quotient, int *rest, const int *a, const int *b);             /* by 0: all ones, and the rest is a */
/* One order for the binary coprocessor U27, r = a order b. It returns the status, in trits from the lowest: the sign of r, a carry, an overflow; or 0 when
   the computer has nobody to ask, and then nothing was done. upper gets the upper half of a product or the rest of a division and may be NULL.
   Above, only multiplying and dividing go this way: for the others the way is longer than the work. */
#define U32_AND       1
#define U32_OR        2
#define U32_XOR       3
#define U32_NOT       4                /* without b, which may be NULL */
#define U32_ADD       5
#define U32_SUBTRACT  6
#define U32_TIMES     7
#define U32_DIVIDE    8
#define U32_LEFT      9                /* by b places, 0 to 31 */
#define U32_RIGHT    10
#define U32_SIGNED   11                /* to the right, and the sign stays */
#define U32_ROTATE   12
int  u32_order(int *r, const int *a, const int *b, int order, int *upper);
int  int_order(int *a, int b, int order);                  /* the same for whole numbers, as two's complement with 32 bits: a = a order b */
int  u32_compare(const int *a, const int *b);    /* -1, 0 or 1 */
int  u32_read(int *r, const char *bytes, int how);         /* 4 bytes; 0 when something is no byte */
void u32_write(char *bytes, const int *a, int how);

/* --- texts --- */
#define TEXT_UTF8    0
#define TEXT_UTF16   1                 /* the low byte first, as Windows has it */
#define TEXT_UTF16BE 2                 /* the high byte first */
#define TEXT_LATIN1  3
#define TEXT_CP437   4                 /* the characters of the first PCs */

struct bintext {
    int code;                          /* TEXT_... */
    int replace;                       /* the character for what cannot be taken over, such as '?'. 0: stop there */
    int last;                          /* 1: nothing follows this piece, so half a character at the end is broken */
    int taken;                         /* set: how many bytes or characters were used up */
    int broken;                        /* counted up: places where the bytes are no character */
    int foreign;                       /* counted up: characters that the other side does not have */
};

/* Bytes to characters. Returns how many it wrote, at most room. It stops when the room is full, before half a character
   at the end of a piece, and with replace 0 at the first thing it had to count. */
int bin_read_text(char *text, int room, const char *bytes, int count, struct bintext *job);
/* Characters to bytes, in the same way. A character takes at most 3 bytes and is never written in part. */
int bin_write_text(char *bytes, int room, const char *text, int count, struct bintext *job);
/* The mark that may stand at the start of a file: returns its length, 0 for none, and says which code follows. */
int bin_text_mark(const char *bytes, int count, int *code);

/* --- sums --- in pieces of any length. They return 1, or 0 when something is no byte. */
int bin_crc32(int *crc, const char *bytes, int count);     /* crc[2] is a number as above and begins with 0, 0 */
int bin_sum16(int *sum, const char *bytes, int count);     /* *sum begins with 0; only the last piece may be odd. The
                                                    protocols of the Internet send 65535 - sum */
struct binsha {
    int state[16];
    int count;                         /* bytes in part */
    int blocks;                        /* of 64 bytes, before them */
    char part[64];
};
void bin_sha256_start(struct binsha *s);
int  bin_sha256(struct binsha *s, const char *bytes, int count);
void bin_sha256_end(struct binsha *s, char *digest);       /* 32 bytes */

/* --- other ways to write bytes and trytes --- also in pieces of any length:
       struct bincode c;
       bin_code_start(&c, CODE_HEX);
       n = bin_code(&c, to, from, count);     as often as there is something
       n = bin_code_end(&c, to);              what was held back, and the end
   Both return how many trytes they wrote, or -1 when the input cannot be meant. */
#define CODE_HEX      0                /* bytes to two small letters or digits each */
#define CODE_UNHEX    1                /* and back; blanks and ends of lines between two bytes are skipped */
#define CODE_BASE64   2
#define CODE_UNBASE64 3                /* the = at the end have to be there */
#define CODE_PACK     4                /* bytes to the packing PACK_BYTES of pack.h, 7 in 4 trytes, with its end */
#define CODE_UNPACK   5                /* repeated groups (PACK_REPEAT) are refused, only unpack() knows them */
#define CODE_TRITS    6                /* any trytes to bytes, 5 in 9: the inside of a .TRB file */
#define CODE_UNTRITS  7

struct bincode {
    int  what;
    int  held;                         /* so many wait for the rest of their group */
    int  ended;
    char part[9];
};
void bin_code_start(struct bincode *c, int what);
int  bin_code_room(int what, int count);         /* what `to` needs for count trytes; for the end 9 */
int  bin_code(struct bincode *c, char *to, const char *from, int count);
int  bin_code_end(struct bincode *c, char *to);

/* --- .TRB files --- a head of 16 bytes and CODE_TRITS */
#define TRB_HEAD    16
#define TRB_MOST    107616802          /* trytes, so that the bytes can be counted in a word */
#define TRB_TRYTES  0                  /* kinds, only a hint */
#define TRB_TEXT    1
#define TRB_BYTES   2
#define TRB_PROGRAM 3

struct trbhead {
    int kind;
    int trytes;
    int crc[2];                        /* bin_crc32 of all bytes behind the head */
};
int  trb_size(int trytes);             /* bytes behind the head, or -1: too many */
void trb_write(char *bytes, const struct trbhead *head);
int  trb_read(struct trbhead *head, const char *bytes, int count);         /* 1, or 0: this is no such file */

struct trblook {                       /* all 0 to begin with */
    int  count;
    int  text;                         /* so many were characters */
    int  bytes;                        /* so many were bytes */
    char first[4];
};
void trb_look(struct trblook *look, const char *trytes, int count);        /* once for every piece of the content */
int  trb_kind(const struct trblook *look);       /* then this is its kind */

#endif
