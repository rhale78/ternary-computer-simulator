/* trouble.c - the numbers that ERR gives to the errors. They are those of QBasic, so that old programs find what they
   look for. An error is known here by a part of its message. */
#include "basic.h"

struct trouble {
    int number;
    const char *part;                  /* of the message */
    const char *message;               /* what ERROR n says, NULL: the first part is all */
};

/* The first line that fits counts. */
static const struct trouble troubles[] = {
    { 1,  "NEXT was reached without", "This NEXT was reached without its FOR" },
    { 2,  "The next DATA item is", "The next DATA item is not what I need" },
    { 3,  "RETURN without GOSUB", NULL },
    { 4,  "There are no more DATA to read", NULL },
    { 5,  "The angle is too large", "This value makes no sense here" },
    { 6,  "too large for", "The number is too large" },
    { 6,  "The number is too large", NULL },
    { 6,  "too large together", NULL },
    { 7,  "There is not enough memory", NULL },
    { 7,  "Not enough memory", NULL },
    { 7,  "need too much memory", NULL },
    { 7,  "too many GOSUBs", NULL },
    { 7,  "call each other too often", NULL },
    { 9,  "outside of the array", "The index is outside of the array" },
    { 9,  "This array needs", NULL },
    { 10, "has its size already", "This array has its size already" },
    { 9,  "This array has", NULL },
    { 11, "I cannot divide by zero", NULL },
    { 6,  "A TRIT is", "The number is too large for a TRIT" },
    { 13, "but I need a number", "I need a number here, not a text" },
    { 14, "The text is too long", NULL },
    { 20, "RESUME without an error", NULL },
    { 52, "is not open", "The file is not open" },
    { 52, "Files have the numbers", NULL },
    { 54, "need a file that is open for", "The file is open for something else" },
    { 59, "The record is longer than LEN", NULL },
    { 63, "in a file are counted from 1", NULL },
    { 13, "needs a fixed length", "A text in a RANDOM file needs a fixed length" },
    { 54, "is open for", "The file is open for something else" },
    { 55, "belongs to another open file", "The number belongs to another open file" },
    { 57, "I cannot write into this file", NULL },
    { 57, "The operation failed", NULL },
    { 58, "Already exists", NULL },
    { 61, "The disk is full", NULL },
    { 61, "Is the disk full?", NULL },
    { 62, "The file has come to its end", NULL },
    { 62, "There is no more input", NULL },
    { 64, "Invalid name", "Invalid name or value" },
    { 64, "The speed of COM1", "COM1 does not take this option" },
    { 64, "COM1 checks each", NULL },
    { 64, "COM1 sends whole", NULL },
    { 64, "COM1 has one stop", NULL },
    { 64, "COM1 has no such wire", NULL },
    { 64, "The queue of COM1", NULL },
    { 64, "COM1 does not know", NULL },
    { 55, "COM1 is open already", NULL },
    { 57, "has arrived damaged", NULL },
    { 68, "COM1 is in use", "COM1 is in use by another program" },
    { 68, "only one serial port", NULL },
    { 69, "than its queue can hold", "More has come over COM1 than its queue can hold" },
    { 67, "Too many open files", NULL },
    { 53, "File not found", NULL },
    { 70, "Access denied", NULL },
    { 75, "That is a directory", NULL },
    { 76, "Not a directory", NULL },
    { 76, "There is no directory", "There is no such directory" },
    { 0, NULL, NULL }
};

int error_number(const char *message)
{
    for (const struct trouble *t = troubles; t->number; t++) {
        if (strstr(message, t->part)) {
            return t->number;
        }
    }
    return 5;                          /* a value that makes no sense */
}

const char *error_message(int number)
{
    for (const struct trouble *t = troubles; t->number; t++) {
        if (t->number == number) {
            return t->message ? t->message : t->part;
        }
    }
    return NULL;
}
