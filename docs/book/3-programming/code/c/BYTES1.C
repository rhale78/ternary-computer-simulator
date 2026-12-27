/* BYTES1.C - numbers as binary computers write them */
#include <stdio.h>
#include <binary.h>

void show(const char *what, const char *bytes, int count)
{
    printf("%-22s", what);
    for (int i = 0; i < count; i++) {
        printf(" %3d", bytes[i]);
    }
    printf("\n");
}

int main(void)
{
    char bytes[8];
    int number;
    float real;

    bin_write(bytes, 1000, 2, 0);
    show("1000, low byte first", bytes, 2);
    bin_write(bytes, 1000, 2, BIN_BIG);
    show("1000, high byte first", bytes, 2);
    bin_write(bytes, -2, 2, BIN_SIGNED);
    show("-2", bytes, 2);
    bin_read(&number, bytes, 2, 0);
    printf("the same bytes read without a sign: %d\n", number);
    printf("does 40000 fit into 2 bytes with a sign? %d\n", bin_write(bytes, 40000, 2, BIN_SIGNED));

    bin_write_real(bytes, 0.1, 4, 0);
    show("0.1 in 4 bytes", bytes, 4);
    bin_read_real(&real, bytes, 4, 0);
    printf("and back: %.7f\n", real);
    return 0;
}
