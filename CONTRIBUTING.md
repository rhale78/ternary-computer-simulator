# Contributing

Thank you for looking. Reports of mistakes are as welcome as code, above all "I did not understand this sentence" from somebody who learns with it.

## Ask or report

| You want to | Go to |
|---|---|
| ask something, or say how a course went | [Issues](../../issues/new/choose), form "Question or feedback", or Discussions |
| report a mistake | [Issues](../../issues/new/choose), form "Something is wrong" |
| get the answer keys as a teacher | [Issues](../../issues/new/choose), form "I teach with this" |
| report a security problem | not in an issue: see [SECURITY.md](SECURITY.md) |

Everything written there is public. Leave out addresses, telephone numbers and names of students.

## Change something

1. For anything larger than a small fix, ask in an issue first. It may not fit, and then your time is lost.
2. Set it up as in [README.md](README.md): `git clone https://github.com/rhale78/ternary-computer-simulator.git`, then the start script. [docs/simulator/development.md](docs/simulator/development.md) has the details: how to build, test and add an instruction, a system call, a gate or a lesson.
3. Write the failing test first, see it fail for the right reason, then change the code.
4. Run the tests that belong to your change, and say in the pull request which ones, with their last line.
5. Describe the change in the matching page of `docs/`.

| Suite | Command |
|---|---|
| One .NET project | `tools/test.sh me Core`, or without a shell: `dotnet test tests/TernarySim.Core.Tests --artifacts-path artifacts/me` |
| The web page | `npm --prefix web run typecheck` and `npm --prefix web run test` |
| The page in a browser (needs Chrome) | `npm --prefix web run e2e` |

## House rules for code

- C#: explicit types (no `var`), braces always, plain ADO.NET, no container for dependencies.
- No new package without asking. Versions are exact, without `^` or `~`. After a change of packages run `node tools/notices.mjs`.
- What the page shows is what was computed. When something is simplified, the page or the text says so.
- A change to a chip changes the fast engine, the gates, the block view and the documents together.
- Nothing may load from another host, and nothing may be sent anywhere: see [docs/COMPLIANCE.md](docs/COMPLIANCE.md).
- Comments and documents: short sentences in plain English.

## Licence of what you give

By sending a contribution you agree that it is under the licence of the place it goes to: [MIT](LICENSE) for code and most documents, [CC BY-SA 4.0](LICENSE-DOCS.md) for the texts and pictures of the book, the courses and the lessons. Code samples in these are under MIT, too. Send only what you wrote yourself or may pass on under these terms, and say where anything else comes from. If an AI assistant helped, say so and check the result as if a stranger had written it.

Please be kind: [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md).
