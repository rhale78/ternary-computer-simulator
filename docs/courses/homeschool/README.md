# Homeschool path: from no knowledge to the whole computer

**Level:** all (children from 8 to 18, and the grown-up who teaches them).
**Time:** three stages of one school year of 36 weeks each. Two sittings a week, 40 to 70 minutes.
**You need:** a computer that can run TernarySim, a pencil, paper, and no knowledge of computers at all.
**You will have:** a child who, at the end of three stages, understands what a computer is from one trit to a whole system, has written programs, and can say honestly where a ternary computer is better and where it is worse.

TernarySim is a computer that counts in three, not in two. It is a program, so you can open it, slow it down and look into every part. This course uses that to teach how **any** computer works, and uses the third value to make you think about what is really needed.

## The path

| Stage | Age | Units | What it does | Start here |
|---|---|---|---|---|
| **1. Discover** | about 8 to 11 | 12 | Counting with a balance scale, the three signs, adding, yes-maybe-no, being the computer on paper. The machine comes in at unit 9: the first BASIC program. | [Discover](discover/README.md) |
| **2. Build** | about 11 to 14 | 16 | Gates, a half adder, a full adder, a memory and a counter in the Lab. BASIC and one assembly program. A walk over the board. Files. | [Build](build/README.md) |
| **3. Understand** | about 14 to 18 | 20 | Why three, balanced arithmetic, logic, the pipeline, assembly, Tern C, Tercet, processes and locks, protection, the disk, compilers. A project and an honest answer. | [Understand](understand/README.md) |

Ages are a guide. Start with Stage 1 if your child has never counted in another base, whatever the age. A teenager who is new to the course can do Stage 1 in a few weeks.

## What a unit looks like

| Page | For | Contents |
|---|---|---|
| The unit page | you, the grown-up | the aim, the time, what to prepare, what to say and do, what usually goes wrong, how to see that it was understood |
| The worksheet | the child | large, friendly, printable; it can be solved on paper; the answers are at the end of the page, so a child can check alone |
| The check-up | the child | three short questions at the end of each worksheet |
| Every fourth unit | both | a review with games and a small test |
| End of a stage | both | a project, a rubric and a printable diploma |

Do not hurry. If a unit went badly, do it again with new numbers. It is better to finish a stage in two years than to leave a gap.

## How to fit it into a year

Each stage has a week plan for 36 weeks: [Discover](discover/week-plan.md), [Build](build/week-plan.md), [Understand](understand/week-plan.md). Most units take two weeks: the unit page in the first, the worksheet and the machine in the second. Reviews take one week. A few weeks are left free for a project, a holiday, or going back.

## What it covers

These are the general skills that the course trains. We do not claim that it meets a particular curriculum or standard; check your own against the list.

| Area | Skills |
|---|---|
| Number | place value in another base; negative numbers; addition and multiplication by hand; rounding; powers; logarithm-like thinking (digits needed) |
| Logic | true, false and a third value; and, or, not; truth tables; proofs by counting |
| Computing | following a procedure; loops; conditions; functions; reading and fixing a program; stating a problem and a test |
| Science | measuring and comparing; models and what they leave out; voltages and noise; reading a table of measurements |
| Writing | explaining in plain words; a one-page report; naming sources |

## Safety

TernarySim can reach the Internet through a *gateway* that is off unless someone switches it on. **Only a grown-up allows it.** For children, start with the gateway locked off, so that nobody can switch it on from the page:

- Windows: `start.cmd -NoInternet`
- Linux or macOS: `./start.sh -NoInternet`

The page then has no way to open it until the program ends. How to start the machine is in [Start](../../guide/start.md); what the gateway is and how to block it in the network is in [the Internet gateway](../../guide/internet.md). None of the units in this course needs the Internet.

The machine is a simulation. Its disk drive C is a file of your computer, and its drive H is a folder you choose. Programs of the course cannot change anything else on your computer. A grown-up should still read what a command does before the child runs it, and the page can back up drive C before a lesson with deleting (units that delete say so).

## Answers

The worksheets keep their answers at the end of the page, so that a child can check alone. The tests of the review units are exams: their answers are not in these pages, to keep them honest. They are in the locked file with the answer keys: ask for the password with [the form for teachers](../README.md#how-a-teacher-gets-the-keys), homeschooling included. Without it, check a test together with the child and discuss each answer, as the review unit tells you.

## Pictures, words and honesty

- Every program, command and output in the pages was run on the machine; the output was pasted, not typed. Where a program writes a number that changes from run to run, the page says so.
- Where something is simplified, the page says what a real computer does. Where a ternary computer is worse than a binary one, the page says so. A child should learn that "different" is not "better".
- History, such as the Setun computer of Moscow, has its source named in the page.
- The code in the pages is under the MIT licence; the texts are under CC BY-SA 4.0.

## Where to go next

The [book](../../book/README.md) goes further, part by part, and the [guide](../../guide/tools.md) shows the tools of the page.
