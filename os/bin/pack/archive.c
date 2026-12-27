/* archive.c - reads and writes the parts of an archive. */
#include "pack.h"
#include <stdlib.h>
#include <string.h>

#define VERSION 1

int archive_check(FILE *f)
{
    return getc(f) == 'T' && getc(f) == 'P' && getc(f) == VERSION;
}

void archive_begin(FILE *f)
{
    fputs("TP", f);
    putc(VERSION, f);
}

static void put_word(char *to, int value)
{
    *(int *)to = value;
}

static void write_with_sum(FILE *f, char *head, int length)
{
    put_word(head + length, sum_add(SUM_START, head, length));
    fwrite(head, 1, length + 2, f);
}

void archive_end(FILE *f, int count)
{
    char head[5];
    head[0] = 'E';
    put_word(head + 1, count);
    write_with_sum(f, head, 3);
}

void member_write(FILE *f, const struct member *m)
{
    char head[PATH_MAX + 9];
    int length = strlen(m->name);
    head[0] = m->kind;
    head[1] = length;
    memcpy(head + 2, m->name, length);
    head[length + 2] = m->attr;
    put_word(head + length + 3, m->date);
    put_word(head + length + 5, m->time);
    write_with_sum(f, head, length + 7);
}

int member_read(FILE *f, struct member *m)
{
    char head[PATH_MAX + 9];
    int length = 3;                        /* of what the sum is about */
    int name = 0;
    if (fread(head, 1, 2, f) != 2) {
        return E_LOST;
    }
    m->kind = head[0];
    if (m->kind == 'F' || m->kind == 'D') {
        name = head[1];
        if (name < 1 || name >= PATH_MAX) {
            return E_LOST;
        }
        length = name + 7;
    } else if (m->kind != 'E') {
        return E_LOST;
    }
    if (fread(head + 2, 1, length, f) != length || *(int *)(head + length) != sum_add(SUM_START, head, length)) {
        return E_LOST;
    }
    if (m->kind == 'E') {
        m->count = *(int *)(head + 1);
        return 0;
    }
    memcpy(m->name, head + 2, name);
    m->name[name] = 0;
    m->attr = head[name + 2];
    m->date = *(int *)(head + name + 3);
    m->time = *(int *)(head + name + 5);
    return 0;
}

/* A block: 'S' stored or 'Z' packed, two words (its length, the length here), and then the trytes. Behind the last block
   stand a 'C' and the sum of the whole content. */
int content_write(FILE *f, FILE *from, int *size, int *packed)
{
    char *block = malloc(2 * BLOCK);
    char *small = block + BLOCK;
    int sum = SUM_START;
    int count;
    int result = 0;
    char head[5];
    *size = *packed = 0;
    if (block == NULL) {
        return E_NOMEM;
    }
    while ((count = fread(block, 1, BLOCK, from)) > 0) {
        int length = squeeze(block, count, small);
        if (length < 0) {
            result = length;
            break;
        }
        sum = sum_add(sum, block, count);
        head[0] = length ? 'Z' : 'S';
        put_word(head + 1, count);
        put_word(head + 3, length ? length : count);
        fwrite(head, 1, 5, f);
        fwrite(length ? small : block, 1, length ? length : count, f);
        *size += count;
        *packed += length ? length : count;
        if (ferror(f)) {
            result = errno;
            break;
        }
    }
    if (result == 0 && ferror(from)) {
        result = errno;
    }
    free(block);
    head[0] = 'C';
    put_word(head + 1, sum);
    fwrite(head, 1, 3, f);
    return result;
}

/* Reads what stands in front of a block. Returns 1 for a block, 0 for the end with *length as the sum, or an error. */
static int block_read(FILE *f, int *kind, int *length, int *packed)
{
    char head[5];
    if (fread(head, 1, 3, f) != 3) {
        return E_LOST;
    }
    *kind = head[0];
    *length = *(int *)(head + 1);
    if (*kind == 'C') {
        return 0;
    }
    if (*kind != 'S' && *kind != 'Z' || fread(head + 3, 1, 2, f) != 2) {
        return E_LOST;
    }
    *packed = *(int *)(head + 3);
    if (*length < 1 || *length > BLOCK || *packed < 1 || *packed > *length || *kind == 'S' && *packed != *length) {
        return E_LOST;
    }
    return 1;
}

int content_read(FILE *f, FILE *to, int unpack, int *size, int *packed)
{
    char *block = unpack ? malloc(2 * BLOCK) : NULL;
    char *small = block + BLOCK;
    int sum = SUM_START;
    int good = 1;
    int result;
    int kind;
    int length;
    int here;
    *size = *packed = 0;
    if (unpack && block == NULL) {
        return E_NOMEM;
    }
    while ((result = block_read(f, &kind, &length, &here)) > 0) {
        *size += length;
        *packed += here;
        if (!unpack) {
            fseek(f, here, SEEK_CUR);
            continue;
        }
        if (fread(small, 1, here, f) != here) {
            result = E_LOST;
            break;
        }
        if (good && kind == 'Z' && !expand(small, here, block, length)) {
            good = 0;                      /* the blocks behind it are still where they belong */
        }
        if (!good) {
            continue;
        }
        sum = sum_add(sum, kind == 'Z' ? block : small, length);
        if (to && fwrite(kind == 'Z' ? block : small, 1, length, to) != length) {
            result = errno ? errno : E_DISKFULL;
            break;
        }
    }
    if (result == 0 && unpack && (!good || sum != length)) {
        result = E_SPOILED;
    }
    free(block);
    return result;
}

int content_copy(FILE *f, FILE *to)
{
    char *block = malloc(BLOCK);
    int result = block ? 1 : E_NOMEM;
    char head[5];
    while (result > 0) {
        int kind;
        int length;
        int here;
        result = block_read(f, &kind, &length, &here);
        head[0] = kind;
        put_word(head + 1, length);
        put_word(head + 3, here);
        if (result >= 0) {
            fwrite(head, 1, result ? 5 : 3, to);
        }
        if (result > 0) {
            if (fread(block, 1, here, f) != here) {
                result = E_LOST;
            } else {
                fwrite(block, 1, here, to);
            }
        }
    }
    free(block);
    return result;
}
