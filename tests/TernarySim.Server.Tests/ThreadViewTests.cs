using System.Net.Http.Json;
using System.Text.Json;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>What the System view and the debugger get to know about the threads of a program.</summary>
public sealed class ThreadViewTests(SystemFixture fixture) : IClassFixture<SystemFixture>
{
    private const string Source = """
        #include <stdio.h>
        #include <dos.h>
        #include <thread.h>
        mutex_t first, second;
        int work(void *own)
        {
            int number = (int)own;
            mutex_lock(number == 1 ? &first : &second);
            dos_sleep(50);
            mutex_lock(number == 1 ? &second : &first);
            return 0;
        }
        int main(void)
        {
            int a = thread_start(work, (void *)1);
            int b = thread_start(work, (void *)2);
            printf("begun\n");
            thread_join(a);
            thread_join(b);
            return 0;
        }
        """;

    private async Task<TestSocket> Compile(string name, string source)
    {
        TestSocket socket = await fixture.ConnectAtPrompt("'status','screen','os'");
        await Put([]);
        (await fixture.Server.Http.PostAsJsonAsync("/api/compile", new CompileRequest { Name = name, Source = source, Save = true, Optimize = false })).EnsureSuccessStatusCode();
        await SystemFixture.Order(socket, @"{'t':'text','text':'CLS\nH:\\" + name + @"\n'}");
        return socket;
    }

    private static async Task End(TestSocket socket)
    {
        await SystemFixture.Order(socket, "{'t':'run'}");
        await SystemFixture.Order(socket, "{'t':'key','code':67,'char':0,'down':true,'shift':false,'ctrl':true,'alt':false}");
        await socket.NextJson(Block.Os, (JsonElement os) => os.GetProperty("processes").EnumerateArray().All((JsonElement p) => !IsThread(p)), 30_000);
    }

