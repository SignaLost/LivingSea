using System;
using System.Collections.Generic;
using System.IO;
using NullSignal.Shared;

namespace LivingSea.Core;

/// <summary>
///     Gives the terrain shader a water level per spot of ground for its damp look, in place of one level per
///     piece of ground. The ground's mesh carries the level of still water at each point in its first texture
///     coordinate's third part, which the game's programs take in but never read; nothing there (0) leaves the
///     material's own level. Three kinds of program are rewritten, and every one of them keeps its length:
///     - vertex programs copy that part into the unused fourth part of the value they hand on as TEXCOORD4;
///     - in the tessellated versions, the domain program blends it over the patch with the blend the game
///       already does for the texture coordinates, widened by one part that is free there;
///     - pixel programs, after the sand split, read the higher of the material's level and that value wherever
///       the damp look reads the material's level.
///     A program of one of these kinds that cannot be rewritten so is refused aloud: the vertex and pixel programs
///     have to agree, so the shader is then rewritten without levels per spot.
/// </summary>
internal static class WetLevel
{
    /// <summary>A program of a kind that has to be rewritten could not be.</summary>
    internal sealed class Refused : Exception
    {
        internal Refused(string message) : base(message)
        {
        }
    }

    // Instruction numbers.
    private const uint Add = 0;
    private const uint EndLoop = 22;
    private const uint Loop = 48;
    private const uint Mad = 50;
    private const uint Max = 52;
    private const uint CustomData = 53;
    private const uint Mov = 54;
    private const uint Mul = 56;
    private const uint Ret = 62;
    private const uint DeclareInput = 95;
    private const uint DeclareInputPixel = 98;
    private const uint DeclareOutput = 101;
    private const uint DeclareTemps = 104;
    private const uint FirstDeclaration = 88;
    private const uint LastDeclaration = 106;

    /// <summary>An instruction of one word that does nothing.</summary>
    private const uint Nop = 58 | (1u << 24);

    // Operand kinds.
    private const uint Temp = 0;
    private const uint Input = 1;
    private const uint Output = 2;
    private const uint Number = 4;
    private const uint ConstantBuffer = 8;
    private const uint ControlPoint = 25;
    private const uint DomainPoint = 28;

    /// <summary>The operand token before one fixed number.</summary>
    private const uint OneNumber = 0x4001;

    private const int X = 0;
    private const int Z = 2;
    private const int W = 3;

    // The registers of the texture coordinates taken in and of the value TEXCOORD4 handed on.
    private const uint Coordinates = 2;
    private const uint Handed = 6;

    /// <summary>Instructions that work on each part on its own, where a fixed number used with equal parts can be one number.</summary>
    private static readonly HashSet<uint> PerPart = new HashSet<uint> { 0, 14, 24, 29, 49, 50, 51, 52, 54, 56, 57 };

    private sealed class Operand
    {
        internal int At;
        internal int End;
        internal uint Kind;
        internal int Parts;
        internal int Mode;
        internal uint Select;
        internal bool Simple = true;
        internal bool Extended;
        internal readonly List<uint> Index = new List<uint>();
        internal uint[] Numbers;

        /// <summary>The parts written, for a destination, or read, for a source.</summary>
        internal int Mask()
        {
            if (Parts != 2)
            {
                return 0xF;
            }

            if (Mode == 0)
            {
                return (int)(Select & 0xF);
            }

            if (Mode == 1)
            {
                int mask = 0;

                for (int k = 0; k < 4; k++)
                {
                    mask |= 1 << (int)((Select >> (2 * k)) & 3);
                }

                return mask;
            }

            return 1 << (int)(Select & 3);
        }
    }

    /// <summary>
    ///     Rewrites a vertex, domain or pixel program as described, asking for the signature changes that go with
    ///     it; returns false for a program that has nothing to do with the damp look's level.
    /// </summary>
    internal static bool Apply(uint[] words, Dxbc.Signatures signatures)
    {
        if (words.Length < 2)
        {
            return false;
        }

        switch (words[0] >> 16)
        {
            case 0:
                return Pixel(words, signatures);
            case 1:
                return Vertex(words, signatures);
            case 4:
                return Domain(words, signatures);
            default:
                return false;
        }
    }

