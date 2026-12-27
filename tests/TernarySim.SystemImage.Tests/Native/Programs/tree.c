#include <stdio.h>
#include <stdlib.h>
#include <string.h>
struct node {
    struct node *left, *right;
    char word[12];
    int count;
};

struct node *add(struct node *n, const char *word)
{
    int order;
    if (n == NULL) {
        n = malloc(sizeof(struct node));
        n->left = n->right = NULL;
        strcpy(n->word, word);
        n->count = 1;
        return n;
    }
    order = strcmp(word, n->word);
    if (order == 0) {
        n->count++;
    } else if (order < 0) {
        n->left = add(n->left, word);
    } else {
        n->right = add(n->right, word);
    }
    return n;
}

void show(struct node *n, int depth)
{
    if (n) {
        show(n->left, depth + 1);
        printf("%*s%s %d\n", depth * 2, "", n->word, n->count);
        show(n->right, depth + 1);
    }
}

int main(void)
{
    char text[] = "the cat and the dog and the bird saw a cat";
    struct node *root = NULL;
    char *p = text;
    while (*p) {
        char word[12];
        int i = 0;
        while (*p && *p != ' ') {
            word[i++] = *p++;
        }
        word[i] = '\0';
        root = add(root, word);
        if (*p) p++;
    }
    show(root, 0);
    return 0;
}
