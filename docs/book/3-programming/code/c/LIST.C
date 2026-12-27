/* LIST.C - a struct, pointers, and memory from malloc */
#include <stdio.h>
#include <stdlib.h>

struct node {
    int value;
    struct node *next;
};

struct node *push(struct node *head, int value)
{
    struct node *n = malloc(sizeof(struct node));

    n->value = value;
    n->next = head;
    return n;
}

int main(void)
{
    struct node *head = NULL;
    struct node *p;
    int i;

    for (i = 1; i <= 5; i++) {
        head = push(head, i * i);
    }
    for (p = head; p != NULL; p = p->next) {
        printf("%d ", p->value);
    }
    printf("\nsizeof(struct node) = %d trytes\n", (int)sizeof(struct node));
    while (head != NULL) {
        p = head->next;
        free(head);
        head = p;
    }
    return 0;
}
