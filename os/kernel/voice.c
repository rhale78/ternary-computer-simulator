/* The sound chip for programs: a tone that is waited for, and the three voices one by one. */
#include "kernel.h"

/* A program may also play the three voices one by one, without waiting. Then a voice belongs to who has set it last, and
   it falls silent when that program ends, in whatever way. */
static int voice_users[3];
static int side_users[3];                  /* who has set the side: it stays for all notes of this program, not for others */
static int sides[3];

/* voice: -1, 0 or 1. Its registers are chosen by one that all share, and the timer ends the bell of voice 0. */
static int set_voice(int voice, int hz, int wave, int volume)
{
    int f = irq_off();
    __out(PORT_VOICE, voice);
    __out(PORT_ENVELOPE, 0);               /* a new note begins with its volume, not in the middle of the old envelope */
    if (hz) {
        __out(PORT_WAVE, wave);
        __out(PORT_VOLUME, volume);
    }
    __out(PORT_FREQ, hz);
    __out(PORT_VOICE, 0);
    irq_restore(f);
    return 0;
}

/* The bell has used the voice in the middle, on both sides */
void side_back(void)
{
    __out(PORT_SIDE, sides[1]);
}

static int set_port(int voice, int port, int value)
{
    int f = irq_off();
    __out(PORT_VOICE, voice);
    __out(port, value);
    __out(PORT_VOICE, 0);
    irq_restore(f);
    return 0;
}

/* voice: 1 to 3. what: 0 the side, 1 the envelope. Whoever has the voice may, or anybody while nobody has it. */
int sys_voice(int voice, int what, int value)
{
    if (voice < 1 || voice > 3 || what < 0 || what > 1 || what == 0 && (value < -1 || value > 1)) return E_INVALID;
    int *user = &voice_users[voice - 1];
    if (*user && *user != this_program->pid) return E_DENIED;
    *user = this_program->pid;
    if (!what) {
        side_users[voice - 1] = this_program->pid;
        sides[voice - 1] = value;
    }
    return set_port(voice - 2, what ? PORT_ENVELOPE : PORT_SIDE, value);
}

void voices_leave(int pid)
{
    for (int i = 0; i < 3; i++) {
        if (voice_users[i] == pid) {
            voice_users[i] = 0;
            set_voice(i - 1, 0, 0, 0);
        }
        if (side_users[i] == pid) {
            side_users[i] = sides[i] = 0;
            set_port(i - 1, PORT_SIDE, 0);
        }
    }
}

/* voice: 1 to 3 sets that one and returns; then `ms` is the wave. 0: a tone on the middle one, and we wait for its end. */
int sys_beep(int hz, int ms, int volume, int voice)
{
    if (voice) {
        int *user = &voice_users[voice - 1];
        if (voice < 1 || voice > 3 || hz < 0 || ms < -1 || ms > 1 || volume < 0 || volume > 13) return E_INVALID;
        if (hz == 0 && *user != this_program->pid) return 0;        /* somebody else plays here now */
        *user = hz ? this_program->pid : 0;
        if (hz && side_users[voice - 1] != this_program->pid) {
            side_users[voice - 1] = sides[voice - 1] = 0;
            set_port(voice - 2, PORT_SIDE, 0);
        }
        return set_voice(voice - 2, hz, ms, volume);
    }
    lock(sound_lock);
    voice_users[1] = 0;
    sound_start(hz);
    int result = sys_sleep(ms);
    sound_stop();
    unlock(sound_lock);
    return result;
}
