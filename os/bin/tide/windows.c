/* windows.c - see edit.c. The commands of EDIT keep their work; command.c is asked first and hands on what it does not know. */
#define do_command      edit_command
#define command_enabled edit_enabled
#define command_checked edit_checked
#include "../edit/command.c"
