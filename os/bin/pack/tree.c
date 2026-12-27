/* tree.c - the ternary Huffman code. The three rarest symbols are joined under one fork, which counts as a symbol from
   then on, until one fork is left. A symbol that is seen a third as often gets a code that is one trit longer. */
#include "pack.h"
#include <stdlib.h>
#include <string.h>

const int powers[10] = { 1, 3, 9, 27, 81, 243, 729, 2187, 6561, 19683 };

#define MOST_NODES (MOST_SYMBOLS + 1 + MOST_SYMBOLS / 2)

static int  order[MOST_SYMBOLS + 1];       /* count * 729 + symbol, the rarest first */
static int  weight[MOST_NODES];            /* leaves first, then forks, both in rising order */
static int  parent[MOST_NODES];
static char depth[MOST_NODES];

static int rising(const void *a, const void *b)
{
    return *(int *)a <=> *(int *)b;
}

/* Joins until one node is left. Returns the depth of the deepest leaf. */
static int join(int leaves)
{
    int next_leaf = 0;
    int next_fork = leaves;
    int nodes = leaves;
    int deepest = 0;
    while (nodes - next_fork + leaves - next_leaf > 1) {
        int sum = 0;
        for (int i = 0; i < 3; i++) {
            int one = next_leaf < leaves && (next_fork >= nodes || weight[next_leaf] <= weight[next_fork])
                          ? next_leaf++ : next_fork++;
            sum += weight[one];
            parent[one] = nodes;
        }
        weight[nodes++] = sum;
    }
    depth[nodes - 1] = 0;
    for (int i = nodes - 2; i >= 0; i--) {
        depth[i] = depth[parent[i]] + 1;
        if (i < leaves && depth[i] > deepest) {
            deepest = depth[i];
        }
    }
    return deepest;
}

int tree_lengths(const int *counts, int symbols, char *lengths)
{
    int used = 0;
    int extra;
    memset(lengths, 0, symbols);
    for (int i = 0; i < symbols; i++) {
        if (counts[i]) {
            order[used++] = counts[i] * 729 + i;
        }
    }
    if (used == 0) {
        return 0;
    }
    if (used == 1) {
        lengths[order[0] % 729] = 1;
        return 0;
    }
    qsort(order, used, sizeof(int), rising);
    extra = used % 2 == 0;                 /* each fork takes two nodes away, so an even number needs a leaf for nothing */
    weight[0] = 0;
    for (int i = 0; i < used; i++) {
        weight[i + extra] = order[i] / 729;
    }
    while (join(used + extra) > DEEPEST) {
        for (int i = extra; i < used + extra; i++) {
            weight[i] = weight[i] / 3 + 1;  /* flatter counts make a flatter tree */
        }
    }
    for (int i = 0; i < used; i++) {
        lengths[order[i] % 729] = depth[i + extra];
    }
    return 0;
}

/* Only the lengths are stored: the codes follow from them. Short ones first, and among equals the smaller symbol first. */
void tree_codes(const char *lengths, int symbols, int *codes)
{
    int code = 0;
    for (int length = 1; length <= DEEPEST; length++) {
        code *= 3;
        for (int i = 0; i < symbols; i++) {
            if (lengths[i] == length) {
                codes[i] = code++;
            }
        }
    }
}
