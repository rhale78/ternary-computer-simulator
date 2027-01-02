/* STORE - the shared libraries in C:\STORE.
     STORE                        what is there, and how many programs use it
     STORE GET program [/Q]       fetches what a program needs: from beside it, from H:\STORE, from another computer
     STORE ADD file.LIB           puts a library into the store
     STORE FROM [computer | /D]   which computer to ask
     STORE CLEAN [/Y]             removes what no program on drive C uses
   docs/spec/14-shared-libraries.md has the formats and the rules. The library functions that start a program run STORE GET when a library
   is missing, so this program has none itself: SystemBuilder builds it complete. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <conio.h>
#include <dos.h>
#include <tools.h>
#include <inet.h>
#include <binary.h>

#define STORE     "C:\\STORE"
#define FROM_FILE STORE "\\FROM.TXT"
#define MOST      60                    /* libraries that the list and CLEAN look at */
#define WAIT_MS   5000

struct head {                           /* of a .LIB */
    char magic[2];
    int format;
    char id[12];                        /* name of 9 characters and version of 3 numbers */
    int checksum, shared, values, zeros, relocations, shared_addresses, own_addresses, uses, body;
    char reserved[2];
};

struct record {                         /* in a program: a library that it was built with */
    char id[12];
    int checksum, variables, calls, addresses, own;
    char digest[16];                    /* the first half of the SHA-256 of the library: a checksum can be forged */
};

struct entry {                          /* in the store */
    char id[12];
    int checksum, size, users;
};

static struct entry list[MOST];
static int count;
static int unread;                      /* a folder or a program that could not be read: then nobody knows what is in use */
static int is_quiet;

/* "STDC 1.0.0". Two at most in one printf. */
static char *name_of(const char *id)
{
    static char texts[2][40];
    static int turn;
    char *text = texts[turn ^= 1];
    char name[10];
    strlcpy(name, id, 10);
    sprintf(text, "%s %d.%d.%d", name, id[9], id[10], id[11]);
    return text;
}

/* C:\STORE\STDC\1.0.0\12345678.LIB. The number is the checksum: two builds of one version stand side by side, too, and none ever takes the
   place of another one. library.c of the kernel makes the same path. */
static void path_of(char *path, const char *folder, const char *id, int checksum)
{
    char name[10];
    strlcpy(name, id, 10);
    snprintf(path, PATH_MAX, "%s\\%s\\%d.%d.%d\\%d.LIB", folder, name, id[9], id[10], id[11], checksum);
}

static int is_name(const char *id)
{
    int i;
    for (i = 0; i < 9 && id[i]; i++) {
        if (!(id[i] >= 'A' && id[i] <= 'Z' || id[i] >= '0' && id[i] <= '9')) {
            return 0;
        }
    }
    return i > 0 && id[9] >= 0 && id[10] >= 0 && id[11] >= 0;
}

/* Reads a whole library and adds it up. 1: it is one and it is undamaged. 0: it is not. Less than 0: an error. */
static int check(const char *path, struct head *head)
{
    char piece[729];
    int sum = 0;
    int left;
    int n;
    FILE *f = fopen(path, "rb");
    if (f == NULL) {
        return errno;
    }
    n = fread(head, 1, sizeof(*head), f);
    if (n != sizeof(*head) || head->magic[0] != 'T' || head->magic[1] != 'L' || head->format != 1 || head->body < 0 || !is_name(head->id)) {
        fclose(f);
        return 0;
    }
    left = head->checksum;
    head->checksum = 0;
    for (char *p = (char *)head; p < (char *)(head + 1); p++) {
        sum = sum * 31 + *p;
    }
    head->checksum = left;
    left = head->body;
    while (left > 0 && (n = fread(piece, 1, left < 729 ? left : 729, f)) > 0) {
        left -= n;
        for (int i = 0; i < n; i++) {
            sum = sum * 31 + piece[i];
        }
    }
    n = ferror(f) ? errno : left == 0 && sum == head->checksum;
    fclose(f);
    return n;
}

/* Is it the very library that the program was built with? Two bytes for a tryte, the lower one first, as in a file of the host. */
static int is_real(const char *path, const struct head *head, const char *digest)
{
    static struct binsha sha;
    char piece[243];
    char bytes[486];
    char result[32];
    int left = sizeof(*head) + head->body;
    int n;
    FILE *f = fopen(path, "rb");
    if (f == NULL) {
        return 0;
    }
    bin_sha256_start(&sha);
    while (left > 0 && (n = fread(piece, 1, left < 243 ? left : 243, f)) > 0) {
        bin_sha256(&sha, bytes, inet_encode(bytes, piece, n, INET_TRYTES));
        left -= n;
    }
    fclose(f);
    bin_sha256_end(&sha, result);
    return left == 0 && memcmp(result, digest, 16) == 0;
}

