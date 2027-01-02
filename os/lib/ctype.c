/* ctype.c - questions about characters. */
#include <ctype.h>

int isdigit(int c)
{
    return c >= '0' && c <= '9';
}

int isxdigit(int c)
{
    return isdigit(c) || c >= 'A' && c <= 'F' || c >= 'a' && c <= 'f';
}

int isupper(int c)
{
    return tolower(c) != c;
}

int islower(int c)
{
    return toupper(c) != c;
}

int isalpha(int c)
{
    return c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c > 127 && (isupper(c) || islower(c));
}

int isalnum(int c)
{
    return isdigit(c) || isalpha(c);
}

int isspace(int c)
{
    return c == ' ' || c >= 9 && c <= 13;
}

int isprint(int c)
{
    return c >= ' ' && c != 127 && (c < 128 || c >= 160);
}

int ispunct(int c)
{
    return isprint(c) && c != ' ' && !isalnum(c);
}

int iscntrl(int c)
{
    return c >= 0 && !isprint(c);
}

/* In Latin-1 (224..254), Greek (945..969) and Cyrillic (1072..1103) small letters sit 32 after the capitals,
   exactly as in ASCII. Cyrillic has a second group with a distance of 80. */
static int small_step(int c)
{
    if (c < 128) {
        return c >= 'a' && c <= 'z' ? 32 : 0;
    }
    if (c >= 224 && c <= 254 && c != 247 || c >= 945 && c <= 969 && c != 962 || c >= 1072 && c <= 1103) {
        return 32;
    }
    return c >= 1104 && c <= 1119 ? 80 : 0;
}

int toupper(int c)
{
    if (c < 128) {
        return c >= 'a' && c <= 'z' ? c - 32 : c;
    }
    return c - small_step(c);
}

int tolower(int c)
{
    if (c < 128) {
        return c >= 'A' && c <= 'Z' ? c + 32 : c;
    }
    if (small_step(c + 32) == 32) {
        return c + 32;
    }
    return small_step(c + 80) == 80 ? c + 80 : c;
}
