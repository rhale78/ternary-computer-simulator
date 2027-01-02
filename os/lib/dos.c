/* dos.c - every system call as a function: the number goes in A, up to four arguments in B, C, D and E. */
#include <dos.h>

int dos_exit(int code)
{
    return __syscall(SYS_EXIT, code, 0, 0, 0);
}

int dos_spawn(const char *path, char **argv, int flags, int *handles)
{
    return __syscall(SYS_SPAWN, (int)path, (int)argv, flags, (int)handles);
}

int dos_wait(int pid)
{
    return __syscall(SYS_WAIT, pid, 0, 0, 0);
}

int dos_getpid(void)
{
    return __syscall(SYS_GETPID, 0, 0, 0, 0);
}

int dos_kill(int pid)
{
    return __syscall(SYS_KILL, pid, 0, 0, 0);
}

int dos_sleep(int milliseconds)
{
    return __syscall(SYS_SLEEP, milliseconds, 0, 0, 0);
}

int dos_yield(void)
{
    return __syscall(SYS_YIELD, 0, 0, 0, 0);
}

int dos_procinfo(int index, struct procinfo *info)
{
    return __syscall(SYS_PROCINFO, index, (int)info, 0, 0);
}

void *dos_alloc(int size)
{
    return (void *)__syscall(SYS_ALLOC, size, 0, 0, 0);
}

int dos_free(void *block)
{
    return __syscall(SYS_FREE, (int)block, 0, 0, 0);
}

int dos_meminfo(struct meminfo *info)
{
    return __syscall(SYS_MEMINFO, (int)info, sizeof(struct meminfo), 0, 0);
}

int dos_open(const char *path, int mode)
{
    return __syscall(SYS_OPEN, (int)path, mode, 0, 0);
}

int dos_form(int handle)
{
    return __syscall(SYS_FILEFORM, handle, 0, 0, 0);
}

/* A file that drive H knows to be bytes would become a text there if the name of the copy did not say otherwise. */
int dos_opencopy(const char *path, int mode, int from)
{
    return dos_open(path, dos_form(from) == FORM_BYTES ? mode + O_BYNAME : mode);
}

int dos_close(int handle)
{
    return __syscall(SYS_CLOSE, handle, 0, 0, 0);
}

int dos_discard(int handle)
{
    return __syscall(SYS_DISCARD, handle, 0, 0, 0);
}

int dos_read(int handle, void *to, int count)
{
    return __syscall(SYS_READ, handle, (int)to, count, 0);
}

int dos_write(int handle, const void *from, int count)
{
    return __syscall(SYS_WRITE, handle, (int)from, count, 0);
}

int dos_seek(int handle, int offset, int from)
{
    return __syscall(SYS_SEEK, handle, offset, from, 0);
}

int dos_filecopy(int from, int to, int count)
{
    return __syscall(SYS_FILECOPY, from, to, count, 0);
}

int dos_delete(const char *path)
{
    return __syscall(SYS_DELETE, (int)path, 0, 0, 0);
}

int dos_deleted(const char *folder, int from, struct dirent *entry)
{
    return __syscall(SYS_DELETED, (int)folder, from, (int)entry, 0);
}

int dos_undelete(const char *path, int number)
{
    return __syscall(SYS_UNDELETE, (int)path, number, 0, 0);
}

int dos_rename(const char *from, const char *to)
{
    return __syscall(SYS_RENAME, (int)from, (int)to, 0, 0);
}

int dos_replace(const char *from, const char *to)
{
    return __syscall(SYS_REPLACE, (int)from, (int)to, 0, 0);
}

int dos_temporary(const char *path)
{
    return __syscall(SYS_TEMPORARY, (int)path, 0, 0, 0);
}

int dos_mkdir(const char *path)
{
    return __syscall(SYS_MKDIR, (int)path, 0, 0, 0);
}

int dos_rmdir(const char *path)
{
    return __syscall(SYS_RMDIR, (int)path, 0, 0, 0);
}

int dos_chdir(const char *path)
{
    return __syscall(SYS_CHDIR, (int)path, 0, 0, 0);
}

int dos_getcwd(char *path)
{
    return __syscall(SYS_GETCWD, (int)path, 0, 0, 0);
}

int dos_stat(const char *path, struct dirent *entry)
{
    return __syscall(SYS_STAT, (int)path, (int)entry, 0, 0);
}

int dos_readdir(const char *path, int index, struct dirent *entry)
{
    return __syscall(SYS_READDIR, (int)path, index, (int)entry, 0);
}

