/* HASH - the CRC-32 and the SHA-256 of files, the same numbers that other computers print.   HASH name [name ...] [/T] */
#include <stdio.h>
#include <string.h>
#include <binary.h>
#include <tools.h>

#define PIECE 1458

static char piece[PIECE];
static char bytes[9 * PIECE / 5 + 27];
static int crc[2];
static struct binsha sha;
static int failed;

static int add(const char *what, int count)
{
    return bin_crc32(crc, what, count) && bin_sha256(&sha, what, count);
}

/* Loose bytes. */
static int hash_bytes(int file, const char *path)
{
    int at = 0;
    int count;
    while ((count = dos_read(file, piece, PIECE)) > 0) {
        if (!add(piece, count)) {
            for (int i = 0; i < count; i++) {
                if (piece[i] < 0 || piece[i] > 255) {
                    fflush(stdout);
                    fprintf(stderr, "%s: tryte %d is %d, and a byte is 0 to 255. HASH /T takes every file\n", path, at + i, piece[i]);
                    return 1;
                }
            }
        }
        at += count;
    }
    return count;
}

/* The .TRB file that COPY /T would make of it. Its head is hashed first and has the sum of the rest in it, so the file is
   read twice. */
static int hash_trytes(int file)
{
    struct trbhead head;
    struct trblook look;
    struct bincode c;
    char first[TRB_HEAD];
    memset(&head, 0, sizeof(head));
    memset(&look, 0, sizeof(look));
    for (int round = 0; round < 2; round++) {
        int trytes = 0;
        int count;
        bin_code_start(&c, CODE_TRITS);
        while ((count = dos_read(file, piece, PIECE)) > 0) {
            int n = bin_code(&c, bytes, piece, count);
            if (count > TRB_MOST - trytes) {
                return E_INVALID;
            }
            trytes += count;
            if (round == 0) {
                bin_crc32(head.crc, bytes, n);
                trb_look(&look, piece, count);
            } else {
                add(bytes, n);
            }
        }
        if (count < 0) {
            return count;
        }
        count = bin_code_end(&c, bytes);
        if (round) {
            add(bytes, count);
            return trytes == head.trytes ? 0 : E_FAILED;    /* somebody writes into it */
        }
        bin_crc32(head.crc, bytes, count);
        head.trytes = trytes;
        head.kind = trb_kind(&look);
        trb_write(first, &head);
        add(first, TRB_HEAD);
        count = dos_seek(file, 0, SEEK_SET);
        if (count < 0) {
            return count;
        }
    }
    return 0;
}

static int visit(const char *path, struct dirent *entry)
{
    char digest[32];
    int file;
    int result;
    if (tool_isfolder(entry)) {
        return 0;
    }
    file = dos_open(path, O_READ + (tool_has('T') ? 0 : O_BYTES));     /* on drive H the bytes as they are there */
    if (file < 0) {
        tool_error(path, file);
        failed = 1;
        return 0;
    }
    memset(crc, 0, sizeof(crc));
    bin_sha256_start(&sha);
    result = tool_has('T') ? hash_trytes(file) : hash_bytes(file, path);
    dos_close(file);
    if (result) {
        if (result < 0) {
            tool_error(path, result);
        }
        failed = 1;
        return 0;
    }
    bin_sha256_end(&sha, digest);
    printf("%s\n  CRC-32   %04x%04x\n  SHA-256  ", path, crc[1], crc[0]);
    for (int i = 0; i < 32; i++) {
        printf("%02x", digest[i]);
    }
    putchar('\n');
    return 0;
}

int main(int argc, char **argv)
{
    int names = 0;
    if (help_wanted(argc, argv, "HASH")) {
        return 0;
    }
    if (tool_switches(argc, argv, "T", "HASH") < 0) {
        return 2;
    }
    for (int i = 1; i < argc; i++) {
        int found;
        if (argv[i] == NULL) {
            continue;
        }
        names++;
        found = tool_walk(argv[i], 0, visit);
        if (found <= 0) {
            tool_error(argv[i], found ? found : E_NOTFOUND);
            failed = 1;
        }
    }
    if (names == 0) {
        fprintf(stderr, "HASH needs the name of a file. Try HELP HASH\n");
        return 2;
    }
    return failed;
}
