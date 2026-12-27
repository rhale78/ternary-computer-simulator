/* LINK - talks to another computer over the serial port.   LINK [TEST [CHIP] | ECHO | CHAT | SEND file | RECEIVE [folder]] */
#include "link.h"

static int overview(void)
{
    struct serialinfo info;
    char name[18];
    int cable;
    dos_serialinfo(&info);
    cable = info.plug;
    printf("In the serial socket: %s\n", cable == CONNECTED ? "a cable to another computer" :
           cable == LOOPBACK ? "a loopback plug" : "nothing");
    if (info.rate > 0) {
        printf("Speed: %d cycles per trit, up to %d trytes per second\n", info.rate, __in(PORT_CLOCK) * 1000 / (FRAME * info.rate));
    }
    if (line_user(name)) {
        printf("In use by %s\n", name);
    }
    printf("Since the start: %d trytes received, %d sent; errors: %d damaged, %d lost\n\n", info.received, info.sent,
           info.damaged, info.lost + info.full);
    printf("LINK TEST              sends %d trytes round and compares them\n"
           "LINK ECHO              sends everything back, for LINK TEST on the other side\n"
           "LINK CHAT              both sides type\n"
           "LINK SEND file         sends a file to LINK RECEIVE\n"
           "LINK RECEIVE [folder]  takes a file from LINK SEND\n", 729);
    return 0;
}

static int run(int argc, char **argv)
{
    char *what = argv[1];
    char *more = argc > 2 ? argv[2] : NULL;
    if (stricmp(what, "TEST") == 0 && (more == NULL || stricmp(more, "CHIP") == 0) && argc <= 3) {
        return link_test(more != NULL);
    }
    if (stricmp(what, "ECHO") == 0 && argc == 2) {
        return link_echo();
    }
    if (stricmp(what, "CHAT") == 0 && argc == 2) {
        return link_chat();
    }
    if (stricmp(what, "SEND") == 0) {
        if (argc == 3) {
            return link_send(more);
        }
        fprintf(stderr, "LINK SEND needs the name of one file\n");
        return 2;
    }
    if (stricmp(what, "RECEIVE") == 0 && argc <= 3) {
        return link_receive(more ? more : ".");
    }
    fprintf(stderr, "LINK does not know that. Try HELP LINK\n");
    return 2;
}

int main(int argc, char **argv)
{
    int before;
    int result;
    if (help_wanted(argc, argv, "LINK")) {
        return 0;
    }
    if (argc < 2) {
        return overview();
    }
    before = dos_breakmode(0);             /* Ctrl+C is a key here: the other side is told before we go */
    result = run(argc, argv);
    dos_breakmode(before);
    return result;
}