    private async Task Put(BreakpointDto[] list)
    {
        (await fixture.Server.Http.PutAsJsonAsync("/api/breakpoints", list, new JsonSerializerOptions(JsonSerializerDefaults.Web))).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task ShowsThreadsWhatTheyWaitForAndADeadlock()
    {
        using TestSocket socket = await Compile("STUCK", Source);
        JsonElement os = await socket.NextJson(Block.Os, (JsonElement o) => o.GetProperty("deadlocks").GetArrayLength() > 0, 30_000);
        JsonElement[] all = os.GetProperty("processes").EnumerateArray().ToArray();
        JsonElement main = all.Single((JsonElement p) => p.GetProperty("name").GetString() == "STUCK" && !IsThread(p));
        int program = main.GetProperty("pid").GetInt32();
        JsonElement[] threads = all.Where(IsThread).ToArray();
        Assert.Equal(2, threads.Length);
        Assert.All(threads, (JsonElement t) => Assert.Equal(program, t.GetProperty("program").GetInt32()));
        int a = threads[0].GetProperty("pid").GetInt32();
        int b = threads[1].GetProperty("pid").GetInt32();
        Assert.Equal($"the mutex of thread {b}", threads[0].GetProperty("waitingFor").GetString());
        Assert.Equal($"the mutex of thread {a}", threads[1].GetProperty("waitingFor").GetString());
        Assert.Equal($"thread {a} to end", main.GetProperty("waitingFor").GetString());
        Assert.Equal($"[[{a},{b}]]", os.GetProperty("deadlocks").ToString());
        Assert.Equal(program, os.GetProperty("consoles")[0].GetProperty("foreground").GetInt32());
        await End(socket);
    }

    /// <summary>
    /// The main thread has left and waits for the others, one waits for a semaphore, one for a mutex of the main thread that was handed on.
    /// Nobody is left who could wake them. While one of them only sleeps, nothing is said.
    /// </summary>
    [Fact]
    public async Task SaysWhenAllThreadsOfAProgramWaitForEver()
    {
        const string source = """
            #include <dos.h>
            #include <thread.h>
            mutex_t door;
            sem_t places;
            int first(void *nothing) { mutex_lock(&door); return sem_wait(&places); }
            int second(void *nothing) { dos_sleep(10000); return mutex_lock(&door); }   // time to look before, on a busy computer too
            int main(void)
            {
                mutex_lock(&door);
                thread_start(first, 0);
                thread_start(second, 0);
                dos_sleep(20);
                thread_exit(0);
            }
            """;
        using TestSocket socket = await Compile("STILL", source);
        JsonElement os = await socket.NextJson(Block.Os, (JsonElement o) => Waiting(o).Contains("a semaphore"), 30_000);
        Assert.Equal("[]", os.GetProperty("standstills").ToString());
        os = await socket.NextJson(Block.Os, (JsonElement o) => o.GetProperty("standstills").GetArrayLength() > 0, 30_000);
        JsonElement main = os.GetProperty("processes").EnumerateArray().Single((JsonElement p) => p.GetProperty("name").GetString() == "STILL" && !IsThread(p));
        int[] threads = os.GetProperty("processes").EnumerateArray().Where(IsThread).Select((JsonElement p) => p.GetProperty("pid").GetInt32()).ToArray();
        Assert.Equal($"[{main.GetProperty("pid").GetInt32()}]", os.GetProperty("standstills").ToString());
        Assert.Equal(["its other threads to end", "a semaphore", $"the mutex of thread {threads[0]}"], Waiting(os));
        Assert.Equal("[]", os.GetProperty("deadlocks").ToString());
        await End(socket);
    }

    /// <summary>Two mutexes with names and two threads that want them crosswise; a third one stays and is locked by a thread that has ended.</summary>
    [Fact]
    public async Task ShowsMutexesWithNamesAndADeadlockWithThem()
    {
        const string source = """
            #include <dos.h>
            #include <thread.h>
            int h[3];
            int leaves(void *nothing) { return mutex_take(h[2], -1); }
            int work(void *other)
            {
                mutex_take(h[(int)other], -1);
                dos_sleep(200);
                return mutex_take(h[1 - (int)other], -1);
            }
            int main(void)
            {
                h[0] = mutex_open("left", 0);
                h[1] = mutex_open("right", 0);
                h[2] = mutex_open("copy", MUTEX_STAYS);
                thread_join(thread_start(leaves, 0));
                int a = thread_start(work, (void *)0);
                thread_start(work, (void *)1);
                return thread_join(a);
            }
            """;
        using TestSocket socket = await Compile("NAMED", source);
        JsonElement os = await socket.NextJson(Block.Os, (JsonElement o) => o.GetProperty("deadlocks").GetArrayLength() > 0, 30_000);
        int[] t = os.GetProperty("processes").EnumerateArray().Where(IsThread).Select((JsonElement p) => p.GetProperty("pid").GetInt32()).ToArray();
        Assert.Equal($"[[{t[0]},{t[1]}]]", os.GetProperty("deadlocks").ToString());
        Assert.Equal("[]", os.GetProperty("standstills").ToString());
        JsonElement[] threads = os.GetProperty("processes").EnumerateArray().Where(IsThread).ToArray();
        Assert.Equal($"the mutex 'right' of thread {t[1]}", threads[0].GetProperty("waitingFor").GetString());
        Assert.Equal($"the mutex 'left' of thread {t[0]}", threads[1].GetProperty("waitingFor").GetString());
        Assert.Equal(
            ["left " + t[0] + " [" + t[1] + "] 1 False", "right " + t[1] + " [" + t[0] + "] 1 False", "copy -1 [] 1 True"],
            os.GetProperty("mutexes").EnumerateArray().Select((JsonElement m) =>
                $"{m.GetProperty("name").GetString()} {m.GetProperty("owner").GetInt32()} {m.GetProperty("waiters")} {m.GetProperty("opened").GetInt32()} {m.GetProperty("stays").GetBoolean()}"));
        await End(socket);
        os = await socket.NextJson(Block.Os, (JsonElement o) => o.GetProperty("mutexes").GetArrayLength() == 1, 30_000);
        Assert.Equal("copy", os.GetProperty("mutexes")[0].GetProperty("name").GetString());
        Assert.Equal(0, os.GetProperty("mutexes")[0].GetProperty("opened").GetInt32());
    }

    private static string?[] Waiting(JsonElement os)
    {
        return os.GetProperty("processes").EnumerateArray().Where((JsonElement p) => p.GetProperty("name").GetString() == "STILL")
            .Select((JsonElement p) => p.GetProperty("waitingFor").GetString()).ToArray();
    }

    /// <summary>One thread naps for long. The other one goes through the same lines ten times meanwhile.</summary>
    /// <remarks>2026-12-25: both went round 40 times, so the quick one was gone after 0.8 s, on a busy computer before anybody saw two.</remarks>
    [Theory]
    [InlineData(1, "line", 9)]
    [InlineData(2, "line", 9)]
    [InlineData(1, "out", 15)]
    [InlineData(2, "out", 15)]
    public async Task StepsInOneThreadWhileAnotherRunsTheSameCode(int slow, string unit, int line)
    {
        const string source = """
            #include <dos.h>
            #include <thread.h>
            int slow;
            int nap(int number)
            {
                int ticks = number == slow ? 300 : 20;
                dos_sleep(ticks);

                return ticks;
            }
            int work(void *own)
            {
                for (int i = 0; i < ((int)own == slow ? 40 : 600); i++) {
                    int done = 0;
                    done += nap((int)own);
                }
                return 0;
            }
            int main(void)
            {
                slow = SLOW;
                int a = thread_start(work, (void *)1);
                int b = thread_start(work, (void *)2);
                thread_join(a);
                thread_join(b);
                return 0;
            }
            """;
        string name = $"NAP{slow}{unit[0]}".ToUpperInvariant();
        using TestSocket socket = await Compile(name, source.Replace("SLOW", slow.ToString()));
        await socket.NextJson(Block.Os, (JsonElement os) => os.GetProperty("processes").EnumerateArray().Count(IsThread) == 2, 30_000);
        int address = 0;
        for (int i = 0; i < 50 && address == 0; i++)
        {
            await Task.Delay(50);
            JsonElement image = (await fixture.Server.Get("/api/images")).EnumerateArray().Last((JsonElement e) => e.GetProperty("name").GetString() == name);
            address = image.GetProperty("functions").EnumerateArray().Where((JsonElement f) => f.GetProperty("name").GetString() == "nap")
                .Select((JsonElement f) => f.GetProperty("address").GetInt32()).FirstOrDefault();
        }
        await Put([new BreakpointDto { Kind = "code", Address = address, Condition = $"[SP + 2] == {slow}" }]);
        JsonElement status = await socket.NextJson(Block.Status, (JsonElement s) =>
            s.GetProperty("stop").ValueKind == JsonValueKind.Object && s.GetProperty("stop").GetProperty("kind").GetString() == "breakpoint", 30_000);
        Assert.Equal(name, status.GetProperty("program").GetProperty("name").GetString());
        JsonElement stack = await fixture.Server.Get("/api/stack");
        Assert.Equal(["nap", "work"], stack.EnumerateArray().Take(2).Select((JsonElement f) => f.GetProperty("function").GetString()));
        Assert.DoesNotContain(stack.EnumerateArray(), (JsonElement f) => f.GetProperty("function").GetString() == "main");
        await Put([]);
        foreach (string step in unit == "line" ? ["line", "line", "line"] : (string[])["out"])
        {
            long cycles = status.GetProperty("cycles").GetInt64();
            await SystemFixture.Order(socket, "{'t':'step','unit':'" + step + "'}");
            status = await socket.NextJson(Block.Status, (JsonElement s) => !s.GetProperty("running").GetBoolean() && s.GetProperty("cycles").GetInt64() > cycles);
        }
        stack = await fixture.Server.Get("/api/stack");
        await End(socket);
        Assert.Equal(line, status.GetProperty("where").GetProperty("line").GetInt32());
        JsonElement work = stack.EnumerateArray().First((JsonElement f) => f.GetProperty("function").GetString() == "work");
        Assert.Equal(slow, work.GetProperty("arguments")[0].GetInt32());
    }

    private static bool IsThread(JsonElement process)
    {
        return process.GetProperty("program").ValueKind == JsonValueKind.Number;
    }
}