    private static bool Vertex(uint[] words, Dxbc.Signatures signatures)
    {
        List<uint[]> body = Instructions(words);

        if (!Hands(body))
        {
            return false;
        }

        if (!Widen(body, DeclareOutput, Output, Handed, 1 << W) || !Widen(body, DeclareInput, Input, Coordinates, 1 << Z))
        {
            throw new Refused("a vertex program does not declare its texture coordinates as known");
        }

        body.Insert(LastReturn(body), Length(Join(new[] { Mov }, OutputPart(Handed, W), InputPart(Coordinates, Z))));
        Assemble(words, body, "vertex");
        signatures.Widen("OSGN", "TEXCOORD", 4, Handed, 1 << W, 0, 1 << W);
        signatures.Widen("ISGN", "TEXCOORD", 0, Coordinates, 0, 1 << Z, 0);

        return true;
    }

    private static bool Domain(uint[] words, Dxbc.Signatures signatures)
    {
        List<uint[]> body = Instructions(words);

        if (!Hands(body))
        {
            return false;
        }

        // The game's blend of the texture coordinates over the patch: mul, mad, mad into one temp, each with one
        // corner's coordinates.
        int chain = -1;

        for (int k = 0; k + 2 < body.Count && chain < 0; k++)
        {
            if (Op(body[k]) != Mul || Op(body[k + 1]) != Mad || Op(body[k + 2]) != Mad)
            {
                continue;
            }

            bool all = true;
            Operand first = Operands(body[k])[0];

            for (int n = 0; n < 3 && all; n++)
            {
                List<Operand> ops = Operands(body[k + n]);
                Operand d = ops[0];

                all = d.Kind == Temp && d.Mode == 0 && d.Simple && d.Index.Count == 1 && d.Index[0] == first.Index[0] && d.Select == first.Select
                      && ops.Exists(o => o.Kind == ControlPoint && o.Simple && o.Index.Count == 2 && o.Index[1] == Coordinates);
            }

            if (all)
            {
                chain = k;
            }
        }

        if (chain < 0)
        {
            throw new Refused("a domain program does not blend its texture coordinates in the way known");
        }

        uint register = Operands(body[chain])[0].Index[0];
        int written = (int)(Operands(body[chain])[0].Select & 0xF);
        int depth = 0;

        for (int k = 0; k < chain; k++)
        {
            depth += Op(body[k]) == Loop ? 1 : Op(body[k]) == EndLoop ? -1 : 0;
        }

        int lane = -1;

        foreach (int c in new[] { W, Z, X, 1 })
        {
            if (depth != 0 || (written & (1 << c)) != 0)
            {
                continue;
            }

            if (Free(body, chain + 3, register, c))
            {
                lane = c;
                break;
            }
        }

        if (lane < 0)
        {
            throw new Refused("a domain program has no free part beside its blend of the texture coordinates");
        }

        for (int n = 0; n < 3; n++)
        {
            uint[] ins = body[chain + n];
            List<Operand> ops = Operands(ins);

            ins[ops[0].At] |= (uint)(1 << lane) << 4;

            for (int o = 1; o < ops.Count; o++)
            {
                Operand op = ops[o];
                int to;

                if (op.Kind == ControlPoint && op.Simple && op.Index.Count == 2 && op.Index[1] == Coordinates)
                {
                    to = Z;
                }
                else if (op.Kind == Temp && op.Simple && op.Index.Count == 1 && op.Index[0] == register)
                {
                    to = lane;
                }
                else if (op.Kind == DomainPoint && op.Mode == 1 && Broadcast(op.Select))
                {
                    continue;
                }
                else
                {
                    throw new Refused("a domain program blends its texture coordinates with something not known");
                }

                if (op.Mode != 1 || op.Parts != 2)
                {
                    throw new Refused("a domain program reads its texture coordinates without a swizzle");
                }

                uint select = (op.Select & ~(3u << (2 * lane))) | ((uint)to << (2 * lane));

                ins[op.At] = (ins[op.At] & ~(0xFFu << 4)) | (select << 4);
            }
        }

        if (!Widen(body, DeclareOutput, Output, Handed, 1 << W))
        {
            throw new Refused("a domain program does not declare TEXCOORD4 as known");
        }

        bool declared = false;

        foreach (uint[] ins in body)
        {
            if (Op(ins) != DeclareInput)
            {
                continue;
            }

            Operand op = Operands(ins)[0];

            if (op.Kind == ControlPoint && op.Simple && op.Index.Count == 2 && op.Index[1] == Coordinates && op.Mode == 0)
            {
                ins[op.At] |= (1u << Z) << 4;
                declared = true;
            }
        }

        if (!declared)
        {
            throw new Refused("a domain program does not declare its corners' texture coordinates");
        }

        body.Insert(chain + 3, Length(Join(new[] { Mov }, OutputPart(Handed, W), TempPart(register, lane))));
        Assemble(words, body, "domain");
        signatures.Widen("OSGN", "TEXCOORD", 4, Handed, 1 << W, 0, 1 << W);
        signatures.Widen("ISGN", "TEXCOORD", 0, Coordinates, 0, 1 << Z, 0);

        return true;
    }

