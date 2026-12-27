/* NSLOOKUP - which address has a name?   NSLOOKUP name ... */
#include <stdio.h>
#include <string.h>
#include <dos.h>
#include <inet.h>

int main(int argc, char **argv)
{
    char ip[4];
    char text[16];
    int bad = 0;
    if (help_wanted(argc, argv, "NSLOOKUP")) {
        return 0;
    }
    if (argc < 2) {
        fprintf(stderr, "NSLOOKUP name, for example NSLOOKUP ANNA or NSLOOKUP example.org\n");
        return 2;
    }
    for (int i = 1; i < argc; i++) {
        int result;
        if (stricmp(argv[i], "LOCALHOST") != 0 && !inet_address(argv[i], ip) && !inet_plugged("")) {
            return 1;
        }
        result = inet_resolve(argv[i], ip);
        if (result < 0) {
            fprintf(stderr, "%s: %s\n", argv[i], inet_error(result));
            bad = 1;
        } else {
            printf("%-30s %s\n", argv[i], inet_text(ip, text));
        }
    }
    return bad;
}
