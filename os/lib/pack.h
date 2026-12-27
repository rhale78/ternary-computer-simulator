/* pack.h - several characters in one tryte.

   A tryte has 19,683 values, far more than a letter needs. The packings below put two to four characters into it, or
   seven into a few trytes. PACK_UNICODE is what TernDOS uses everywhere else: one character per tryte. */
#ifndef PACK_H
#define PACK_H

#define PACK_BASE64DENSE 0             /* A-Z a-z 0-9 + /: seven in three trytes */
#define PACK_BASE64      1             /* the same letters, two per tryte: easier to take apart */
#define PACK_LOWER       2             /* blank and a-z, three per tryte */
#define PACK_UPPER       3             /* blank and A-Z, three per tryte */
#define PACK_ASCII       4             /* 1 to 127, two per tryte */
#define PACK_UNICODE     5             /* one per tryte */
#define PACK_BYTES       6             /* 0 to 255, seven in four trytes */
#define PACK_DIGITS      7             /* 0-9, four per tryte */
#define PACK_SYMBOLS     8             /* blank, 0-9 and + - . , : ; / * = ( ) % $ # & E, three per tryte */
#define PACK_WIDE        9             /* one per word */

/* flags for pack(), one trit each */
#define PACK_REPEAT 1                  /* write equal groups once, with a count */
#define PACK_SELF   3                  /* begin with the name of the packing, so that a reader needs to know nothing */
#define PACK_MORE   9                  /* the same, and another part of the text follows in another packing */

#define PACK_SELF_NAMED PACK_BASE64DENSE  /* what to tell unpack() about a text that names its packing */

/* Packs length characters and an end. Returns the number of trytes; to needs room for length + 8, with PACK_WIDE for
   twice that. When character i does not fit, the result is -1 - i: it is not in the set, or it begins three blanks that
   would share a tryte and end the text (use PACK_SELF for such a text). */
int pack(char *to, const char *text, int length, int packing, int flags);

/* Unpacks a text of at most size trytes; for one that your own program holds, sizeof tells that. Writes at most room
   trytes, the 0 at the end included, and returns how many characters the whole text has. -1 when something in it has no
   meaning or when size trytes hold no end, so a text from a file or from another computer can do no harm. If end is not
   NULL, it is set behind the packed text. Blanks at the end of a text in letters or symbols are lost, unless it names
   its packing. */
int unpack(char *to, int room, const char *from, int size, int packing, char **end);

/* Unpacks only count characters, from number first on (0 is the first one), and a 0. Returns how many it wrote: fewer when
   the text or the room ends before, -1 as above. It reads no further than it has to. */
int unpack_part(char *to, int room, const char *from, int size, int packing, int first, int count);

/* Two characters in one word, for a register: number first in the low tryte and the next one in the high tryte. A
   character behind the end is 0. */
int unpack_word(const char *from, int size, int packing, int first);

#endif
