/* main.c - the start of the kernel, the system process, and the idle loop. */
#include "kernel.h"

static int last_sync;

static void post(int code, char *text)
{
    __out(PORT_POST, code);
    klog(text);
}

static void banner(void)
{
    struct meminfo m;
    struct diskinfo d;
    struct console *c = &consoles[0];
    mem_info(&m);
    tfs_info(&d);
    con_puts(c, "\e[96mTernDOS 1.0\e[0m  for the TERN-1\n");
    con_number(c, m.free);
    con_puts(c, " trytes of memory free, ");
    con_number(c, d.free);
    con_puts(c, " of ");
    con_number(c, d.total);
    con_puts(c, " disk sectors free\n\n");
}

static int start_shell(int n, char *argument)
{
    char *argv[3];
    argv[0] = "C:\\COMMAND.EXE";
    argv[1] = argument;
    argv[2] = NULL;
    con_reset(&consoles[n]);
    return spawn(argv[0], argv, SPAWN_FOREGROUND, NULL, n);
}

/* A console whose shell has ended gets a new one. /P tells the very first shell to run AUTOEXEC.BAT. */
static void look_after_shell(int n)
{
    struct console *c = &consoles[n];
    char *argument = NULL;
    if (c->shell > 0) {
        struct proc *p = proc_find(c->shell);
        if (p && p->state != PROC_ENDED) return;
        if (p) proc_wait(c->shell);
        con_puts(c, "\n");
    }
    else if (c->shell == 0 && n == 0) argument = "/P";
    else if (c->shell < 0) {                    /* it could not be started; a key means: try again */
        if (kbd_read(c, 0) == 0) return;
    }
    c->shell = start_shell(n, argument);
    if (c->shell < 0) {
        con_puts(c, "C:\\COMMAND.EXE could not be started, error ");
        con_number(c, c->shell);
        con_puts(c, ". Press a key to try again.\n");
    }
}

/* Changed sectors go to the disk half a second after the last change, or after five seconds of writing. */
static void look_after_disk(void)
{
    if (!tfs_dirty()) last_sync = ticks;
    else if (ticks - disk_last_write > HZ / 2 || ticks - last_sync > 5 * HZ) {
        tfs_sync();
        last_sync = ticks;
    }
}

/* Process 1. It may sleep, which the idle process may not, so everything that needs the disk is here. */
static void system_process(void)
{
    post(33, "mounting C:\n");
    int result = tfs_mount();
    if (result < 0) panic("Drive C: cannot be used, error", result);
    banner();
    post(34, "starting shells\n");
    for (;;) {
        for (int n = 0; n < NCON; n++) look_after_shell(n);
        __out(PORT_POST, 0);
        look_after_disk();
        if (__in(PORT_STATION)) inet_begin();
        sleep_ticks(HZ / 4);
    }
}

void kmain(void)
{
    mem_init();
    sched_init();
    con_init();
    kbd_init();
    post(31, "TernDOS kernel\n");
    disk_init();
    net_init();
    irq_init();
    post(32, "interrupts on\n");
    struct proc *p = proc_new("SYSTEM", 0);
    p->parent = 0;
    proc_start_kernel(p, system_process);

    /* From here on this is the idle process: it runs when nobody else wants to, and sleeps in HLT. */
    for (;;) {
        irq_off();
        if (need_resched) schedule();
        else cpu_idle();
    }
}
