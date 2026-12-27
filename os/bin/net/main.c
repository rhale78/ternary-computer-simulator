/* NET - other computers on the network.   NET [NAME [name] | SHARE folder [/W] | DIR place | COPY from to | CHAT] */
#include "netcmd.h"

#define LISTENING 1000                     /* milliseconds for the others to answer */

static int overview(void)
{
    static struct netstation found[NET_STATIONS + 1];
    struct netinfo info;
    int count;
    dos_netinfo(&info);
    if (info.station == 0) {
        printf("In the network socket: nothing. Choose the network in the settings of the web page.\n");
    } else {
        printf("In the network socket: a cable. This is station %d%s%s\n", info.station, *info.name ? ", " : ", without a name", info.name);
    }
    printf("Frames: %d sent, %d received, %d damaged, %d lost\n", info.sent, info.received, info.damaged, info.lost);
    if (info.station == 0) {
        return 0;
    }
    count = net_look(found, LISTENING);
    if (count < 0) {
        fprintf(stderr, "NET: %s\n", strerror(count));
        return 1;
    }
    printf(count ? "\nStation  Name\n" : "\nNobody else is there.\n");
    for (int i = 0; i < count; i++) {
        printf("%7d  %s\n", found[i].station, *found[i].name ? found[i].name : "-");
    }
    return 0;
}

static int name(int argc, char **argv)
{
    struct netinfo info;
    if (argc > 1) {
        fprintf(stderr, "A name is one word\n");
        return 2;
    }
    if (argc == 1) {
        /* 2:A.TXT and C:A.TXT have to stay what they are */
        if (strlen(argv[0]) < 2 || isdigit(*argv[0]) || strpbrk(argv[0], ":\\/*?") || dos_netname(argv[0]) < 0) {
            fprintf(stderr, "A name has 2 to 16 characters, does not begin with a digit and has none of : \\ / * ?\n");
            return 2;
        }
        return 0;
    }
    dos_netinfo(&info);
    printf(*info.name ? "This computer is called %s\n" : "This computer has no name. NET NAME ANNA gives it one\n", info.name);
    return 0;
}

int main(int argc, char **argv)
{
    char *what = argv[1];
    if (help_wanted(argc, argv, "NET")) {
        return 0;
    }
    if (argc < 2) {
        return overview();
    }
    argc -= 2;
    argv += 2;
    if (stricmp(what, "NAME") == 0) {
        return name(argc, argv);
    }
    if (stricmp(what, "SHARE") == 0) {
        return net_share(argc, argv);
    }
    if (stricmp(what, "DIR") == 0) {
        return net_dir(argc, argv);
    }
    if (stricmp(what, "COPY") == 0) {
        return net_copy(argc, argv);
    }
    if (stricmp(what, "CHAT") == 0 && argc == 0) {
        return net_chat();
    }
    fprintf(stderr, "NET does not know that. Try HELP NET\n");
    return 2;
}
