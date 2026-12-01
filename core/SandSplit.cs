using System;
using System.Collections.Generic;
using System.IO;

namespace LivingSea.Core;

/// <summary>
///     The game's terrain shader measures two things from one value, the material's water level: where the beach
///     sand lies and where the ground looks damp. This rewrites a terrain pixel program so the sand is measured
///     from the game's own fixed level, and only the damp look still follows the material's value, which can then
///     move with the tide.
///     Every such program reads the value five times in the same order: once to keep it less two, once to pick
///     the level the sand is measured from, once for a second layer over two meters, once for the damp look and
///     once for that look's fade with depth. The second and third reads are given fixed numbers. A fixed number
///     takes fewer words than a read of the value, so each rewritten instruction is followed by instructions
///     that do nothing, and the program keeps its length.
/// </summary>
internal static class SandSplit
{
    // Instruction numbers.
    private const uint Add = 0;
    private const uint CustomData = 53;
    private const uint Movc = 55;
    private const uint Mul = 56;

    /// <summary>An instruction of one word that does nothing.</summary>
    private const uint Nop = 58 | (1u << 24);

    // Operand kinds.
    private const uint Temp = 0;
    private const uint Number = 4;
    private const uint ConstantBuffer = 8;

    /// <summary>The operand token before one fixed number.</summary>
    private const uint OneNumber = 0x4001;

    private const int WComponent = 3;

    private struct Instruction
    {
        internal int At;
        internal uint Op;
        internal int Length;
    }

    private struct Operand
    {
        internal int At;
        internal int End;
        internal uint Kind;
        internal int Buffer;
        internal int Register;
        internal int Component;
        internal bool Negated;
        internal bool IsNumber;
        internal float Value;
    }

    /// <summary>
    ///     Rewrites the program's words in place and returns true, or returns false for a program that does not
    ///     read the water level this way. A program that reads it in a shape not seen before is refused aloud,
    ///     since a terrain with only some of its programs changed would have its sand move in places.
    /// </summary>
    internal static bool Apply(uint[] words)
    {
        // Only pixel programs place the sand; the version word names the kind.
        if (words.Length < 2 || words[0] >> 16 != 0)
        {
            return false;
        }

        List<Instruction> list = Instructions(words);
        int first = -1;
        int register = -1;

        for (int k = 0; k + 2 < list.Count && first < 0; k++)
        {
            if (list[k].Op != Add || list[k + 1].Op != Movc || list[k + 2].Op != Add)
            {
                continue;
            }

            List<Operand> keep = Operands(words, list[k]);
            List<Operand> pick = Operands(words, list[k + 1]);
            List<Operand> lift = Operands(words, list[k + 2]);

            if (keep.Count == 3 && IsValue(keep[1]) && IsNumber(keep[2], -2f)
                && pick.Count == 4 && IsLevel(pick[3], keep[1].Register) && lift.Count > 0 && IsNumber(lift[lift.Count - 1], 0.1f))
            {
                first = k;
                register = keep[1].Register;
            }
        }

        if (first < 0)
        {
            return false;
        }

        List<int> reads = new List<int>();

        for (int k = 0; k < list.Count; k++)
        {
            foreach (Operand operand in Operands(words, list[k]))
            {
                if (IsLevel(operand, register))
                {
                    reads.Add(k);

                    break;
                }
            }
        }

        if (reads.Count != 5 || reads[0] != first || reads[1] != first + 1)
        {
            throw new InvalidDataException("A terrain program reads the water level " + reads.Count + " times, not the five known.");
        }

        int layer = reads[2];
        int damp = reads[3];

        if (list[layer].Op != Add || !FollowedByTimes(words, list, layer, 0.5f) || !FollowedByTimes(words, list, damp, 5f))
        {
            throw new InvalidDataException("A terrain program reads the water level in an order not known.");
        }

        List<Operand> sand = Operands(words, list[first + 1]);

        if (sand[2].Kind != Temp || sand[2].End - sand[2].At != 2 || sand[2].Negated || sand[3].Negated)
        {
            throw new InvalidDataException("A terrain program picks the sand's level in a shape not known.");
        }

        Operand level = default;
        int found = 0;

        foreach (Operand operand in Operands(words, list[layer]))
        {
            if (IsLevel(operand, register))
            {
                level = operand;
                found++;
            }
        }

        if (found != 1)
        {
            throw new InvalidDataException("A terrain program measures its second layer in a shape not known.");
        }

        // Nothing is written until both instructions have been made, so a refusal leaves the program whole.
        uint[] sandNew = Join(words, list[first + 1], sand[2].At, list[first + 1].At + list[first + 1].Length,
            OneNumber, Bits(Tuning.GameSea - 2f), OneNumber, Bits(Tuning.GameSea));
        uint[] layerNew = Join(words, list[layer], level.At, level.End, OneNumber, Bits(level.Negated ? -Tuning.GameSea : Tuning.GameSea));

        Array.Copy(sandNew, 0, words, list[first + 1].At, sandNew.Length);
        Array.Copy(layerNew, 0, words, list[layer].At, layerNew.Length);

        return true;
    }

