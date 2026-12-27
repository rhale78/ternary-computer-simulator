# 13. Testing

**Level:** Research.
**You need:** [Chapter 11](11-the-simulator.md) (the three engines), [chapter 9](09-compiler.md) (the compiler) and [chapter 7](07-file-system.md) (the file system). You should have written a unit test before.

A system of this size is trusted for one reason: there are tests, and some of them are of a kind that finds bugs nobody thought to look for. This chapter lists the kinds of test used in the TERN-1 repository, what each can and cannot find, and what I ran myself when writing this book.

## 1. The simple story

You have built a bridge. Three ways to know it holds:

1. Drive one truck over it and see (**a unit test**: one case, one answer).
2. Drive ten thousand random trucks over it, and compare with a **second bridge** built by someone else; if the two bridges disagree on any truck, one of them is wrong (**differential testing**).
3. Cut the power at **every** instant, one after the other, and look at the bridge each time (**exhaustive fault injection**).

The first is cheap and shows the idea. The second finds what you did not think of. The third finds what nobody could think of.

## 2. How many there are, and what one run said

All tests of the .NET side ran on 2026-12-27, on the finished machine, before this edition of the book was closed:

| Project | Passed | What it tests |
|---|---|---|
| SystemImage | 3,406 | boots TernDOS and types at it: the slowest project |
| Server | 1,060 | web server, sessions, sharing |
| Toolchain | 638 | assembler, linker, compiler |
| Machine | 555 | processor, memory, devices |
| Hardware | 519 | circuits of the board; 27 of them are long runs |
| Circuits | 369 | simulator of gates and transistors |
| Storage | 311 | file system and disk images |
| Core | 164 | ternary arithmetic |
| Isa | 83 | instruction encoding |

Together that is 7,105, and none failed. The web side had 1,255 passed and 3 skipped.

**Now the honest part.** Of the 37 browser tests, 5 failed in the first run, on a computer that was busy with other work. The three files with these five then passed alone, 23 of 23. Tests that measure *time* do this: `GrowthTests` in the Toolchain project, which asks how fast the compiler's time grows, once failed and passed straight after in the same way. A test that sometimes fails is not proof of a bug, and it is not proof of health either. Run it alone and look.

**Do not treat any figure in this chapter as a fixed number.** Every new feature brings new tests.

## 3. The kinds of test, from the cheapest

| Kind | Example in the repository | What it finds |
|---|---|---|
| **Unit** | `Core`: the ternary arithmetic; `Isa`: encoding and decoding of every instruction | a wrong carry, a wrong bit pattern |
| **Golden** (known answer) | an assembler test that assembles a line and compares the trytes | a change in the output that nobody meant |
| **Shape** | `CodeShapeTests` (20): the optimiser must produce a `DJNZ` here and a `[X]+` there | an optimisation that silently stopped working; the program still gives the right answer, only slower |
| **Differential** | `FuzzTests`, `MemoryFuzzTests`, `LockstepTests`, `BoardLockstepTests` | disagreement between two implementations of one thing |
| **Fault injection** | `PowerCutTests`, `BrokenDiskTests` | damage that only a failure at the wrong moment causes |
| **Hostile** | `HostileTests`, `ProtectionTests` | a program that tries to break the system |
| **Whole system** | every `SystemImage` test boots TernDOS in a `HeadlessSession` and types at it | something wrong in the way the parts meet |
| **Browser** | Vitest (1,255 passed) and Playwright against a stand-in server | the web client |
| **Speed** | `SpeedTests`, trait `Kind=Performance` | a change that makes the machine slower |

Two of them need a longer look.

## 4. Differential testing, in detail