int dos_setattr(const char *path, int attributes)
{
    return __syscall(SYS_SETATTR, (int)path, attributes, 0, 0);
}

int dos_dup(int handle)
{
    return __syscall(SYS_DUP, handle, 0, 0, 0);
}

int dos_pipe(int *handles)
{
    return __syscall(SYS_PIPE, (int)handles, 0, 0, 0);
}

int dos_diskinfo(int drive, struct diskinfo *info)
{
    return __syscall(SYS_DISKINFO, drive, (int)info, 0, 0);
}

int dos_sync(void)
{
    return __syscall(SYS_SYNC, 0, 0, 0, 0);
}

int dos_coninfo(struct coninfo *info)
{
    return __syscall(SYS_CONINFO, (int)info, 0, 0, 0);
}

int dos_consize(struct coninfo *info)
{
    return __syscall(SYS_CONINFO, (int)info, CON_NO_PAGE, 0, 0);
}

int dos_gotoxy(int col, int row)
{
    return __syscall(SYS_GOTOXY, col, row, 0, 0);
}

int dos_setcolor(int attribute)
{
    return __syscall(SYS_SETCOLOR, attribute, 0, 0, 0);
}

int dos_clear(void)
{
    return __syscall(SYS_CLEAR, 0, 0, 0, 0);
}

int dos_cursor(int shape)
{
    return __syscall(SYS_CURSOR, shape, 0, 0, 0);
}

int dos_readkey(int wait)
{
    return __syscall(SYS_READKEY, wait, 0, 0, 0);
}

int dos_mouse(struct mouse *info)
{
    return __syscall(SYS_MOUSE, (int)info, 0, 0, 0);
}

int dos_held(int code)
{
    return __syscall(SYS_HELD, code, 0, 0, 0);
}

int dos_stir(void)
{
    return __syscall(SYS_STIR, 0, 0, 0, 0);
}

int dos_mousetime(void)
{
    return __syscall(SYS_MOUSETIME, 0, 0, 0, 0);
}

int dos_setmode(int mode)
{
    return __syscall(SYS_SETMODE, mode, 0, 0, 0);
}

int dos_flip(int how)
{
    return __syscall(SYS_FLIP, how, 0, 0, 0);
}

int dos_scroll(int top, int bottom, int lines)
{
    return __syscall(SYS_SCROLL, top, bottom, lines, 0);
}

int dos_winopen(int cols, int rows)
{
    return __syscall(SYS_WINOPEN, cols, rows, 0, 0);
}

int dos_winclose(int window)
{
    return __syscall(SYS_WINCLOSE, window, 0, 0, 0);
}

int dos_winsize(int window, int cols, int rows)
{
    return __syscall(SYS_WINSIZE, window, cols, rows, 0);
}

int dos_winfocus(int window, int col, int row)
{
    return __syscall(SYS_WINFOCUS, window, col, row, 0);
}

int dos_winkeys(const int *keys, int count)
{
    return __syscall(SYS_WINKEYS, (int)keys, count, 0, 0);
}

int dos_wininfo(int window, struct wininfo *info, int patience)
{
    return __syscall(SYS_WININFO, window, (int)info, patience, 0);
}

int dos_winwait(int milliseconds)
{
    return __syscall(SYS_WINWAIT, milliseconds, 0, 0, 0);
}

int dos_winmouse(int window, const struct mouse *info)
{
    return __syscall(SYS_WINMOUSE, window, (int)info, 0, 0);
}

int dos_wintype(int window, int key)
{
    return __syscall(SYS_WINTYPE, window, key, 0, 0);
}

int dos_blockmove(const struct blockmove *move)
{
    return __syscall(SYS_BLOCKMOVE, (int)move, 0, 0, 0);
}

int dos_blockfind(const void *at, int count, int what, int how)
{
    return __syscall(SYS_BLOCKFIND, (int)at, count, what, how);
}

int dos_picture(void)
{
    return __syscall(SYS_PICTURE, 0, 0, 0, 0);
}

int dos_netinfo(struct netinfo *info)
{
    return __syscall(SYS_NETINFO, (int)info, 0, 0, 0);
}

int dos_netname(const char *name)
{
    return __syscall(SYS_NETNAME, (int)name, 0, 0, 0);
}

int dos_netopen(int port)
{
    return __syscall(SYS_NETOPEN, port, 0, 0, 0);
}

int dos_netsend(int handle, const struct netmsg *message)
{
    return __syscall(SYS_NETSEND, handle, (int)message, 0, 0);
}

