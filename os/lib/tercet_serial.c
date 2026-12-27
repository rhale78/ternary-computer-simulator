/* tercet_serial.c - send_serial(text), on input(x) from serial, serial.plugged and serial.errors.

   The device COM1 of the kernel has one owner, so sending and listening share one handle. It is opened when it is needed first
   and stays open until the program ends. A thread sleeps until something comes; a line that is complete waits here until it was
   taken, and what comes meanwhile waits in the kernel. */
#include <tercet.h>
#include <string.h>
#include <dos.h>
#include <thread.h>

#define LINE 243

static int handle;                         /* 0: not open; the first ones belong to the standard input and output */
static int runs;
static char line[LINE];
static int length;
static int full;
static sem_t taken;

static void need_port(int at)
{
    int opened;
    if (handle) {
        return;
    }
    opened = dos_open("COM1", O_RDWR);
    if (opened < 0) {
        t_kind = T_SERIAL;
        t_error_code = opened;
        t_failc(opened == E_DENIED ? "the serial port belongs to another program" : "the serial port cannot be opened", at);
    }
    handle = opened;
}

int t_send_serial(int text, int at)
{
    struct t_text *t = (struct t_text *)text;
    struct serialinfo info;
    int error;
    dos_serialinfo(&info);
    if (info.plug < 0) {
        t_kind = T_SERIAL;
        t_error_code = E_FAILED;
        t_failc("there is no cable in the serial port", at);
    }
    need_port(at);
    error = t->length ? dos_write(handle, t->at, t->length) : 0;
    if (error < 0) {
        t_kind = T_SERIAL;
        t_error_code = error;
        t_failc("the serial port takes nothing", at);
    }
    return __t_output ? (*__t_output)('r', 0, t->at, t->length) : 0;
}

int t_serial_plugged(int unused)
{
    struct serialinfo info;
    dos_serialinfo(&info);
    return info.plug < 0 ? -1 : 1;
}

/* Since the start of the computer: damaged, too fast for the chip, or no room in the queue. */
int t_serial_errors(int unused)
{
    struct serialinfo info;
    dos_serialinfo(&info);
    return info.damaged + info.lost + info.full;
}

/* --- on input(x) from serial --- */

static void complete(void)
{
    full = 1;
    __t_tell();
    sem_wait(&taken);
    length = 0;
}

static int reader(void *unused)
{
    static char block[LINE];
    int count;
    while ((count = dos_serialrecv(handle, block, LINE, -1)) > 0) {
        for (int i = 0; i < count; i++) {
            if (block[i] == '\n') {
                complete();
                continue;
            }
            if (length == LINE) {
                complete();                /* longer than any line: the rest is the next one */
            }
            line[length++] = block[i];
        }
    }
    return 0;
}

static int begin(int at)
{
    need_port(at);
    __t_thread(reader, &runs);
    return 0;
}

static int look(void)
{
    if (!full) {
        return 0;
    }
    __t_a_line('r', "serial", line, length && line[length - 1] == '\r' ? length - 1 : length);
    full = 0;
    sem_post(&taken);
    return 1;
}

int t_serial(void)
{
    __t_line_begin = begin;
    __t_line_look = look;
    return 0;
}
