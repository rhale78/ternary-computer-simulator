/* bootable.c - BOOTABLE: makes a disk or a ROM that starts a program without TernDOS.
 *
 * Three kinds:
 *   usual  a disk with the program in C:\BOOT, and settings for the ROM that say: start this one. So it has the services of the ROM,
 *          and what the C library needs of TernDOS. See os/bios.
 *   /B     the boot sector of the disk loads it, as it otherwise loads the kernel. Then nothing else is in the machine.
 *   /R     a ROM in place of the BIOS. It copies the program into the RAM.
 * "tern bootable" on the host makes the last two as well (BootMedia.cs). How a disk is laid out: docs/os/file-system.md. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>

#define PORT_COMMAND 54
#define PORT_SECTOR  55
#define PORT_ADDRESS 56
#define PORT_COUNT   57
#define PORT_STATUS  58
#define PORT_PENDING 9
#define DISK_LINE    2                     /* its trit in PENDING has the weight 9 */

#define SECTOR      729
#define FAT_FIRST   1
#define FAT_SECTORS 54
#define KERNEL      55                      /* the sectors that the boot code loads: 55 to 297 */
#define MOST_KERNEL 243
#define ROOT        298
#define DATA        299
#define CLUSTERS    19683
#define PARAMETERS  9
#define AFTER_LABEL 47
#define SETTINGS    700                     /* struct settings in os/bios/rom.h */
#define START_PROGRAM 3

#define ROM_SIZE    19683
#define ROM_FIRST   -1604164
#define RESET       -1594323                /* the centre: here the processor begins */
#define BOOT_SECTOR -790000                 /* here the ROM puts sector 0 */
#define USUAL       1000                    /* where a program goes, as with tern run --bare */

struct exe {
    char magic[2];
    int version, entry, image, bss, stack, relocations, text, trusted;
    char other[4];
    char libraries;             /* shared ones, which only TernDOS can load */
    char reserved[4];
};

struct entry { char name[16]; char attributes; int first; int size; int date; int time; int nothing; };

extern char copy_part[], copy_from[], copy_to[], copy_count[], start_part[], start_stack[], start_jump[];

static int out = -1;
static char target[130];
static char sector[SECTOR];
static int fat[CLUSTERS];

static int fail(const char *what, const char *why)
{
    if (out >= 0) {
        dos_close(out);
        remove(target);
    }
    printf("BOOTABLE: %s: %s\n", what, why);
    exit(1);
    return 0;
}

static void *room(int size)
{
    void *p = calloc(size, 1);
    if (p == NULL) fail("the program", "there is not enough memory for it");
    return p;
}

static void give(const char *from, int count)
{
    int done = dos_write(out, from, count);
    if (done != count) fail(target, done < 0 ? strerror(done) : "the disk is full");
}

static void give_sector(void)
{
    give(sector, SECTOR);
    memset(sector, 0, SECTOR);
}

static void nothing(int sectors)
{
    memset(sector, 0, SECTOR);
    while (sectors-- > 0) give(sector, SECTOR);
}

/* The boot code comes from the disk in the drive, past the kernel, because no file has it. The kernel uses the same controller, so
   this waits until it is idle and keeps interrupts off until our transfer is over, as in CHKDSK. */
static void read_boot_code(void)
{
    int status;
    for (;;) {
        asm("DI");
        if (__in(PORT_STATUS) != 1 && __trit(__in(PORT_PENDING), DISK_LINE) != 1) break;
        asm("EI");
        dos_yield();
    }
    __out(PORT_SECTOR, 0);
    __out(PORT_ADDRESS, (int)sector);
    __out(PORT_COUNT, 1);
    __out(PORT_COMMAND, 1);
    while ((status = __in(PORT_STATUS)) == 1) {
    }
    __out(PORT_PENDING, 9);                 /* take back the interrupt: the kernel did not ask for it */
    asm("EI");
    if (status < 0 || sector[PARAMETERS] != 'T' || sector[PARAMETERS + 1] != 'F') fail("drive C", "its boot sector cannot be read");
}

/* Sector 0: our boot code, and what this new disk looks like. */
static void give_boot_sector(int sectors, int kernel, int load, const char *label)
{
    int *p = (int *)(sector + PARAMETERS + 2);
    read_boot_code();
    *p++ = 1;
    *p++ = sectors;
    *p++ = FAT_FIRST;
    *p++ = FAT_SECTORS;
    *p++ = ROOT;
    *p++ = DATA;
    *p++ = KERNEL;
    *p++ = kernel;
    *p++ = load;
    *p++ = load;
    memset(sector + PARAMETERS + 22, 0, AFTER_LABEL - PARAMETERS - 22);
    strcpy(sector + PARAMETERS + 22, label);
    memset(sector + SETTINGS, 0, SECTOR - SETTINGS);
}

