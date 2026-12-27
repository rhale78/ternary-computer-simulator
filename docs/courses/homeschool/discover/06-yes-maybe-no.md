# Unit 6: Yes, maybe, no

**Level:** Start (8 to 11).
**Time:** about 40 minutes, then 15 minutes for the worksheet.
**You need:** three cards for each player: one saying YES, one MAYBE, one NO. Pencil and paper.
**You will have:** a child who sorts statements into *yes*, *maybe* and *no*, and who knows the two helpers that combine answers: the careful one and the hopeful one.

```mermaid
flowchart LR
    Q[A statement] --> Y[YES: it is true]
    Q --> M[MAYBE: not known yet]
    Q --> N[NO: it is false]
```

*Figure 1: Three answers to every statement.*

## The aim

A computer in this course has three values in every wire: minus, nothing and plus. In everyday words these are *no*, *maybe* and *yes*. Your child learns that "I don't know yet" is a real answer, and that it can be combined with the others by a rule.

## What to say and do

1. Play **the three cards.** Ask a question; both players put down a card at the same time. Start easy: "Is the sun up?" (*yes* or *no*, depending on the time). Then hard ones: "Will it rain tomorrow?" (*maybe*). "Is there a coin in my closed hand?" (*maybe*, until it opens).
2. Say: "In school there are two answers, yes and no. But that is not how life works. A box that is closed has a *maybe* in it."
3. Teach **two helpers**. Both look at two answers and give one answer.

   | Helper | Rule | Say it like this |
   |---|---|---|
   | The careful one (called MIN) | gives the **smaller** answer, with no < maybe < yes | "I am yes only if both say yes" |
   | The hopeful one (called MAX) | gives the **larger** answer | "I am no only if both say no" |

4. Play with them. Statement A: "The door is open" (*yes*). Statement B: "The light is on" (*maybe*). Careful: *maybe*. Hopeful: *yes*. Ask: "Did we lose something when we used the careful one?" (We lost nothing; we only learned that we do not know.)
5. Teach the **turn-around**: yes ⟷ no, and maybe stays maybe. Say: "If it is maybe true, then it is also maybe false."

> **For the curious.** These three values are the same as the three signs `1`, `0` and `T`: *yes* is `1`, *maybe* is `0`, *no* is `T`. The careful helper is `MIN` and the hopeful one `MAX`. We checked all nine cases of each on the real machine with `CALC "a & b"` (for the careful one) and `CALC "a | b"` (for the hopeful one) (see [unit 9](09-meet-the-machine.md)).

## On the computer

The programming language Tercet has a word `maybe`. This is a real program of the computer; the child's answer came from a file, so you do not see it typed:

```tercet
let reply = ask "Is it raining? (yes, no or dunno) "
var raining = maybe
if reply = "yes"
    raining = yes
elif reply = "no"
    raining = no
end if

if raining
    say "Take an umbrella."
maybe
    say "Look out of the window."
else
    say "Leave the umbrella at home."
end if
```

```text
H:\>TCT /R MAYBE.TCT < M1.TXT
Is it raining? (yes, no or dunno) Look out of the window.
```

Do not type this now. Come back to it in unit 11 or later, when your child writes programs. The idea is: the computer has an answer for "I don't know".

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| "Maybe" is used for "no" | Daily speech is sloppy | Ask: "Could it still be yes?" If so, maybe |
| Mixing the careful and the hopeful helper | The names sound alike | Careful = smaller. Hopeful = larger. Say the pair every time |
| "Is the answer to maybe-and-yes yes?" | It feels like it should be | Ask: "Can I be sure?" No: so it is maybe |

## How to see that it was understood

Ask: "A says yes and B says maybe. What does the careful helper say? The hopeful one?" Right: maybe, yes.

**Next:** [worksheet 6](06-yes-maybe-no-worksheet.md), then [unit 7](07-be-the-computer.md). The book's chapter [Yes, maybe, no](../../../book/1-counting/04-yes-maybe-no.md) has more games.
