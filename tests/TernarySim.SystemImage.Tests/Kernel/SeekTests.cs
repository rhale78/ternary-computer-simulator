using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>The kernel knows how much of a file lies in one piece on the disk. Files in pieces, files that grow, and files that are written anew must not confuse it.</summary>
public sealed class SeekTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Random_places_in_files_that_lie_in_pieces(int seed)
    {
        string program = $$"""
            #include <stdio.h>
            #include <stdlib.h>
            #include <string.h>
            #include <dos.h>
            #define FILES 4
            #define ROOM 40000
            static char all[FILES][ROOM], piece[3000];
            static int length[FILES], handle[FILES];
            int main(void)
            {
                char name[] = "C:\\T\\F0";
                srand({{seed}});
                for (int i = 0; i < FILES; i++) { name[6] = '0' + i; handle[i] = dos_open(name, O_CREATE); dos_close(handle[i]); handle[i] = dos_open(name, O_RDWR); }
                for (int step = 0; step < 900; step++) {
                    int i = rand() % FILES, n = 1 + rand() % (rand() % 3 ? 300 : 2900), at = length[i] ? rand() % (length[i] + 1) : 0;
                    if (rand() % 60 == 0) {
                        name[6] = '0' + i;
                        dos_close(handle[i]);
                        handle[i] = dos_open(name, O_CREATE);
                        dos_close(handle[i]);
                        handle[i] = dos_open(name, O_RDWR);
                        length[i] = 0;
                        continue;
                    }
                    if (rand() % 2 && at + n < ROOM) {
                        if (rand() % 3) at = length[i];
                        if (at + n >= ROOM) continue;
                        for (int k = 0; k < n; k++) piece[k] = rand() % 19683 - 9841;
                        if (dos_seek(handle[i], at, SEEK_SET) != at || dos_write(handle[i], piece, n) != n) { printf("write %d", step); return 1; }
                        memcpy(all[i] + at, piece, n);
                        if (at + n > length[i]) length[i] = at + n;
                    } else {
                        int there = n < length[i] - at ? n : length[i] - at;
                        if (dos_seek(handle[i], at, SEEK_SET) != at || dos_read(handle[i], piece, n) != there || memcmp(piece, all[i] + at, there)) { printf("read %d", step); return 1; }
                    }
                }
                printf("right");
                return 0;
            }
            """;
        ShellSystem system = ShellSystem.Boot((@"C:\T\X.EXE", program));
        Assert.Equal("right", system.Run(@"t\x", 2_000_000_000).Trim());
        system.CheckedVolume();
    }
}
