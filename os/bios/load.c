/* load.c - reads the disk as far as the ROM needs it: the programs in C:\BOOT, and the settings in sector 0.
   How a disk is laid out stands in docs/os/file-system.md, how an .EXE looks in docs/toolchain/file-formats.md. */
#include "rom.h"

struct entry { char name[16]; char attributes; int first; int size; int date; int time; int nothing; };

struct exe {
    char magic[2];
    int version, entry, image, bss, stack, relocations, text, trusted;
    char reserved[9];
};

int disk(int order, int sector, int address, int count)
{
    int status;
    if (sector < 0 || count < 1 || count > __in(PORT_DISKSIZE) - sector || __in(PORT_DISKSTATUS) == -2) return -1;
    __out(PORT_DISKSECTOR, sector);
    __out(PORT_DISKADDR, address);
    __out(PORT_DISKCOUNT, count);
    __out(PORT_DISKCMD, order);
    do status = __in(PORT_DISKSTATUS); while (status > 0);
    if (order == READ) rom_flush();             /* the caches have not seen what the controller wrote */
    return status < 0 ? -1 : 0;
}

/* The cluster behind this one, or a negative number at the end and after a mistake. */
static int next_cluster(int cluster)
{
    int sector = 1 + 2 * cluster / SECTOR;
    if (cluster < 1 || cluster >= __in(PORT_DISKSIZE)) return -1;
    if (VARS->fat_sector != sector) {       /* two sectors, because a word can lie across the border */
        VARS->fat_sector = 0;
        if (disk(READ, sector, (int)FAT_PART, 2) < 0) return -1;
        VARS->fat_sector = sector;
    }
    return *(int *)(FAT_PART + 2 * cluster % SECTOR);
}

/* Goes through a directory. what 0: looks for the directory `name` -> its first cluster, or 0. 1: notes its programs. */
static int look_through(int cluster, int what, char *name)
{
    char found[NAME];
    for (int steps = 0; cluster > 0 && steps < 100; steps++) {
        if (disk(READ, cluster, (int)DIR_PART, 1) < 0) return 0;
        for (struct entry *e = (struct entry *)DIR_PART; e < (struct entry *)(DIR_PART + SECTOR); e++) {
            int length;
            if (e->name[0] == 0) return 0;
            if (e->name[0] < 0) continue;
            length = copy_name(found, e->name, NAME);
            if (what == 0) {
                if (__trit(e->attributes, 0) == 1 && same(found, name)) return e->first;
                continue;
            }
            if (__trit(e->attributes, 0) == 1 || length < 5 || !same(found + length - 4, ".EXE") || VARS->count == MOST) continue;
            found[length - 4] = 0;
            copy_name(VARS->programs[VARS->count].name, found, NAME);
            VARS->programs[VARS->count].cluster = e->first;
            VARS->programs[VARS->count++].size = e->size;
        }
        cluster = next_cluster(cluster);
    }
    return 0;
}

int find_programs(void)
{
    int folder;
    VARS->count = 0;
    VARS->fat_sector = 0;
    if (disk(READ, 0, (int)BOOT_PART, 1) < 0 || BOOT_PART[9] != 'T' || BOOT_PART[10] != 'F') return 0;
    folder = look_through(*(int *)(BOOT_PART + 19), 0, "BOOT");
    if (folder > 0) look_through(folder, 1, NULL);
    return VARS->count;
}

/* The file goes into memory as it is, with its header in front of PROGRAMS. So the image is at its place at once, and the list of
   addresses to change lies behind it, where the variables will be. */
static char *read_program(int which)
{
    int at = PROGRAMS - sizeof(struct exe);
    int left = VARS->programs[which].size;
    int cluster = VARS->programs[which].cluster;
    if (left > RAM_TOP - at - SECTOR) return "it is too large";
    for (; left > 0; left -= SECTOR, at += SECTOR) {
        if (disk(READ, cluster, at, 1) < 0) return "the disk cannot be read";
        cluster = next_cluster(cluster);
    }
    return NULL;
}

int load_program(int which)
{
    struct exe *e = (struct exe *)(PROGRAMS - sizeof(struct exe));
    char *wrong = read_program(which);
    int *list;
    int top;
    int room;
    int entry;
    if (wrong) return (int)wrong;
    if (VARS->programs[which].size < sizeof(struct exe) || e->magic[0] != 'T' || e->magic[1] != 'X' || e->version != 1 || e->image < 1
        || e->image > VARS->programs[which].size - sizeof(struct exe) || e->entry < 0 || e->entry >= e->image || e->relocations < 0 || e->bss < 0 || e->stack < 0) return (int)"it is no program";
    room = RAM_TOP - PROGRAMS - 1000;       /* one after the other, or a sum could begin again at the other end */
    if (e->image > room || e->bss > room - e->image || e->stack > room - e->image - e->bss
        || e->relocations > (VARS->programs[which].size - sizeof(struct exe) - e->image) / 2) return (int)"there is not enough memory for it";
    list = (int *)(PROGRAMS + e->image);
    for (int i = 0; i < e->relocations; i++) {
        if (list[i] < 0 || list[i] > e->image - 2) return (int)"it is no program";
        *(int *)(PROGRAMS + list[i]) += PROGRAMS;
    }
    for (char *p = (char *)list; p < (char *)list + e->bss; p++) *p = 0;
    top = PROGRAMS + e->image + e->bss + e->stack;
    /* Above the stack: argv, and the name that argv[0] shows to. Behind that is free memory. */
    copy_name(VARS->running, VARS->programs[which].name, NAME);
    copy_name((char *)(top + 4), VARS->running, NAME);
    ((int *)top)[0] = top + 4;
    ((int *)top)[1] = 0;
    VARS->heap = VARS->first_free = top + 4 + NAME;
    VARS->line_left = 0;
    entry = PROGRAMS + e->entry;
    VARS->key_count = 0;
    cursor(0);
    rom_flush();
    clear(PLAIN);
    return rom_start(entry, top, 1, top);
}

/* --- settings --- */

int read_settings(void)
{
    struct settings *s = (struct settings *)(BOOT_PART + SETTINGS_AT);
    struct settings *mine = &VARS->settings;
    mine->start = mine->memory = mine->sound = mine->name[0] = 0;
    mine->magic[0] = 'S';
    mine->magic[1] = 'E';
    if (disk(READ, 0, (int)BOOT_PART, 1) < 0 || BOOT_PART[9] != 'T' || BOOT_PART[10] != 'F') return -1;
    if (s->magic[0] != 'S' || s->magic[1] != 'E') return 0;
    if (s->start >= 0 && s->start <= START_PROGRAM) mine->start = s->start;
    mine->memory = s->memory == 1;
    mine->sound = s->sound == 1;
    s->name[NAME - 1] = 0;
    copy_name(mine->name, s->name, NAME);
    return 0;
}

/* Only on a disk of TernDOS, and where settings or nothing stand: other boot code may be longer. */
int write_settings(void)
{
    char *s = BOOT_PART + SETTINGS_AT;
    if (disk(READ, 0, (int)BOOT_PART, 1) < 0 || BOOT_PART[9] != 'T' || BOOT_PART[10] != 'F') return -1;
    if (s[0] != 'S' || s[1] != 'E') {
        for (int i = 0; i < sizeof(struct settings); i++) {
            if (s[i]) return -1;
        }
    }
    *(struct settings *)s = VARS->settings;
    return disk(WRITE, 0, (int)BOOT_PART, 1);
}
