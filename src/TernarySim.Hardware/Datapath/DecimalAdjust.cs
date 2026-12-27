using TernarySim.Circuits;

namespace TernarySim.Hardware.Datapath;

/// <summary>The instructions DAA and DAS: puts the digits of a coded decimal number right after an ordinary sum or difference.</summary>
public static class DecimalAdjust
{
    private const int Digits = 6;

    private static readonly Lazy<ModuleDef> Unit = new(Create);
    private static readonly Lazy<ModuleDef> DigitModule = new(CreateDigit);
    private static readonly Lazy<ModuleDef> StatusModule = new(CreateStatus);

    /// <summary>MODE (+ after a sum, - after a difference, 0 at rest), A, SIGN of the exact sum -> Y, COUT(1). At rest A and SIGN have to be 0.</summary>
    public static ModuleDef Build()
    {
        return Unit.Value;
    }

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("DecimalAdjust")
        {
            Title = "Decimal adjust",
            Summary = "Repairs the decimal digits after an ordinary addition or subtraction.",
            Doc = "A coded decimal number has one digit in every three trits, but the adder does not know that: 7 + 5 leaves 12 in one place, where 2 and a carry belong. "
                + "This unit takes 10 from each digit that is too large afterwards, or adds 10 to each one that is negative. "
                + "The number is made positive first, by multiplying every trit with the S flag, and gets the sign back at the end, so the digits see only one case. "
                + "Carries take a short way: of the digits below, the highest one whose status is not 0 decides, and that is what a LEAD gate finds. "
                + "The 8080 needed an extra half carry flag for the same job. Here three trits have room to spare: a digit that ran over 13 has turned negative, and that can be seen.",
        };
        Sig mode = b.Input("MODE", 1, NetRole.Control);
        Sig a = b.Input("A", 3 * Digits);
        Sig sign = b.Input("SIGN", 1, NetRole.Flag);
        Sig strongSign = b.Amplify("sign_amplifier", sign, 1);
        Sig size = b.Gate(Gates.Mul, "size", a, strongSign);
        Sig strongMode = b.Named("mode_for_all", b.Amplify("mode_amplifier", mode, 1), NetRole.Control);

        Sig none = b.Const(0, 1);
        Sig carry = none;
        Sig seventh = none;
        Sig soFar = none;
        List<Sig> digits = new List<Sig>();
        for (int i = 0; i < Digits; i++)
        {
            ModuleInstance digit = b.Add(DigitModule.Value, "digit" + i, ("MODE", strongMode), ("D", size[(3 * i)..((3 * i) + 3)]), ("CIN", carry));
            digits.Add(digit["Y"]);
            // The highest digit with an opinion decides, so one LEAD gate per digit is the whole carry chain.
            soFar = i == 0 ? digit["STATUS"] : b.Gate(Gates.Lead, "up_to" + i, digit["STATUS"], soFar);
            if (i < Digits - 1)
            {
                carry = b.Gate(Gates.Mux3, "carry" + i, soFar, none, none, strongMode);
            }
            seventh = digit["OVER"];
        }
        b.Output("Y", b.Gate(Gates.Mul, "with_sign", Sig.Concat(digits.ToArray()), strongSign));
        b.Output("COUT", b.Gate(Gates.Mul, "carry_with_sign", seventh, sign), NetRole.Flag);
        return b.Build();
    }

    private static ModuleDef CreateDigit()
    {
        ModuleBuilder b = new ModuleBuilder("DecimalDigit")
        {
            Title = "One decimal digit",
            Summary = "Corrects three trits by 10 when that is needed and tells the next digit about it.",
            Doc = "The status trit says what this digit does to the next one before its own carry has arrived: + passes one on in any case, - in no case, and 0 hands on whatever comes in. "
                + "The unit around it reads all six at once and tells each digit its carry: +1 after an addition and -1, a borrow, after a subtraction. "
                + "The correction is a small adder: minus 10 is T0T and plus 10 is 101, so a single trit, connected to two places, takes 10 away, adds it or does nothing. "
                + "After an addition a negative digit stands for 14 to 19, because three trits start again at -13 after 13. It has carried on its own already, inside the big adder, and only loses its 10.",
        };
        Sig mode = b.Input("MODE", 1, NetRole.Control);
        Sig digit = b.Input("D", 3);
        Sig carryIn = b.Input("CIN");
        ModuleInstance status = b.Add(StatusModule.Value, "status", ("MODE", mode), ("D", digit));
        Sig passesOn = b.Gate(Gates.Mux3, "passes_on", status["STATUS"], b.Const(0, 1), carryIn, mode);
        Sig over = b.Gate(Gates.Mux3, "over", status["SIGN"], mode, passesOn, passesOn);
        Sig correction = b.Gate(Gates.Sti, "take_away", over);
        ModuleInstance adder = b.Add(Adders.Ripple(3), "adder", ("A", digit), ("B", Sig.Concat(correction, b.Const(0, 1), correction)), ("CIN", carryIn));
        b.Output("Y", adder["S"]);
        b.Output("STATUS", status["STATUS"]);
        b.Output("OVER", over);
        return b.Build();
    }

    private static ModuleDef CreateStatus()
    {
        ModuleBuilder b = new ModuleBuilder("DecimalStatus")
        {
            Title = "Digit status",
            Summary = "Will this digit pass something on to the next one?",
            Doc = "After an addition a digit from 10 to 13 passes a carry on, and a 9 does so when it gets one itself. All of these begin with a +, and what follows that trit is positive for 10 and more and zero for 9. "
                + "After a subtraction a negative digit borrows, and a 0 does so when it has to lend: that is the sign of the digit, turned round.",
        };
        Sig mode = b.Input("MODE", 1, NetRole.Control);
        Sig digit = b.Input("D", 3);
        Sig rest = b.Gate(Gates.Lead, "sign_of_rest", digit[1], digit[0]);
        Sig sign = b.Gate(Gates.Lead, "sign", digit[2], rest);
        Sig never = b.Const(-1, 1);
        Sig afterSum = b.Gate(Gates.Mux3, "after_sum", digit[2], never, never, rest);
        b.Output("STATUS", b.Gate(Gates.Mux3, "status", mode, b.Gate(Gates.Sti, "after_difference", sign), never, afterSum));
        b.Output("SIGN", sign);
        return b.Build();
    }
}
