using System.Runtime.CompilerServices;
using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>
/// Modes and the page guard. The hardware compares an address with three of 27 or 81 entries, one in each way; here every page of
/// the address space has a byte that says what the entries allow together, so the inner loop only looks up one byte.
/// </summary>
public sealed unsafe partial class FastEngine
{
    private const byte MayRead = 1;
    private const byte MayWrite = 2;
    private const int PageSize = 729;
    private const int Pages = T3.WordMod / PageSize;
    private const int Ways = 3;

    private readonly byte[] _rightsOfPages = GC.AllocateArray<byte>(Pages, pinned: true);
    private readonly byte* _rights;

    /// <summary>The entries that the bytes stand for.</summary>
    private readonly int[] _guardNow = Enumerable.Repeat(CpuState.NoPage, CpuState.MostGuardEntries).ToArray();

    /// <summary><see cref="CpuState.GuardSets"/>, as the bytes reckon with it.</summary>
    private int _sets = 9;

    // 2026-12-26: was Cfg > AllFeatures, before there was a trit above GUARD.
    private bool IsGuarded => _cpu.Mode >= 0 && T3.GetTrit(_cpu.Cfg, 5) > 0;

    /// <summary>Pages are counted from the lowest one here. Page 0 of the machine lies around address 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint PageOf(int address)
    {
        return (uint)(address + T3.WordMax) / PageSize;
    }

    /// <summary>
    /// A word may be used in the inner loop: its page allows it, and it is not on the last tryte of that page. Such a word needs two pages and
    /// goes to <see cref="ExecuteSpecial"/>, which happens once in 729 places.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsOpen(byte* rights, int address, byte right)
    {
        uint place = (uint)(address + T3.WordMax);
        uint page = place / PageSize;
        return (rights[page] & right) != 0 && place - (page * PageSize) != PageSize - 1;
    }

    /// <summary>What an ordinary program must leave to the kernel.</summary>
    private bool IsForbidden(Handler handler)
    {
        return _cpu.Mode > 0
            && handler is Handler.Halt or Handler.Reti or Handler.Sei or Handler.Mts or Handler.InReg or Handler.InImm or Handler.OutReg or Handler.OutImm;
    }

    /// <summary>MTS CAUSE: one entry, or without a right the end of all entries.</summary>
    private void WriteGuard(int value)
    {
        int right = T3.GetTrit(value, 0);
        if (right < 0)
        {
            Array.Fill(_cpu.Guard, CpuState.NoPage);
            ReadGuard();
            return;
        }
        int page = T3.Shr(value, 6);
        int place = (_sets * (_cpu.GuardNext + 1)) + _cpu.GuardSetOf(page);
        _cpu.Guard[place] = (PageSize * page) + right;
        _cpu.Frames[place] = _cpu.Frame;
        _cpu.GuardNext = _cpu.GuardNext > 0 ? -1 : _cpu.GuardNext + 1;
        Take(place);
    }

    /// <summary>Somebody else may have changed CpuState.</summary>
    private void ReadGuard()
    {
        if (_sets != _cpu.GuardSets)
        {
            // Another guard, in which the same place means another set.
            _sets = _cpu.GuardSets;
            Array.Fill(_guardNow, CpuState.NoPage);
            Array.Clear(_rightsOfPages);
        }
        if (!_cpu.Guard.AsSpan().SequenceEqual(_guardNow))
        {
            for (int i = 0; i < Ways * _sets; i++)
            {
                Take(i);
            }
        }
    }

    private void Take(int place)
    {
        int before = _guardNow[place];
        int entry = _guardNow[place] = _cpu.Guard[place];
        AddUp(before, place % _sets);
        AddUp(entry, place % _sets);
    }

    /// <summary>The byte of the page that an entry speaks of: whatever any way of its set allows, because a page may be there twice.</summary>
    private void AddUp(int entry, int set)
    {
        if (entry == CpuState.NoPage)
        {
            return;
        }
        uint page = PageOf(entry);
        int rights = 0;
        for (int place = set; place < Ways * _sets; place += _sets)
        {
            int other = _guardNow[place];
            if (other != CpuState.NoPage && PageOf(other) == page)
            {
                rights |= T3.GetTrit(other, 0) > 0 ? MayRead | MayWrite : MayRead;
            }
        }
        _rightsOfPages[page] = (byte)rights;
    }
}
