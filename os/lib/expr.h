/* expr.h - works out expressions such as "(3 + 0t1T0) * 2". Shared by CALC, DEBUG and SET /A. */
#ifndef EXPR_H
#define EXPR_H

/* Reads as much of *text as is an expression and moves *text behind it. When something is wrong, *error points at
   a short explanation; otherwise it is left alone. lookup gives names a value (it may be NULL): it returns 1
   and stores the value when it knows the name. */
int expression(const char **text, char **error, int (*lookup)(const char *name, int *value));

#endif
