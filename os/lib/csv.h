/* csv.h - tables as text: a line for each row, commas between the columns. A column with a comma, a quote or a line end in
   it stands in quotes, and a quote in it is written twice. */
#ifndef CSV_H
#define CSV_H

/* Copies the next column, cut to `size` trytes with its 0, and moves *at behind it.
   1: another one follows in this row, 0: it was the last one, -1: there is nothing left. */
int  csv_read(const char **at, char *to, int size);

/* Writes one column, in quotes when it needs them, and a 0. It may become twice as long as the text and 3 trytes more.
   Returns the length. */
int  csv_write(char *to, const char *text);

#endif
