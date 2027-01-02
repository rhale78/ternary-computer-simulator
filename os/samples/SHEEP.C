/* SHEEP.C - the flock of SHEEP.TCT. The structs are made there, and the chain of them is kept here. */
#include "SHEEP.H"

#define FENCE 9

static struct sheep *flock;

void add_sheep(struct sheep *s)
{
    s->next = flock;                    /* only C knows it from now on, and it stays: the collector looks here, too */
    flock = s;
}

struct sheep *first_sheep(void) { return flock; }

/* One hour: each sheep walks, and `jumps` is told about those that pass the fence. */
void one_hour(int hour, void (*jumps)(struct sheep *s, int hour))
{
    for (struct sheep *s = flock; s; s = s->next) {
        int before = s->place;
        s->place += s->speed + wind(hour);
        if (before < FENCE && s->place >= FENCE) {
            jumps(s, hour);
        }
    }
}

/* Counts the sheep at each place, and has a mistake: a sheep that has gone far is counted behind the end of the table. */
void count_places(int *table, int size)
{
    for (int i = 0; i < size; i++) {
        table[i] = 0;
    }
    for (struct sheep *s = flock; s; s = s->next) {
        table[s->place / 3]++;
    }
}