    private static bool Pixel(uint[] words, Dxbc.Signatures signatures)
    {
        List<uint[]> body = Instructions(words);

        // The level's register, from the read the sand split leaves first: add r, cb0[R].w, l(-2).
        uint register = uint.MaxValue;

        foreach (uint[] ins in body)
        {
            if (Op(ins) != Add)
            {
                continue;
            }

            List<Operand> ops = Operands(ins);

            if (ops.Count == 3 && IsLevel(ops[1], uint.MaxValue) && ops[2].Kind == Number && ops[2].Numbers.Length == 1 && BitConverter.ToSingle(BitConverter.GetBytes(ops[2].Numbers[0]), 0) == -2f)
            {
                register = ops[1].Index[1];
                break;
            }
        }

        if (register == uint.MaxValue)
        {
            return false;
        }

        uint temp = uint.MaxValue;

        foreach (uint[] ins in body)
        {
            if (Op(ins) == DeclareTemps && ins.Length == 2)
            {
                temp = ins[1];
                ins[1]++;
            }
        }

        if (temp == uint.MaxValue || !Widen(body, DeclareInputPixel, Input, Handed, 1 << W))
        {
            throw new Refused("a pixel program does not declare its temps or TEXCOORD4 as known");
        }

        int reads = 0;

        for (int k = 0; k < body.Count; k++)
        {
            uint op = Op(body[k]);

            if (op >= FirstDeclaration && op <= LastDeclaration || op == CustomData)
            {
                continue;
            }

            while (true)
            {
                List<Operand> ops = Operands(body[k]);
                Operand hit = null;

                for (int o = 1; o < ops.Count && hit == null; o++)
                {
                    if (IsLevel(ops[o], register))
                    {
                        hit = ops[o];
                    }
                }

                if (hit == null)
                {
                    break;
                }

                // A negated read stays negated.
                uint[] modifier = hit.Extended ? new[] { body[k][hit.At + 1] } : new uint[0];

                body[k] = Length(Replace(body[k], hit, TempPart(temp, X, modifier)));
                reads++;
            }
        }

        if (reads != 3)
        {
            throw new Refused("a pixel program reads the water level " + reads + " times after the sand split, not the three known");
        }

        int first = 0;

        for (int k = 0; k < body.Count; k++)
        {
            uint op = Op(body[k]);

            if (op >= FirstDeclaration && op <= LastDeclaration)
            {
                first = k + 1;
            }
        }

        uint[] level = { 2u | (2u << 2) | ((uint)W << 4) | (ConstantBuffer << 12) | (2u << 20), 0, register };

        body.Insert(first, Length(Join(new[] { Max }, TempMask(temp, 1 << X), level, InputPart(Handed, W))));
        Assemble(words, body, "pixel");
        signatures.Widen("ISGN", "TEXCOORD", 4, Handed, 1 << W, 1 << W, 0);

        return true;
    }