static int failed(const char *path, int error)
{
    tool_error(path, error);
    return 1;
}

/* C:\STORE, C:\STORE\STDC and C:\STORE\STDC\1.0.0 for a file in the last. What is there already stays. */
static void make_folders(char *path)
{
    for (char *p = path + 3; *p; p++) {
        if (*p == '\\') {
            *p = 0;
            dos_mkdir(path);
            *p = '\\';
        }
    }
}

/* A library that check() has seen goes into the store. digest: what a program knows about it, or NULL when its owner adds it. */
static int install(const char *from, const struct head *head, const char *digest)
{
    char path[PATH_MAX];
    char spare[PATH_MAX];
    struct head old;
    int result;
    path_of(path, STORE, head->id, head->checksum);
    if (path_exists(path) && check(path, &old) == 1 && old.checksum == head->checksum) {
        if (!is_quiet) {
            printf("%s is in the store already\n", name_of(head->id));
        }
        return 0;
    }
    make_folders(path);
    result = tool_sparename(path, spare);
    if (result == 0) {
        result = tool_copy(from, spare);
    }
    /* Somebody may have changed the file since we looked. */
    if (result == 0 && (check(spare, &old) != 1 || old.checksum != head->checksum || digest && !is_real(spare, &old, digest))) {
        result = E_DAMAGED;
    }
    if (result == 0) {
        result = dos_replace(spare, path);
    }
    if (result < 0) {
        dos_delete(spare);
        return failed(path, result);
    }
    printf("%s is in the store now\n", name_of(head->id));
    return 0;
}

/* Is it the one that the program wants? Then it goes into the store: 1. */
static int take(const char *path, const struct record *want)
{
    struct head head;
    return path_exists(path) && check(path, &head) == 1 && memcmp(head.id, want->id, 12) == 0 && head.checksum == want->checksum
        && is_real(path, &head, want->digest) && install(path, &head, want->digest) == 0;
}

/* ---- from another computer ---- */

static int read_from(char *name, int size)
{
    FILE *f = fopen(FROM_FILE, "r");
    int ok = f && fgets(name, size, f);
    if (f) {
        fclose(f);
    }
    if (ok) {
        name[strcspn(name, "\r\n")] = 0;
    }
    return ok && *name;
}

/* Only the computers of our own network: a library from the Internet would be a program of strangers. */
static int find_computer(const char *name, char *ip)
{
    int result = inet_resolve(name, ip);
    if (result < 0) {
        fprintf(stderr, "%s: %s\n", name, inet_error(result));
        return 0;
    }
    if (ip[0] != 10 || ip[1] != 18) {
        fprintf(stderr, "%s is not a computer of this network. STORE asks no others.\n", name);
        return 0;
    }
    return 1;
}

/* GET /STDC/1.0.0/12345678.LIB from HTTPD C:\STORE over there. */
static int fetch(const char *from, const struct record *want)
{
    static struct tcp t;
    char ip[4];
    char line[200];
    char path[PATH_MAX];
    char spare[PATH_MAX];
    int ok = 0;
    FILE *f;
    if (!find_computer(from, ip) || !inet_plugged(ip) || tcp_connect(&t, ip, 80, WAIT_MS) < 0) {
        return 0;
    }
    path_of(path, "", want->id, want->checksum);
    for (char *p = path; *p; p++) {
        if (*p == '\\') {
            *p = '/';
        }
    }
    sprintf(line, "GET %s HTTP/1.0\r\nHost: %s\r\n\r\n", path, from);
    tcp_puts(&t, line);
    if (tcp_wait(&t, WAIT_MS) && tcp_gets(&t, line, sizeof(line)) == 1 && strncmp(line, "HTTP/1.", 7) == 0 && strncmp(line + 8, " 200", 4) == 0) {
        while (tcp_gets(&t, line, sizeof(line)) == 1 && *line) { }
        path_join(path, STORE, "FETCHED.LIB");
        dos_mkdir(STORE);
        if (tool_sparename(path, spare) == 0 && (f = fopen(spare, "wb"))) {
            int result = tcp_take(&t, f, INET_TRYTES);
            ok = fclose(f) == 0 && result > 0 && take(spare, want);
            dos_delete(spare);
        }
    }
    tcp_close(&t);
    return ok;
}