/* The table of a disk with so many sectors, of which those from DATA on belong to one directory and one file, or to nobody. */
static void give_table(int sectors, int file_sectors)
{
    for (int i = 0; i < CLUSTERS; i++) fat[i] = i < ROOT || i >= sectors ? -3 : 0;
    fat[ROOT] = -1;
    if (file_sectors) {
        fat[DATA] = -1;
        for (int i = 1; i <= file_sectors; i++) fat[DATA + i] = i < file_sectors ? DATA + i + 1 : -1;
    }
    give((char *)fat, FAT_SECTORS * SECTOR);
}

static void give_entry(const char *name, int attributes, int first, int size)
{
    struct entry *e = (struct entry *)sector;
    struct datetime t;
    dos_gettime(&t);
    memset(sector, 0, SECTOR);
    strncpy(e->name, name, 16);
    e->attributes = attributes;
    e->first = first;
    e->size = size;
    e->date = 10000 * t.year + 100 * t.month + t.day;
    e->time = 10000 * t.hour + 100 * t.minute + t.second;
    give_sector();
}

/* --- the three kinds --- */

static void usual_disk(char *file, int size, const char *name)
{
    char full[17];
    int file_sectors = (size + SECTOR - 1) / SECTOR;
    int sectors = DATA + 1 + file_sectors;
    sprintf(full, "%s.EXE", name);
    give_boot_sector(sectors, 0, 0, "PROGRAM");
    sector[SETTINGS] = 'S';
    sector[SETTINGS + 1] = 'E';
    sector[SETTINGS + 2] = START_PROGRAM;
    strcpy(sector + SETTINGS + 5, name);
    give_sector();
    give_table(sectors, file_sectors);
    nothing(MOST_KERNEL);
    give_entry("BOOT", 1, DATA, 0);
    give_entry(full, 0, DATA + 1, size);
    give(file, size);
    memset(sector, 0, SECTOR);
    give(sector, file_sectors * SECTOR - size);
}

static void put_number(char *behind, int n) { *(int *)(behind - 2) = n; }

/* The program as it stands in the RAM, with 0 for its variables, and with every address changed. */
static char *place(char *file, int base, int *size)
{
    struct exe *e = (struct exe *)file;
    char *image;
    int *list = (int *)(file + sizeof(struct exe) + e->image);
    *size = e->image + e->bss;
    image = room(*size);
    memcpy(image, file + sizeof(struct exe), e->image);
    for (int i = 0; i < e->relocations; i++) *(int *)(image + list[i]) += base;
    return image;
}

static void jump_from(int loader, char *part, int base, int start)
{
    put_number(start_stack, base);
    put_number(start_jump, start - (loader + (start_jump - part)));
}

static int is_ram(int first, int size)
{
    int top = first + size - 1;
    return first >= -797161 && top <= 797161 || first >= UPPER_RAM && top <= UPPER_RAM + 4782968;
}

static void bare_disk(char *image, int size, int base, int start)
{
    int length = start_jump - start_part;
    int first = base - length;              /* right below the program, where its stack will be */
    int sectors = (length + size + SECTOR - 1) / SECTOR;
    if (sectors > MOST_KERNEL) fail("the program", "the boot sector loads at most 177,147 trytes");
    if (!is_ram(first, length + size)) fail("the program", "there is not enough RAM at and below this address");
    if (first < BOOT_SECTOR + SECTOR && first + sectors * SECTOR > BOOT_SECTOR) fail("the program", "it would lie over the boot sector at -790000");
    give_boot_sector(DATA + 1, sectors, first, "PROGRAM");
    give_sector();
    give_table(DATA + 1, 0);
    jump_from(first, start_part, base, start);
    give(start_part, length);
    give(image, size);
    memset(sector, 0, SECTOR);
    give(sector, sectors * SECTOR - length - size);
    nothing(MOST_KERNEL - sectors + 2);     /* and an empty root directory, and a free sector */
}