    /// <summary>Whether a program hands on TEXCOORD4.</summary>
    private static bool Hands(List<uint[]> body)
    {
        foreach (uint[] ins in body)
        {
            if (Op(ins) == DeclareOutput)
            {
                Operand op = Operands(ins)[0];

                if (op.Kind == Output && op.Simple && op.Index.Count == 1 && op.Index[0] == Handed)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Whether a part of a temp holds nothing needed from the given instruction on, until it is next written.</summary>
    private static bool Free(List<uint[]> body, int from, uint register, int lane)
    {
        for (int k = from; k < body.Count; k++)
        {
            uint op = Op(body[k]);

            if (op >= FirstDeclaration && op <= LastDeclaration || op == CustomData)
            {
                continue;
            }

            if (op == Loop || op == EndLoop)
            {
                return false;
            }

            List<Operand> ops = Operands(body[k]);

            for (int o = 1; o < ops.Count; o++)
            {
                if (!ops[o].Simple || ops[o].Kind == Temp && ops[o].Index[0] == register && (ops[o].Mask() & (1 << lane)) != 0)
                {
                    return false;
                }
            }

            if (ops.Count > 0 && ops[0].Kind == Temp && ops[0].Simple && ops[0].Mode == 0 && ops[0].Index[0] == register && (ops[0].Select & (1u << lane)) != 0)
            {
                return true;
            }
        }

        return true;
    }

    private static bool Broadcast(uint select)
    {
        uint first = select & 3;

        for (int k = 1; k < 4; k++)
        {
            if (((select >> (2 * k)) & 3) != first)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether an operand reads cb0[register].w (any register when given uint.MaxValue).</summary>
    private static bool IsLevel(Operand op, uint register)
    {
        return op.Kind == ConstantBuffer && op.Simple && op.Index.Count == 2 && op.Index[0] == 0 && (register == uint.MaxValue || op.Index[1] == register)
               && op.Parts == 2 && op.Mode == 2 && (op.Select & 3) == W;
    }

    /// <summary>Adds parts to the declaration of one register of one kind; false when it is not declared with a mask.</summary>
    private static bool Widen(List<uint[]> body, uint declaration, uint kind, uint register, int parts)
    {
        foreach (uint[] ins in body)
        {
            if (Op(ins) != declaration)
            {
                continue;
            }

            Operand op = Operands(ins)[0];

            if (op.Kind == kind && op.Simple && op.Index.Count == 1 && op.Index[0] == register && op.Mode == 0 && op.Parts == 2)
            {
                ins[op.At] |= (uint)parts << 4;

                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Writes the instructions back in the program's own length: four-part fixed numbers whose parts are equal
    ///     on the lanes written are made one number, only as many as needed, and words left over do nothing
    ///     before the final return.
    /// </summary>
    private static void Assemble(uint[] words, List<uint[]> body, string kind)
    {
        int over = 2 + Total(body) - words.Length;

        for (int k = 0; k < body.Count && over > 0; k++)
        {
            uint[] ins = body[k];

            if (!PerPart.Contains(Op(ins)) || (ins[0] >> 31) != 0)
            {
                continue;
            }

            List<Operand> ops = Operands(ins);

            if (ops.Count < 2 || ops[0].Kind != Temp && ops[0].Kind != Output || ops[0].Parts != 2 || ops[0].Mode != 0)
            {
                continue;
            }

            for (int o = ops.Count - 1; o >= 1 && over > 0; o--)
            {
                Operand op = ops[o];

                if (op.Kind != Number || op.Numbers.Length != 4 || op.Extended)
                {
                    continue;
                }

                uint? same = null;
                bool equal = true;

                for (int c = 0; c < 4; c++)
                {
                    if ((ops[0].Select & (1u << c)) == 0)
                    {
                        continue;
                    }

                    equal &= same == null || same.Value == op.Numbers[c];
                    same = op.Numbers[c];
                }

                if (equal && same.HasValue)
                {
                    ins = Length(Replace(ins, op, new[] { OneNumber, same.Value }));
                    over -= 3;
                }
            }

            body[k] = ins;
        }

        if (over > 0)
        {
            throw new Refused("a " + kind + " program has no room for the water level");
        }

        int last = LastReturn(body);
        int at = 2;

        for (int k = 0; k < body.Count; k++)
        {
            if (k == last)
            {
                while (at < words.Length - Total(body.GetRange(last, body.Count - last)))
                {
                    words[at++] = Nop;
                }
            }

            foreach (uint word in body[k])
            {
                words[at++] = word;
            }
        }

        if (at != words.Length)
        {
            throw new InvalidDataException("A rewritten terrain program came out the wrong length.");
        }
    }

    private static int Total(List<uint[]> body)
    {
        int total = 0;

        foreach (uint[] ins in body)
        {
            total += ins.Length;
        }

        return total;
    }

    private static int LastReturn(List<uint[]> body)
    {
        for (int k = body.Count - 1; k >= 0; k--)
        {
            if (Op(body[k]) == Ret)
            {
                return k;
            }
        }

        throw new Refused("a terrain program does not end with a return");
    }

    private static List<uint[]> Instructions(uint[] words)
    {
        List<uint[]> list = new List<uint[]>();
        int i = 2;

        while (i < words.Length)
        {
            uint op = words[i] & 0x7FF;
            int length = op == CustomData ? (int)words[i + 1] : (int)((words[i] >> 24) & 0x7F);

            if (length == 0 || i + length > words.Length)
            {
                break;
            }

            uint[] ins = new uint[length];

            Array.Copy(words, i, ins, 0, length);
            list.Add(ins);
            i += length;
        }

        return list;
    }

    private static uint Op(uint[] ins)
    {
        return ins[0] & 0x7FF;
    }

    private static List<Operand> Operands(uint[] ins)
    {
        List<Operand> list = new List<Operand>();

        if (Op(ins) == CustomData)
        {
            return list;
        }

        int j = 1;

        for (bool extended = (ins[0] >> 31) != 0; extended && j < ins.Length; j++)
        {
            extended = (ins[j] >> 31) != 0;
        }

        while (j < ins.Length)
        {
            Operand op = Read(ins, j);

            list.Add(op);
            j = op.End;
        }

        return list;
    }

    private static Operand Read(uint[] w, int i)
    {
        uint t = w[i];
        Operand op = new Operand { At = i, Parts = (int)(t & 3), Mode = (int)((t >> 2) & 3), Select = (t >> 4) & 0xFF, Kind = (t >> 12) & 0xFF };
        int j = i + 1;

        for (bool extended = (t >> 31) != 0; extended; j++)
        {
            op.Extended = true;
            extended = (w[j] >> 31) != 0;
        }

        if (op.Kind == Number)
        {
            int n = op.Parts == 2 ? 4 : 1;

            op.Numbers = new uint[n];
            Array.Copy(w, j, op.Numbers, 0, n);
            op.End = j + n;

            return op;
        }

        int dims = (int)((t >> 20) & 3);

        for (int k = 0; k < dims; k++)
        {
            uint representation = (t >> (22 + 3 * k)) & 7;

            switch (representation)
            {
                case 0:
                    op.Index.Add(w[j]);
                    j++;
                    break;
                case 1:
                    op.Simple = false;
                    j += 2;
                    break;
                case 2:
                    op.Simple = false;
                    j = Read(w, j).End;
                    break;
                default:
                    op.Simple = false;
                    j = Read(w, j + 1).End;
                    break;
            }
        }

        op.End = j;

        return op;
    }

    private static uint[] Replace(uint[] ins, Operand op, uint[] with)
    {
        uint[] result = new uint[ins.Length - (op.End - op.At) + with.Length];

        Array.Copy(ins, 0, result, 0, op.At);
        Array.Copy(with, 0, result, op.At, with.Length);
        Array.Copy(ins, op.End, result, op.At + with.Length, ins.Length - op.End);

        return result;
    }

    private static uint[] Join(params uint[][] parts)
    {
        List<uint> all = new List<uint>();

        foreach (uint[] part in parts)
        {
            all.AddRange(part);
        }

        return all.ToArray();
    }

    private static uint[] Length(uint[] ins)
    {
        ins[0] = (ins[0] & ~(0x7Fu << 24)) | ((uint)ins.Length << 24);

        return ins;
    }

    private static uint[] TempMask(uint register, int mask)
    {
        return new[] { 2u | ((uint)mask << 4) | (Temp << 12) | (1u << 20), register };
    }

    private static uint[] TempPart(uint register, int part, uint[] modifier = null)
    {
        bool extended = modifier != null && modifier.Length > 0;
        List<uint> words = new List<uint> { 2u | (2u << 2) | ((uint)part << 4) | (Temp << 12) | (1u << 20) | (extended ? 1u << 31 : 0u) };

        if (extended)
        {
            words.AddRange(modifier);
        }

        words.Add(register);

        return words.ToArray();
    }

    private static uint[] OutputPart(uint register, int part)
    {
        return new[] { 2u | ((uint)(1 << part) << 4) | (Output << 12) | (1u << 20), register };
    }

    private static uint[] InputPart(uint register, int part)
    {
        return new[] { 2u | (2u << 2) | ((uint)part << 4) | (Input << 12) | (1u << 20), register };
    }
}
