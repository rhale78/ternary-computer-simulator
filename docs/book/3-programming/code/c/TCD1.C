/* TCD1.C - decimal digits that can be read off in base 27 */
#include <stdio.h>
#include <tcd.h>

int main(void)
{
    int price = tcd(1999);
    int total = tcd_add(price, tcd(501));

    printf("tcd(1999) = %z in base 27\n", price);
    printf("1999 + 501 = %d, written %z in base 27\n", tcd_int(total), total);
    printf("1999 - 2500 = %d\n", tcd_int(tcd_add(price, -tcd(2500))));
    return 0;
}