static void rom(char *image, int size, int base, int start)
{
    int length = start_jump - copy_part;
    int left = ROM_SIZE - (RESET - ROM_FIRST) - length - size;
    if (left < 0) fail("the program", "a ROM has room for 9,842 trytes");
    if (!is_ram(base, size)) fail("the program", "there is not enough RAM at this address");
    put_number(copy_from, RESET + length);
    put_number(copy_to, base);
    put_number(copy_count, size);
    jump_from(RESET, copy_part, base, start);
    for (int i = RESET - ROM_FIRST; i > 0; i -= SECTOR) give(sector, i < SECTOR ? i : SECTOR);
    give(copy_part, length);
    give(image, size);
    for (; left > 0; left -= SECTOR) give(sector, left < SECTOR ? left : SECTOR);
}

/* --- the command --- */

static char *read_program(const char *path, int *size)
{
    struct dirent info;
    struct exe *e;
    char *file;
    int in;
    int code = dos_stat(path, &info);
    if (code < 0) fail(path, strerror(code));
    *size = info.size;
    if (*size < sizeof(struct exe)) fail(path, "this is no program. ASM and CC make one");
    file = room(*size);
    in = dos_open(path, O_READ);
    if (in < 0) fail(path, strerror(in));
    for (int done = 0; done < *size; ) {
        int now = dos_read(in, file + done, *size - done);
        if (now <= 0) fail(path, now < 0 ? strerror(now) : "it became shorter");
        done += now;
    }
    dos_close(in);
    e = (struct exe *)file;
    if (e->magic[0] != 'T' || e->magic[1] != 'X' || e->version != 1) fail(path, "this is no program. ASM and CC make one");
    if (e->libraries) fail(path, "it needs shared libraries");
    *size -= sizeof(struct exe);
    if (e->image < 1 || e->image > *size || e->bss < 0 || e->bss > 7000000 || e->entry < 0 || e->entry >= e->image
        || e->relocations < 0 || e->relocations > (*size - e->image) / 2) fail(path, "this program is damaged");
    for (int i = 0; i < e->relocations; i++) {
        int at = ((int *)(file + sizeof(struct exe) + e->image))[i];
        if (at < 0 || at > e->image - 2) fail(path, "this program is damaged");
    }
    *size += sizeof(struct exe);
    return file;
}

/* HELLO from C:\T\HELLO.EXE: at most 12 characters, so that .EXE still fits, and only such as drive C allows. */
static void name_of(const char *path, char *name)
{
    const char *s = path;
    int i = 0;
    for (const char *p = path; *p; p++) {
        if (*p == '\\' || *p == '/' || *p == ':') s = p + 1;
    }
    for (; *s && *s != '.' && i < 12; s++) name[i++] = isalnum(*s) ? toupper(*s) : '_';
    name[i] = 0;
}

static int usage(void)
{
    puts("BOOTABLE program.EXE [target] [/B] [/R] [/A address]. BOOTABLE /? explains it.");
    return 1;
}

int main(int argc, char **argv)
{
    const char *path = NULL;
    char name[13];
    char kind = 0;
    int base = USUAL;
    int has_base = 0;
    int size;
    char *file;
    asm(".equ __trusted, 1");
    if (help_wanted(argc, argv, "BOOTABLE")) return 0;
    target[0] = 0;
    for (int i = 1; i < argc; i++) {
        char *s = argv[i];
        if (s[0] == '/' && s[1] && s[2] == 0) {
            int c = toupper(s[1]);
            if ((c == 'B' || c == 'R') && kind == 0) kind = c;
            else if (c == 'A' && i + 1 < argc) {
                char *end;
                base = strtol(argv[++i], &end, 10);
                has_base = 1;
                if (*end || end == argv[i]) return usage();
            }
            else return usage();
        }
        else if (path == NULL) path = s;
        else if (target[0] == 0 && strlen(s) < sizeof(target)) strcpy(target, s);
        else return usage();
    }
    if (path == NULL || has_base && kind == 0) return usage();
    name_of(path, name);
    if (name[0] == 0) return usage();
    if (target[0] == 0) sprintf(target, kind == 'R' ? "%.9s.TRYTES" : "%s.TFS", name);
    if (stricmp(path, target) == 0) fail(target, "the program and the result are the same file");
    file = read_program(path, &size);
    out = dos_open(target, O_CREATE);
    if (out < 0) fail(target, strerror(out));
    if (kind == 0) usual_disk(file, size, name);
    else {
        int length;
        char *image = place(file, base, &length);
        int start = base + ((struct exe *)file)->entry;
        if (kind == 'B') bare_disk(image, length, base, start);
        else rom(image, length, base, start);
    }
    size = dos_close(out);
    out = -1;
    if (size < 0) fail(target, strerror(size));
    printf("%s: a %s that starts %s%s\n", target, kind == 'R' ? "ROM" : "disk", name, kind ? ", and nothing else" : " with the services of the ROM");
    return 0;
}
