/* CHKDSK - checks the file system on drive C: and explains what it finds.

   The disk is read directly, sector by sector, past the kernel: that way the check also sees mistakes the
   kernel would hide. Nothing is written. The layout is described in docs/spec/04-os.md, "File system". */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>

#define SECTOR 729

#define PORT_PENDING 9
#define PORT_COMMAND 54
#define PORT_SECTOR  55
#define PORT_ADDRESS 56
#define PORT_COUNT   57
#define PORT_STATUS  58
#define DISK_LINE    2                     /* interrupt line of the disk; its trit has the weight 9 */

static int total;                          /* numbers from the parameter block */
static int fat_first;
static int fat_count;
static int root;
static int first_data;

static int *fat;
static char *owned;                        /* 1 for every cluster that belongs to a file */
static int files;
static int folders;
static int used;                           /* clusters in files and folders */
static int problems;

static void problem(const char *format, ...)
{
    va_list args;
    va_start(args, format);
    printf("  ! ");
    vprintf(format, args);
    putchar('\n');
    va_end(args);
    problems++;
}

/* Reads sectors with the disk controller. The kernel uses the same controller, so this waits until it is
   idle and keeps interrupts off until our transfer is over: nobody else can get in between. */
static int read_sectors(int sector, void *to, int count)
{
    int status;
    for (;;) {
        asm("DI");
        if (__in(PORT_STATUS) != 1 && __trit(__in(PORT_PENDING), DISK_LINE) != 1) {
            break;
        }
        asm("EI");
        dos_yield();
    }
    __out(PORT_SECTOR, sector);
    __out(PORT_ADDRESS, (int)to);
    __out(PORT_COUNT, count);
    __out(PORT_COMMAND, 1);
    while ((status = __in(PORT_STATUS)) == 1) {
    }
    __out(PORT_PENDING, 9);                /* take back the interrupt: the kernel did not ask for it */
    asm("EI");
    return status;
}

static int word_at(char *p, int offset)
{
    return *(int *)(p + offset);
}

static int read_parameters(void)
{
    char *boot = malloc(SECTOR);
    int ok;
    if (boot == NULL || read_sectors(0, boot, 1) < 0) {
        printf("The disk cannot be read\n");
        return 0;
    }
    ok = boot[9] == 'T' && boot[10] == 'F' && word_at(boot, 11) == 1;
    total = word_at(boot, 13);
    fat_first = word_at(boot, 15);
    fat_count = word_at(boot, 17);
    root = word_at(boot, 19);
    first_data = word_at(boot, 21);
    if (!ok) {
        printf("Sector 0 holds no TernDOS file system\n");
    } else {
        printf("Checking drive C: %.16s\n", boot + 31);
    }
    free(boot);
    return ok;
}

static int read_fat(void)
{
    fat = malloc(fat_count * SECTOR);
    owned = calloc(total, 1);
    if (fat == NULL || owned == NULL) {
        printf("There is not enough memory for the file allocation table\n");
        return 0;
    }
    for (int i = 0; i < fat_count; i += 9) {
        int count = fat_count - i < 9 ? fat_count - i : 9;
        if (read_sectors(fat_first + i, (char *)fat + i * SECTOR, count) < 0) {
            printf("The file allocation table cannot be read\n");
            return 0;
        }
    }
    for (int i = 0; i < total; i++) {
        if (fat[i] < -3) {                 /* free as well: a deleted file that UNDELETE can bring back */
            fat[i] = 0;
        }
    }
    return 1;
}

/* Follows the chain of a file. Returns its length in clusters. */
static int follow(int cluster, const char *path)
{
    int length = 0;
    while (cluster != -1) {
        if (cluster < root || cluster >= total) {
            problem("%s: its chain leads to cluster %d, which is no data", path, cluster);
            return length;
        }
        if (owned[cluster]) {
            problem("%s: cluster %d belongs to another file, or the chain is a circle", path, cluster);
            return length;
        }
        owned[cluster] = 1;
        length++;
        if (fat[cluster] == 0) {
            problem("%s: cluster %d is in use but marked as free", path, cluster);
            return length;
        }
        cluster = fat[cluster];
    }
    return length;
}

static void check_folder(int first, int length, const char *path);

static void check_entry(struct dirent *e, const char *folder)
{
    char name[17];
    char *path = malloc(PATH_MAX);
    int is_folder = __trit(e->attr, 0) == 1;
    int length;
    if (path == NULL) {
        return;
    }
    entry_name(e, name);
    path_join(path, folder, name);
    length = e->cluster ? follow(e->cluster, path) : 0;
    used += length;
    if (is_folder) {
        folders++;
        if (e->cluster == 0) {
            problem("%s: a directory without a cluster", path);
        } else {
            check_folder(e->cluster, length, path);
        }
    } else {
        int needed = (e->size + SECTOR - 1) / SECTOR;
        files++;
        if (e->size < 0) {
            problem("%s: its size is %d", path, e->size);
        } else if (length != needed) {
            problem("%s: %d trytes need %d clusters, but it has %d", path, e->size, needed, length);
        }
    }
    free(path);
}

/* Looks at length clusters, which are the ones that follow() has just counted. A folder that leads back to one
   of its parents has none of its own, so nothing is read twice and the recursion ends. */
static void check_folder(int first, int length, const char *path)
{
    struct dirent *entries = malloc(SECTOR);
    int cluster = first;
    while (entries && length-- > 0) {
        if (read_sectors(cluster, entries, 1) < 0) {
            problem("%s: sector %d cannot be read", path, cluster);
            break;
        }
        for (int i = 0; i < SECTOR / sizeof(struct dirent); i++) {
            if (entries[i].name[0] == 0) {
                free(entries);
                return;                    /* the first unused entry ends the directory */
            }
            if (entries[i].name[0] > 0) {      /* a deleted one is negative */
                check_entry(&entries[i], path);
            }
        }
        cluster = fat[cluster];
    }
    free(entries);
}

int main(int argc, char **argv)
{
    struct diskinfo known;
    int unused = 0;
    int lost = 0;
    asm(".equ __stack, 13122");            /* folders inside folders are checked by recursion */
    asm(".equ __trusted, 1");              /* it reads the disk through its ports */
    if (help_wanted(argc, argv, "CHKDSK")) {
        return 0;
    }
    dos_sync();
    if (!read_parameters() || !read_fat()) {
        return 2;
    }
    used = follow(root, "C:\\");
    check_folder(root, used, "C:\\");
    for (int i = first_data; i < total; i++) {
        if (fat[i] == 0) {
            unused++;
        } else if (!owned[i]) {
            lost++;
        }
    }
    if (lost) {
        problem("%d clusters are marked as used but belong to no file", lost);
    }
    if (dos_diskinfo('C', &known) >= 0 && known.free != unused) {
        problem("the kernel counts %d free clusters, the disk has %d", known.free, unused);
    }
    printf("\n%10d sectors of %d trytes, %d trytes in all\n", total, SECTOR, total * SECTOR);
    printf("%10d for the system: boot sector, allocation table, kernel\n", root);
    printf("%10d in %d files and %d directories\n", used, files, folders);
    printf("%10d free, %d trytes\n\n", unused, unused * SECTOR);
    if (problems) {
        printf("%d problem%s found. CHKDSK only reports; copy what you need and delete the damaged files.\n",
               problems, problems == 1 ? "" : "s");
        return 1;
    }
    puts("No problems found.");
    return 0;
}
