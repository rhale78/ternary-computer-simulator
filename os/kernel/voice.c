/* The sound chip for programs: a tone that is waited for, and the three voices one by one. */
#include "kernel.h"

/* A program may also play the three voices one by one, without waiting. Then a voice belongs to who has set it last, and
   it falls silent when that program ends, in whatever way. */
static int voice_users[3];

/* voice: -1, 0 or 1. Its registers are chosen by one that all share, and the timer ends the bell of voice 0. */
static int set_voice(int voice, int hz, int wave, int volume)
{
    int f = irq_off();
    __out(PORT_VOICE, voice);
    if (hz) {
        __out(PORT_WAVE, wave);
        __out(PORT_VOLUME, volume);
    }
    __out(PORT_FREQ, hz);
    __out(PORT_VOICE, 0);
    irq_restore(f);
    return 0;
}

void voices_leave(int pid)
{
    for (int i = 0; i < 3; i++) {
        if (voice_users[i] == pid) {
            voice_users[i] = 0;
            set_voice(i - 1, 0, 0, 0);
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
