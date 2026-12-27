/* tercet_output.c - on output(t) to ...: what this program has written itself. Nobody can see what other programs write. */
#include <tercet.h>
#include <string.h>

static int same_name(int a, int b)
{
    struct t_text *s = (struct t_text *)a;
    struct t_text *t = (struct t_text *)b;
    return s->length == t->length && strnicmp(s->at, t->at, s->length) == 0;
}

static int wrote(int device, int argument, const char *from, int length)
{
    int text = 0;
    for (int *s = __t_sites; *s; s++) {
        struct t_site *site = (struct t_site *)*s;
        if (site->kind != T_OUTPUT || t_depth && ((struct t_watch *)t_now)->site == site) {
            continue;                      /* what a reaction writes does not set it off again */
        }
        for (int w = -site->first; w; w = -((struct t_watch *)w)->next) {
            int *arguments = (int *)((struct t_watch *)w)->last;
            int fits = 0;
            for (int i = 0; site->data[i]; i++) {
                fits |= site->data[i] == 'a' || site->data[i] == device && (device == 's' || device == 'r' || (device == 'f'
                        ? same_name(arguments[i], argument) : arguments[i] == argument));
            }
            if (fits) {
                struct t_event *e;
                text = text ? text : t_text(from, length);
                e = __t_event_new((int)site);
                e->value = text;
                e->watch = w;
                __t_event_put(e);
            }
        }
    }
    return 0;
}

int t_outputs(void)
{
    __t_output = wrote;
    return 0;
}