/* ---- what programs need ---- */

/* The libraries of a program, one after the other. visit returns 0 to go on. Returns how many, or an error. */
static int each_library(const char *program, int (*visit)(const struct record *r, const char *program))
{
    char header[27];
    struct record record;
    int all;
    FILE *f = fopen(program, "rb");
    if (f == NULL) {
        return errno;
    }
    if (fread(header, 1, 27, f) != 27 || header[0] != 'T' || header[1] != 'X' || header[22] < 0 || header[22] > 9) {
        fclose(f);
        return E_FORMAT;
    }
    all = header[22];
    if (all && fseek(f, 27 + *(int *)(header + 6) + 2 * *(int *)(header + 12), SEEK_SET) != 0) {
        all = E_FORMAT;
    }
    for (int i = 0; i < all; i++) {
        if (fread(&record, 1, sizeof(record), f) != sizeof(record) || !is_name(record.id) || record.calls < 0 || record.addresses < 0 || record.own < 0
            || fseek(f, 2 * (record.calls + record.addresses + record.own), SEEK_CUR) != 0) {
            all = E_FORMAT;
        } else if ((*visit)(&record, program)) {
            break;
        }
    }
    fclose(f);
    return all;
}

static int missing;

static int get_one(const struct record *want, const char *program)
{
    char path[PATH_MAX];
    char folder[PATH_MAX];
    char name[40];
    struct head head;
    path_of(path, STORE, want->id, want->checksum);
    if (path_exists(path)) {
        if (check(path, &head) == 1 && head.checksum == want->checksum) {
            if (!is_quiet) {
                printf("%s is in the store already\n", name_of(want->id));
            }
            return 0;
        }
        /* A damaged file is replaced by what is found below. */
    }
    path_folder(program, folder);
    path_of(path, folder, want->id, want->checksum);    /* beside it, in folders as in a store */
    if (take(path, want)) {
        return 0;
    }
    strlcpy(name, want->id, 10);
    path_join(path, folder, strcat(name, ".LIB"));      /* or NAME.LIB */
    if (take(path, want)) {
        return 0;
    }
    path_of(path, "H:\\STORE", want->id, want->checksum);
    if (take(path, want)) {
        return 0;
    }
    if (read_from(name, sizeof(name)) && fetch(name, want)) {
        return 0;
    }
    fprintf(stderr, "%s needs the shared library %s, and it is nowhere to be found.\n", path_name(program), name_of(want->id));
    missing++;
    return 0;
}

static int get(const char *name)
{
    char path[PATH_MAX];
    char full[PATH_MAX];
    int result;
    if (!path_program(name, path)) {
        return failed(name, E_NOTFOUND);
    }
    path_full(full, strupr(path));
    result = each_library(full, get_one);
    if (result < 0) {
        return failed(full, result);
    }
    if (result == 0 && !is_quiet) {
        printf("%s needs no shared library\n", path_name(full));
    }
    return missing > 0;
}

/* ---- the list ---- */

static int add_entry(const char *path, struct dirent *entry)
{
    struct head head;
    char where[PATH_MAX];
    int result;
    if (stricmp(path_extension(path), ".LIB") != 0) {
        return 0;
    }
    result = check(path, &head);
    if (result == 1) {
        path_of(where, STORE, head.id, head.checksum);
    }
    if (result != 1 || !tool_sameplace(where, path)) {
        printf("%s is %s\n", path, result == 1 ? "a library in the wrong place" : "damaged");
        return 0;
    }
    if (count < MOST) {
        memcpy(list[count].id, head.id, 12);
        list[count].checksum = head.checksum;
        list[count].size = entry->size;
        list[count].users = 0;
        count++;
    }
    return 0;
}

static int count_use(const struct record *r, const char *program)
{
    for (int i = 0; i < count; i++) {
        if (list[i].checksum == r->checksum && memcmp(list[i].id, r->id, 12) == 0) {
            list[i].users++;
        }
    }
    return 0;
}

static int look_at(const char *path, struct dirent *entry)
{
    if (stricmp(path_extension(path), ".EXE") == 0) {
        int result = each_library(path, count_use);
        if (result < 0) {
            tool_error(path, result);
            unread = 1;
        }
    }
    return 0;
}

