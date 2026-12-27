/* ADDR1 - names and addresses.   ADDR1 name ... */
#include <stdio.h>
#include <inet.h>

int main(int argc, char **argv)
{
    char ip[4];
    char text[16];
    inet_own(ip);
    printf("I am %s\n", inet_text(ip, text));
    for (int i = 1; i < argc; i++) {
        int error = inet_resolve(argv[i], ip);
        if (error) {
            printf("%s: %s\n", argv[i], inet_error(error));
        } else {
            printf("%s is %s, the bytes %d %d %d %d\n", argv[i], inet_text(ip, text), ip[0], ip[1], ip[2], ip[3]);
        }
    }
    return 0;
}
