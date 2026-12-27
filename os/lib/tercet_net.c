/* tercet_net.c - send(text, station, port). */
#include <tercet.h>
#include <string.h>
#include <dos.h>

int t_send(int text, int station, int port, int line)
{
    static int handle;                     /* a port of our own to send from; it stays open */
    struct t_text *t = (struct t_text *)text;
    struct netmsg message;
    int error;
    if (t->length > NET_DATA) {
        t_kind = T_NETWORK;
        t_failn("a message has at most %d characters, and this one has %d", NET_DATA, t->length, line);
    }
    if (handle == 0) {
        handle = dos_netopen(0);
        if (handle < 0) {
            error = handle;
            handle = 0;
            t_kind = T_NETWORK;
            t_error_code = error;
            t_failc("no port of the network is free", line);
        }
    }
    message.station = station;
    message.port = port;
    message.length = t->length;
    memcpy(message.data, t->at, t->length);
    error = dos_netsend(handle, &message);
    if (error < 0) {
        t_kind = T_NETWORK;
        t_error_code = error;
        t_failc(error == E_FAILED ? "there is no cable in the network plug" : "this station or port does not exist", line);
    }
    return __t_output ? (*__t_output)('n', port, t->at, t->length) : 0;
}
