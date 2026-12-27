/* PARENT.C - starts CHILD and waits for it */
#include <stdio.h>
#include <stdlib.h>
#include <dos.h>

int main(void)
{
    int code;

    code = spawnl(P_WAIT, "H:\\CHILD.EXE", "CHILD", "one", "two words", NULL);
    printf("CHILD ended with exit code %d\n", code);
    printf("PATH starts with: %.12s\n", getenv("PATH"));
    return 0;
}
