/* host.c - drive H:, a folder on the real computer. A request block in memory describes what is wanted;
 * writing to a port runs it at once. */
#include "kernel.h"

static struct { int op; int handle; int p1; int n; int p2; int result; } request;

int host_call(int op, int handle, void *p1, int n, void *p2)
{
    lock(host_lock);
    request.op = op;
    request.handle = handle;
    request.p1 = (int)p1;
    request.n = n;
    request.p2 = (int)p2;
    request.result = E_FAILED;
    __out(PORT_HOSTREQ, (int)&request);
    __out(PORT_HOSTGO, 1);
    int result = request.result;
    unlock(host_lock);
    flush_caches();                     /* the device wrote to memory behind the back of the cache */
    return result;
}

/* "H:\DIR\FILE" becomes "DIR/FILE", which every host understands. */
static void host_name(char *out, char *path)
{
    path += 3;
    while (*path) {
        *out++ = *path == '\\' ? '/' : *path;
        path++;
    }
    *out = 0;
}

int host_path_call(int op, char *path, int n, void *p2)
{
    char name[PATHMAX];
    host_name(name, path);
    return host_call(op, 0, name, n, p2);
}

int host_rename(int op, char *from, char *to)
{
    char a[PATHMAX];
    char b[PATHMAX];
    host_name(a, from);
    host_name(b, to);
    return host_call(op, 0, a, 0, b);
}

static int ends_with(char *s, char *end)
{
    int n = slen(s);
    int m = slen(end);
    return n > m && same_name(s + n - m, end);
}

static int is_binary(char *path)
{
    return ends_with(path, ".BIN") || ends_with(path, ".DAT") || ends_with(path, ".BMP")
        || ends_with(path, ".PNG") || ends_with(path, ".WAV");
}

/* The bridge knows read, create and read-write. For appending, file.c goes to the end. Without a form it looks at the name
   and the content itself; the names above are for bridges from before 2026-12-25, which did not. */
int host_open(char *path, int mode, int form)
{
    int kind = form ? form : is_binary(path) ? O_BYNAME : 0;
    if (mode != O_APPEND) return host_path_call(HOST_OPEN, path, mode + kind, NULL);
    int h = host_path_call(HOST_OPEN, path, O_RDWR + kind, NULL);
    return h == E_NOTFOUND ? host_path_call(HOST_OPEN, path, O_CREATE + kind, NULL) : h;
}
