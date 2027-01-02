/* SHEEP.H - what SHEEP.C and SHEEP.TCT both know. In Tercet `sheep` is a type: sheep(name: "Dolly", speed: 3) */
#define PASTURE 5

struct sheep {
    const char *name;
    int place;                          /* the fence stands at 9 */
    int speed;
    struct sheep *next;
};

/* A function in SHEEP.TCT. C calls it by its name. */
int wind(int hour);