int dos_netrecv(int handle, struct netmsg *message, int milliseconds)
{
    return __syscall(SYS_NETRECV, handle, (int)message, milliseconds, 0);
}

int dos_inetopen(int protocol, int port, const char *ip, int other)
{
    return __syscall(SYS_INETOPEN, protocol, port, (int)ip, other);
}

int dos_inetsend(int handle, const struct inetmsg *message)
{
    return __syscall(SYS_INETSEND, handle, (int)message, 0, 0);
}

int dos_inetrecv(int handle, struct inetmsg *message, int milliseconds)
{
    return __syscall(SYS_INETRECV, handle, (int)message, milliseconds, 0);
}

int dos_inetstate(int handle, int state)
{
    return __syscall(SYS_INETSTATE, handle, state, 0, 0);
}

int dos_inetinfo(int what, int index, void *to)
{
    return __syscall(SYS_INETINFO, what, index, (int)to, 0);
}

int dos_inetroute(int what, int value)
{
    return __syscall(SYS_INETROUTE, what, value, 0, 0);
}

int dos_serialrecv(int handle, void *to, int count, int milliseconds)
{
    return __syscall(SYS_SERIALRECV, handle, (int)to, count, milliseconds);
}

int dos_serialset(int handle, int rate, int round)
{
    return __syscall(SYS_SERIALSET, handle, rate, round, 0);
}

int dos_serialinfo(struct serialinfo *info)
{
    return __syscall(SYS_SERIALINFO, (int)info, 0, 0, 0);
}

int dos_serialip(int on)
{
    return __syscall(SYS_SERIALIP, on, 0, 0, 0);
}

int dos_gettime(struct datetime *now)
{
    return __syscall(SYS_GETTIME, (int)now, 0, 0, 0);
}

int dos_settime(const struct datetime *now)
{
    return __syscall(SYS_SETTIME, (int)now, 0, 0, 0);
}

int dos_wait_until(const struct datetime *when)
{
    return __syscall(SYS_WAITUNTIL, (int)when, 0, 0, 0);
}

int dos_millis(void)
{
    return __syscall(SYS_MILLIS, 0, 0, 0, 0);
}

int dos_beep(int hertz, int milliseconds)
{
    return __syscall(SYS_BEEP, hertz, milliseconds, 0, 0);
}

int dos_voice(int voice, int hertz, int wave, int volume)
{
    return voice < -1 || voice > 1 ? E_INVALID : __syscall(SYS_BEEP, hertz, wave, volume, voice + 2);
}

int dos_side(int voice, int side)
{
    return __syscall(SYS_VOICE, voice + 2, 0, side, 0);
}

int dos_envelope(int voice, int steps, int speed)
{
    if (steps < -21523360 || steps > 21523360 || speed < -4 || speed > 4) {
        return E_INVALID;
    }
    return __syscall(SYS_VOICE, voice + 2, 1, steps + 43046721 * speed, 0);
}

/* A note on the middle voice, and the wait for its end. The sixteen steps of the envelope share its time. */
int dos_note(int hertz, int milliseconds, int side, int steps)
{
    int speed = -4;
    int result;
    if (side < -1 || side > 1 || steps < -21523360 || steps > 21523360) {
        return E_INVALID;
    }
    if (hertz == 0) {
        return dos_sleep(milliseconds);
    }
    for (int whole = 7; speed < 4 && whole * 2 < milliseconds; whole *= 3) {        /* 7 ms for all steps with speed -4 */
        speed++;
    }
    result = dos_voice(0, hertz, -1, steps ? 13 : 6);        /* 6 is as loud as dos_beep() */
    if (result < 0) {
        return result;
    }
    dos_side(0, side);
    dos_envelope(0, steps, speed);
    result = dos_sleep(milliseconds);
    dos_voice(0, 0, 0, 0);
    return result;
}

int dos_version(int *version)
{
    return __syscall(SYS_VERSION, (int)version, 0, 0, 0);
}

int dos_random(void)
{
    return __syscall(SYS_RANDOM, 0, 0, 0, 0);
}

int dos_reboot(int kind)
{
    return __syscall(SYS_REBOOT, kind, 0, 0, 0);
}

int dos_breakmode(int on)
{
    return __syscall(SYS_BREAKMODE, on, 0, 0, 0);
}

int isatty(int handle)
{
    return dos_seek(handle, 0, SEEK_CUR) == E_DENIED;       /* only a console answers like this */
}
