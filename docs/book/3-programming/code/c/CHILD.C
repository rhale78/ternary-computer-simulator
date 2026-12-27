/* CHILD.C - says hello and ends with the exit code 7 */
#include <stdio.h>

int main(int argc, char **argv)
{
    int i;

    printf("child started with %d argument(s):", argc - 1);
    for (i = 1; i < argc; i++) {
        printf(" [%s]", argv[i]);
    }
    printf("\n");
    return 7;
}
