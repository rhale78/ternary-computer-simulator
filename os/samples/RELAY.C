/* RELAY.C - the functions in C for RELAY.TCT. Tercet reads their first lines and knows how to call them:
   int * is a pointer to int there. There is no main here: the program is RELAY.TCT. */

int sum_in_c(const int *p, int count)
{
    int total = 0;
    while (count-- > 0) {
        total += *p++;                  /* nobody looks whether p still shows into the list */
    }
    return total;
}

void double_all(int *p, int count)
{
    for (int i = 0; i < count; i++) {
        p[i] *= 2;
    }
}
