/* tercet_check.c - check sums of bytes in Tercet; the work is done by binary.h. */
#include <tercet.h>
#include <binary.h>
#include <string.h>

#define LIST(p) ((struct t_list *)(p))

static void put_hex(int value, int digits)
{
    while (digits--) {
        t_putc("0123456789abcdef"[value / (digits == 3 ? 4096 : digits == 2 ? 256 : digits == 1 ? 16 : 1) % 16]);
    }
}

int t_check(int list, int name, int line)
{
    struct t_text *t = (struct t_text *)name;
    struct t_list *l = LIST(list);
    struct binsha sha;
    char part[128];
    int crc[2] = { 0, 0 };
    int sum = 0;
    int what = strcmp(t->at, "crc32") == 0 ? 1 : strcmp(t->at, "sum16") == 0 ? 2 : strcmp(t->at, "sha256") == 0 ? 3 : 0;
    int mark;
    if (what == 0) {
        mark = t_open(line);
        t_puts("a check sum is \"crc32\", \"sum16\" or \"sha256\", not ", 49);
        t_put_quoted(name);
        t_fail(t_close(mark), line);
    }
    bin_sha256_start(&sha);
    for (int i = 0; i < l->count;) {
        int count = 0;
        while (count < 128 && i < l->count) {
            int value = l->at[i++];
            if (value < 0 || value > 255) {
                t_kind = T_NUMBER;
                t_failn("%d is no byte", value, 0, line);
            }
            part[count++] = value;
        }
        if (what == 1) {
            bin_crc32(crc, part, count);
        } else if (what == 2) {
            bin_sum16(&sum, part, count);
        } else {
            bin_sha256(&sha, part, count);
        }
    }
    mark = t_open(line);
    if (what == 1) {
        put_hex(crc[1], 4);
        put_hex(crc[0], 4);
    } else if (what == 2) {
        put_hex(sum, 4);
    } else {
        bin_sha256_end(&sha, part);
        for (int i = 0; i < 32; i++) {
            put_hex(part[i], 2);
        }
    }
    return t_close(mark);
}