    /// <summary>
    ///     Returns an instruction's words with the stretch from one word to another replaced, its length set and
    ///     the room left over filled with instructions that do nothing.
    /// </summary>
    private static uint[] Join(uint[] words, Instruction instruction, int from, int to, params uint[] put)
    {
        uint[] result = new uint[instruction.Length];
        int end = instruction.At + instruction.Length;
        int at = 0;

        for (int i = instruction.At; i < from; i++)
        {
            result[at++] = words[i];
        }

        foreach (uint word in put)
        {
            result[at++] = word;
        }

        for (int i = to; i < end; i++)
        {
            result[at++] = words[i];
        }

        result[0] = (result[0] & ~(0x7Fu << 24)) | ((uint)at << 24);

        while (at < result.Length)
        {
            result[at++] = Nop;
        }

        return result;
    }

    private static bool FollowedByTimes(uint[] words, List<Instruction> list, int k, float factor)
    {
        if (k + 1 >= list.Count || list[k + 1].Op != Mul)
        {
            return false;
        }

        List<Operand> operands = Operands(words, list[k + 1]);

        return operands.Count > 0 && IsNumber(operands[operands.Count - 1], factor);
    }

    /// <summary>True for a read of the fourth component of a value in the first constant buffer.</summary>
    private static bool IsValue(Operand operand)
    {
        return operand.Kind == ConstantBuffer && operand.Buffer == 0 && operand.Register >= 0 && operand.Component == WComponent;
    }

    private static bool IsLevel(Operand operand, int register)
    {
        return IsValue(operand) && operand.Register == register;
    }

    private static bool IsNumber(Operand operand, float value)
    {
        return operand.IsNumber && Math.Abs(operand.Value - value) < 1e-6f;
    }

    private static uint Bits(float value)
    {
        return BitConverter.ToUInt32(BitConverter.GetBytes(value), 0);
    }

    /// <summary>Lists the program's instructions; the first two words are its version and length.</summary>
    private static List<Instruction> Instructions(uint[] words)
    {
        List<Instruction> list = new List<Instruction>();
        int at = 2;

        while (at < words.Length)
        {
            uint op = words[at] & 0x7FF;

            // A block of data carries its length in the next word instead.
            int length = op == CustomData ? (at + 1 < words.Length ? (int)words[at + 1] : 0) : (int)((words[at] >> 24) & 0x7F);

            if (length <= 0 || at + length > words.Length)
            {
                break;
            }

            if (op != CustomData)
            {
                list.Add(new Instruction { At = at, Op = op, Length = length });
            }

            at += length;
        }

        return list;
    }

    private static List<Operand> Operands(uint[] words, Instruction instruction)
    {
        List<Operand> operands = new List<Operand>();
        int end = instruction.At + instruction.Length;
        int at = instruction.At + 1;
        bool more = words[instruction.At] >> 31 != 0;

        while (more && at < end)
        {
            more = words[at++] >> 31 != 0;
        }

        while (at < end)
        {
            Operand operand = Read(words, at, end);

            if (operand.End <= at || operand.End > end)
            {
                break;
            }

            operands.Add(operand);
            at = operand.End;
        }

        return operands;
    }

    /// <summary>Reads one operand: its kind, the registers it names, the component picked, and where it ends.</summary>
    private static Operand Read(uint[] words, int at, int end)
    {
        uint token = words[at];
        uint components = token & 3;
        uint mode = (token >> 2) & 3;
        uint dimensions = (token >> 20) & 3;
        Operand operand = new Operand { At = at, Kind = (token >> 12) & 0xFF, Buffer = -1, Register = -1, Component = -1 };
        int next = at + 1;
        bool more = token >> 31 != 0;

        while (more && next < end)
        {
            uint extra = words[next++];

            // An operand modifier: 1 is negation, 3 negation of the absolute value.
            if ((extra & 0x3F) == 1 && (((extra >> 6) & 0xFF) == 1 || ((extra >> 6) & 0xFF) == 3))
            {
                operand.Negated = true;
            }

            more = extra >> 31 != 0;
        }

        if (operand.Kind == Number)
        {
            int count = components == 2 ? 4 : 1;

            if (count == 1 && next < end)
            {
                operand.IsNumber = true;
                operand.Value = BitConverter.ToSingle(BitConverter.GetBytes(words[next]), 0);
            }

            operand.End = next + count;

            return operand;
        }

        for (int d = 0; d < dimensions; d++)
        {
            uint how = (token >> (22 + 3 * d)) & 7;
            int index = -1;

            if (how == 0)
            {
                index = next < end ? (int)words[next] : -1;
                next += 1;
            }
            else if (how == 1)
            {
                next += 2;
            }
            else if (how == 2)
            {
                next = next < end ? Read(words, next, end).End : end + 1;
            }
            else
            {
                next = next + 1 < end ? Read(words, next + 1, end).End : end + 1;
            }

            if (d == 0)
            {
                operand.Buffer = index;
            }
            else if (d == 1)
            {
                operand.Register = index;
            }
        }

        if (components == 2 && mode == 2)
        {
            operand.Component = (int)((token >> 4) & 3);
        }

        operand.End = next;

        return operand;
    }
}