You met it in [chapter 11](11-the-simulator.md#8-how-they-are-kept-equal) for the engines. The compiler has the same idea ([chapter 9](09-compiler.md#8-how-a-compiler-is-tested)); here is how, from `docs/toolchain/compiler-inside.md`.

**`FuzzTests`** generates a random C program, **and in the same step a model of what it must print**, written in C#. The program is compiled with the optimiser **off** and **on**, and each is run on `MiniCpu`, a small interpreter of the instruction set that is **independent** of the machine model. The three outputs (model, plain, optimised) must be equal. By default it uses seeds 1 to 300; `TERNARYSIM_FUZZ="first,count"` picks others. There is a limit of 3 million instructions and 10 seconds for each run. One seed, 16453, is kept as a **regression seed**: a bug that was found, fixed, and is now checked on every run.

**`MemoryFuzzTests`** does the same for programs with pointers, structs and arrays. It has no model. The rule is weaker but still strong: **the optimised program must print what the plain one prints.** If the optimiser reorders a store past a load of the same place, the output changes, and the test fails.

The thing to notice is **what is trusted**. If the two sides are wrong in the same way, the test passes. That is why `FuzzTests` has the C# model as a third voice, and why `MiniCpu` is written separately from the machine: a bug would have to appear in three places in the same shape.

To try this by hand, with a random number generator and no test framework: [the exercise in section 7](#exercises).

## 5. Exhaustive fault injection: the power cut

[Chapter 7](07-file-system.md) said that the file system keeps itself right when the power goes at any moment, by the order of its writes (FAT, content, directories, then freeing). How do you *test* a claim that is about every moment?

`PowerCutTests` (`tests/TernarySim.SystemImage.Tests/Kernel/PowerCutTests.cs`) uses a disk that records every sector write (`RecordingDisk.cs`). A real program does its work and the disk records the sequence of writes. Then, for **every prefix** of that sequence, the test rebuilds a disk in which only the writes of that prefix happened, **as if the power had gone right there**, and checks every file and the structure of the disk. The reference page says: *cuts the power after every single sector that real programs write, on nearly full disks, and looks at every file each time.*

Why this is strong: you do not have to guess which instant is dangerous. The test **tries all of them**. Why it is limited: it cuts between sector writes, not in the middle of one. A sector write is taken as atomic. And it tests only the programs it runs.

What the page says remains possible after a cut (one gap is named, five effects in all) is in [chapter 7](07-file-system.md); the test is how the page can claim that the *others* do not happen.

I started `PowerCutTests` alone with `tools/test.sh p5t SystemImage "FullyQualifiedName~PowerCutTests"`. The result:

```text
Passed!  - Failed:     0, Passed:    28, Skipped:     0, Total:    28, Duration: 28 s - TernarySim.SystemImage.Tests.dll (net11.0)
```

So 28 test cases, all passed, in 28 seconds. I did not read the test source beyond its header and the reference page, so I cannot say how many cuts those 28 cases make in all.

A cut made by hand, stopping a running machine once, would be a different and much weaker test. It is an experiment. `PowerCutTests` is a proof of the property over the whole sequence of writes.

## 6. What a test cannot tell you

| A test says... | ...but not |
|---|---|
| 555 passed | that the 556th case, nobody wrote, would also pass |
| the engines agree on random programs | that they agree on every program; **and they differed by 2 cycles at the end of the programs I ran** ([chapter 11](11-the-simulator.md#5-measured-the-same-program-on-all-three)), which no lockstep test caught because none of them looks at that |
| a power cut leaves the disk consistent | that the disk is **what the user wanted**: "the last 0.5 to 5 s may be lost" is consistent, and still loses work |
| the web client passes Vitest | that it looks right: "the view code is tested through its models, not through a DOM" |

A good test suite is not one that passes. It is one that **would fail** if the code were wrong. That is why the sabotage tests of chapter 11 exist, and why in this repository the first run of a new test is expected to be a failure.

## Exercises

1. For each, name the kind of test: (a) `assemble("ADD A, B")` equals `[0t...]`; (b) a random program run with the optimiser on and off must print the same; (c) the power is cut after every sector write; (d) a test boots TernDOS and types `DIR`.
2. `MemoryFuzzTests` has no model. Why can it still find a bug in the optimiser?
3. A test passes in an empty room and fails when the computer is busy. Give two things it may depend on, and say what you would do.
4. Write down, in words, how you would test that the file system survives a power cut **during the copy of one large file**. What would you record, what would you replay and what would you check?
5. (Do it.) Write a C program with a loop that sums an array, compile it with `tern cc` with and without the optimiser (`-O0`) and run both with `tern run --bare`. Compare. What does the equal result tell you, and what does a **different cycle count** tell you?

**Answers**

1. (a) Golden test (or unit). (b) Differential (the plain program is the second implementation). (c) Fault injection, exhaustive over the write sequence. (d) Whole-system test.
2. Because the optimiser must not change what a program does. A different output between the optimised and plain program is a bug **in one of them**, and the plain one is the simpler. Not knowing the right answer is enough, if you have two ways to get the answer.
3. Time (a limit on how long something may take, measured in real seconds), and the order in which parallel threads run. Use a limit of **work** (counted instructions or cycles) instead of real time, or count steps; and make the order deterministic. Then the test says the same thing every time.
4. Record every sector write while the copy runs (a disk that logs writes). Replay: for each prefix of the log, build a disk from it. Check: the structure (no cluster in two files, every chain ends), every other file is as it was, and the new file is either absent, or a prefix of the original, or complete, never with wrong content. That is `PowerCutTests` in short.
5. The equal result says the optimiser kept the meaning. The cycle count says it did something: in [chapter 9](09-compiler.md#7-what-it-is-worth-measured) the optimised sum took 2,315 cycles against 21,797. If the counts are the same, either the optimiser has nothing to do for this program or it has stopped working, and a `CodeShapeTests` test is the place to catch that.

Next: [14. Glossary](14-glossary.md).
