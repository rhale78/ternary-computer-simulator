/* grep.h - patterns for GREP. */
#ifndef GREP_H
#define GREP_H

/* Reads a pattern. Returns NULL, or what is wrong with it. */
char *pattern_read(const char *text, int any_case);
/* Does it occur in this line? The time grows with the length of the line times that of the pattern, never faster. */
int   pattern_found(const char *line, int length);

#endif