static void look(void)
{
    int result = tool_walk(STORE, 1, add_entry);
    if (result >= 0 || result == E_NOTFOUND) {
        result = tool_walk("C:\\", 1, look_at);
    }
    if (result < 0) {
        tool_error("C:\\", result);
        unread = 1;
    }
}

static int show(void)
{
    char name[40];
    look();
    if (count == 0) {
        printf("There are no shared libraries in %s\n", STORE);
        return 0;
    }
    printf("library                  trytes  programs on drive C\n");
    for (int i = 0; i < count; i++) {
        printf("%-22s %8d  %d\n", name_of(list[i].id), list[i].size, list[i].users);
    }
    if (read_from(name, sizeof(name))) {
        printf("What is missing comes from %s\n", name);
    }
    return 0;
}

static int clean(int is_sure)
{
    int unused = 0;
    look();
    for (int i = 0; i < count; i++) {
        if (list[i].users == 0) {
            printf("%s: no program on drive C uses it, %d trytes\n", name_of(list[i].id), list[i].size);
            unused++;
        }
    }
    if (count == MOST) {
        printf("There are more libraries than this program can look at.\n");
    }
    if (unused == 0) {
        printf("Every library in the store is in use\n");
        return 0;
    }
    if (unread) {
        fprintf(stderr, "Not every program could be read, so nothing is removed\n");
        return 1;
    }
    if (!is_sure) {
        int key;
        printf("Programs on other disks may still need them. Remove (Y/N)? ");
        fflush(stdout);
        key = getch();
        printf("%c\n", key > ' ' && key < 127 ? key : ' ');
        if (key != 'y' && key != 'Y') {
            return 1;
        }
    }
    for (int i = 0; i < count; i++) {
        char path[PATH_MAX];
        int result;
        if (list[i].users) {
            continue;
        }
        path_of(path, STORE, list[i].id, list[i].checksum);
        result = dos_delete(path);
        if (result < 0) {
            failed(path, result);
        } else {
            printf("%s is gone\n", name_of(list[i].id));
        }
    }
    return 0;
}

static int from(const char *name)
{
    char ip[4];
    char now[40];
    FILE *f;
    if (tool_has('D')) {
        dos_delete(FROM_FILE);
        printf("No other computer is asked\n");
        return 0;
    }
    if (name == NULL) {
        if (read_from(now, sizeof(now))) {
            printf("What is missing comes from %s\n", now);
        } else {
            printf("No other computer is asked. STORE FROM computer changes that\n");
        }
        return 0;
    }
    if (strlen(name) >= sizeof(now) || !find_computer(name, ip)) {
        return 1;
    }
    dos_mkdir(STORE);
    f = fopen(FROM_FILE, "w");
    if (f == NULL) {
        return failed(FROM_FILE, errno);
    }
    fprintf(f, "%s\n", name);
    if (fclose(f) != 0) {
        return failed(FROM_FILE, errno);
    }
    printf("What is missing comes from %s. HTTPD C:\\STORE has to run there\n", name);
    return 0;
}

int main(int argc, char **argv)
{
    char *words[3] = { NULL, NULL, NULL };
    int n = 0;
    if (help_wanted(argc, argv, "STORE")) {
        return 0;
    }
    if (tool_switches(argc, argv, "QYD", "STORE") < 0) {
        return 2;
    }
    is_quiet = tool_has('Q');
    for (int i = 1; i < argc; i++) {
        if (argv[i] && n < 3) {
            words[n++] = argv[i];
        }
    }
    if (n == 0) {
        return show();
    }
    if (stricmp(words[0], "GET") == 0 && n == 2) {
        return get(words[1]);
    }
    if (stricmp(words[0], "ADD") == 0 && n == 2) {
        struct head head;
        int result = check(words[1], &head);
        if (result < 0) {
            return failed(words[1], result);
        }
        if (result == 0) {
            fprintf(stderr, "%s is no shared library, or it is damaged\n", words[1]);
            return 1;
        }
        return install(words[1], &head, NULL);
    }
    if (stricmp(words[0], "FROM") == 0 && n <= 2) {
        return from(words[1]);
    }
    if (stricmp(words[0], "CLEAN") == 0 && n == 1) {
        return clean(tool_has('Y'));
    }
    fprintf(stderr, "STORE, STORE GET program, STORE ADD file.LIB, STORE FROM computer or STORE CLEAN. Try HELP STORE\n");
    return 2;
}
