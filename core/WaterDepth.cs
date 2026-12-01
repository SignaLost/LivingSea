using System.Collections.Generic;

namespace LivingSea.Core;

/// <summary>
///     The game's water shader judges how deep the water is by how far the ground behind
///     it lies along the line of sight, measured as camera depth, so the same water looks deeper the flatter it is
///     looked at, without limit. This rewrites a water pixel program so the two differences it takes (the
///     ground's camera depth less the surface's) are measured as real water would have them: the one that draws
///     the water's edge (shore fade and foam) as straight-down depth, and the one that sets how dark the water is
///     as the path the light takes under the water: the straight-down depth, made longer the flatter the line of
///     sight, from 1 times looking straight down to 2 times looking flat (see UnderA).
///     Straight-down depth is the camera-depth difference times the surface's height above or below the camera
///     over the surface's camera depth. The instructions that work these out go after the two differences, in a
///     temporary register of their own. To keep the program's length, the room is made by writing some
///     instructions shorter with the same result: one over a value as a reciprocal (shader model 5 only), adding (-0, -0, -1, 0) to three
///     parts as adding -1 to the one it changes, and a four-part constant whose used parts are all the same as one
///     number. Any words left over become instructions that do nothing.
/// </summary>
internal static class WaterDepth
{
    // Instruction numbers.
    private const uint Add = 0;
    private const uint Div = 14;
    private const uint CustomData = 53;
    private const uint Mov = 54;
    private const uint Mul = 56;
    private const uint Mad = 50;
    private const uint Dp3 = 16;
    private const uint Rsq = 68;
    private const uint Ret = 62;
    private const uint Rcp = 129;
    private const uint DclTemps = 104;

    /// <summary>An instruction of one word that does nothing.</summary>
    private const uint Nop = 58 | (1u << 24);

    // Operand kinds.
    private const uint Temp = 0;
    private const uint Input = 1;
    private const uint Output = 2;
    private const uint Immediate = 4;
    private const uint ConstantBuffer = 8;

    private const uint One = 0x3f800000;

    /// <summary>
    ///     The path under the water per meter of depth is 1 over the square root of A times the cosine squared of
    ///     the line of sight plus B: 1 looking straight down, 1 over the square root of B looking flat. Water's
    ///     own bending of light (4/3) would give A 9/16 and B 7/16, at most about 1.5 times; these are tuned so
    ///     the water darkens sooner seen from the shore, at most 2 times.
    /// </summary>
    private const uint UnderA = 0x3f400000;

    private const uint UnderB = 0x3e800000;

    /// <summary>Instructions that work on each part on its own, whose constants may be written as one number when the parts used agree.</summary>
    private static readonly HashSet<uint> PerPart = new HashSet<uint> { 0, 14, 24, 29, 49, 50, 51, 52, 54, 56, 57 };
    private const uint MinusOne = 0xbf800000;
    private const uint MinusZero = 0x80000000;

    /// <summary>The camera's position, _WorldSpaceCameraPos: register 4 of buffer 1 (UnityPerCamera) in these programs.</summary>
    private const uint CameraBuffer = 1;

    private const uint CameraRegister = 4;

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
        internal uint Selection;
        internal uint Components;
        internal uint Modifier;
        internal uint[] Index;
        internal uint[] Values;

        /// <summary>The one component the operand names, or -1 when it names more than one.</summary>
        internal int Single
        {
            get
            {
                switch (Selection)
                {
                    case 0:
                        uint mask = Components & 0xf;

                        return mask == 1 ? 0 : mask == 2 ? 1 : mask == 4 ? 2 : mask == 8 ? 3 : -1;
                    case 2:
                        return (int)(Components & 3);
                    case 1:
                        int first = (int)(Components & 3);

                        for (int k = 1; k < 4; k++)
                        {
                            if ((int)((Components >> (2 * k)) & 3) != first)
                            {
                                return -1;
                            }
                        }

                        return first;
                    default:
                        return -1;
                }
            }
        }
    }

    /// <summary>Rewrites the program's words in place and returns true, or returns false for a program this does not apply to.</summary>
    internal static bool Apply(uint[] words)
    {
        // Pixel programs only; shader model 4 is the version drawn with tessellation off.
        if (words.Length < 2 || words[0] >> 16 != 0 || ((words[0] >> 4) & 0xf) < 4)
        {
            return false;
        }

        List<Instruction> list = Instructions(words);

        // The two differences: the ground's camera depth less the surface's, an input's w.
        int first = -1;

        for (int k = 0; k + 1 < list.Count; k++)
        {
            if (IsDifference(words, list[k], out _, out _) && IsDifference(words, list[k + 1], out _, out _))
            {
                if (first >= 0)
                {
                    return false;
                }

                first = k;
            }
        }

        if (first < 0)
        {
            return false;
        }

        IsDifference(words, list[first], out Operand near, out uint eye);
        IsDifference(words, list[first + 1], out Operand far, out uint eye2);

        if (eye != eye2 || !CameraDifference(words, list, first + 1, out Operand world, out Operand camera, out uint heightRegister, out int heightComponent))
        {
            return false;
        }

        int temps = -1;

        foreach (Instruction i in list)
        {
            if (i.Op == DclTemps)
            {
                if (temps >= 0)
                {
                    return false;
                }

                temps = i.At;
            }
        }

        if (temps < 0)
        {
            return false;
        }

        uint spare = words[temps + 1];
        List<uint> added = new List<uint>();

        // spare.xyz = camera - surface, as the program itself takes it
        added.AddRange(new[] { Add | (9u << 24), 0x100072u, spare });
        AddWords(added, words, world.At, world.End);
        AddWords(added, words, camera.At, camera.End);

        // Where the program reads the surface's height from a register that is set only later, it is read from its input.
        if (heightComponent >= 0)
        {
            added.AddRange(new[] { Add | (9u << 24), 0x100022u, spare, 0x8010100Au | ((uint)heightComponent << 4), 0x41u, heightRegister, 0x20801Au, CameraBuffer, CameraRegister });
        }

        added.AddRange(new[] { Dp3 | (7u << 24), 0x100082u, spare, 0x100246u, spare, 0x100246u, spare });
        added.AddRange(new[] { Mul | (7u << 24), 0x100012u, spare, Part(1), spare, Part(1), spare });
        added.AddRange(new[] { Div | (7u << 24), 0x100012u, spare, Part(0), spare, Part(3), spare });
        added.AddRange(new[] { Mad | (9u << 24), 0x100012u, spare, Part(0), spare, 0x4001u, UnderA, 0x4001u, UnderB });
        added.AddRange(new[] { Rsq | (5u << 24), 0x100012u, spare, Part(0), spare });
        added.AddRange(new[] { Div | (8u << 24), 0x100022u, spare, 0x8010001Au, 0x81u, spare, 0x10103Au, eye });
        Scale(added, words, near, spare, 1);
        added.AddRange(new[] { Mul | (7u << 24), 0x100012u, spare, Part(0), spare, Part(1), spare });
        Scale(added, words, far, spare, 0);

        Dictionary<int, uint[]> shorter = Room(words, list, added.Count, ((words[0] >> 4) & 0xf) >= 5);

        if (shorter == null)
        {
            return false;
        }

        List<uint> result = new List<uint> { words[0], words[1] };

        for (int k = 0; k < list.Count; k++)
        {
            Instruction i = list[k];

            if (i.Op == DclTemps)
            {
                result.Add(words[i.At]);
                result.Add(spare + 1);
                continue;
            }

            if (k == list.Count - 1 && i.Op == Ret)
            {
                while (result.Count < words.Length - i.Length)
                {
                    result.Add(Nop);
                }
            }

            if (shorter.TryGetValue(i.At, out uint[] replaced))
            {
                result.AddRange(replaced);
            }
            else
            {
                for (int w = i.At; w < i.At + i.Length; w++)
                {
                    result.Add(words[w]);
                }
            }

            if (k == first + 1)
            {
                result.AddRange(added);
            }
        }

        if (result.Count != words.Length)
        {
            return false;
        }

        result.CopyTo(words);

        return true;
    }

    /// <summary>True for "add temp.c, temp.c, -input.w": a difference of camera depths; gives its destination and the input.</summary>
    private static bool IsDifference(uint[] words, Instruction i, out Operand destination, out uint eye)
    {
        destination = default;
        eye = 0;

        if (i.Op != Add || i.Length != 8 || Extended(words[i.At]) || Saturated(words[i.At]))
        {
            return false;
        }

        if (!Read(words, i.At + 1, out destination) || !Read(words, destination.End, out Operand a) || !Read(words, a.End, out Operand b))
        {
            return false;
        }

        if (destination.Kind != Temp || destination.Selection != 0 || destination.Single < 0 || a.Kind != Temp || b.Kind != Input || b.Modifier != 1 || b.Single != 3)
        {
            return false;
        }

        eye = b.Index[0];

        return true;
    }

    /// <summary>A source operand that reads one part of a temporary register.</summary>
    private static uint Part(int component)
    {
        return 0x10000Au | ((uint)component << 4);
    }

    private static void AddWords(List<uint> to, uint[] words, int from, int end)
    {
        for (int w = from; w < end; w++)
        {
            to.Add(words[w]);
        }
    }

    /// <summary>Adds "mul difference, difference, spare.part".</summary>
    private static void Scale(List<uint> to, uint[] words, Operand difference, uint spare, int part)
    {
        to.Add(Mul | (7u << 24));
        AddWords(to, words, difference.At, difference.End);
        to.AddRange(new[] { Part(difference.Single), difference.Index[0], Part(part), spare });
    }

    /// <summary>
    ///     Finds where the program takes the surface's position from the camera's, after the differences: its
    ///     operands, and where the surface's height has to be read from instead when the register the position is
    ///     in only gets its height later (otherwise component -1). Refused when the other parts of that register
    ///     change between here and there.
    /// </summary>
    private static bool CameraDifference(uint[] words, List<Instruction> list, int after, out Operand world, out Operand camera, out uint heightRegister, out int heightComponent)
    {
        world = camera = default;
        heightRegister = 0;
        heightComponent = -1;

        for (int k = after + 1; k < list.Count; k++)
        {
            Instruction i = list[k];

            if (i.Op != Add || Extended(words[i.At]) || !Read(words, i.At + 1, out Operand d) || !Read(words, d.End, out world) || !Read(words, world.End, out camera))
            {
                continue;
            }

            if (camera.Kind != ConstantBuffer || camera.Index.Length != 2 || camera.Index[0] != CameraBuffer || camera.Index[1] != CameraRegister || camera.Modifier != 0)
            {
                continue;
            }

            if (d.Kind != Temp || d.Selection != 0 || (d.Components & 0xf) != 7 || world.Modifier != 1 || world.Selection != 1)
            {
                return false;
            }

            if (world.Kind == Input)
            {
                return true;
            }

            if (world.Kind != Temp)
            {
                return false;
            }

            int x = (int)(world.Components & 3);
            int y = (int)((world.Components >> 2) & 3);
            int z = (int)((world.Components >> 4) & 3);
            uint register = world.Index[0];
            uint sides = (1u << x) | (1u << z);

            for (int j = after + 1; j < k; j++)
            {
                if (Writes(words, list[j], register, sides))
                {
                    return false;
                }
            }

            for (int j = k - 1; j >= 0; j--)
            {
                Instruction m = list[j];

                if (m.Op != Mov || Extended(words[m.At]) || !Read(words, m.At + 1, out Operand md) || !Read(words, md.End, out Operand ms))
                {
                    continue;
                }

                if (md.Kind == Temp && md.Index[0] == register && md.Selection == 0 && (md.Components & 0xf) == 1u << y && ms.Kind == Input && ms.Single >= 0)
                {
                    heightRegister = ms.Index[0];
                    heightComponent = ms.Single;

                    return true;
                }
            }

            return false;
        }

        return false;
    }

    /// <summary>Whether an instruction writes any of some parts of a temporary register.</summary>
    private static bool Writes(uint[] words, Instruction i, uint register, uint parts)
    {
        // Declarations write nothing.
        if (i.Op >= 88 && i.Op <= 106 || i.Length < 2 || !Read(words, i.At + 1 + (Extended(words[i.At]) ? 1 : 0), out Operand d))
        {
            return false;
        }

        return d.Kind == Temp && d.Selection == 0 && d.Index.Length > 0 && d.Index[0] == register && (d.Components & parts) != 0;
    }

    /// <summary>Chooses instructions to write shorter until there is room for the words to add; null when there is not enough.</summary>
    private static Dictionary<int, uint[]> Room(uint[] words, List<Instruction> list, int needed, bool reciprocal)
    {
        Dictionary<int, uint[]> shorter = new Dictionary<int, uint[]>();
        int saved = 0;

        // div temp.c, l(1,1,1,1), temp.x  ->  rcp temp.c, temp.x; shader model 4 has no reciprocal.
        foreach (Instruction i in list)
        {
            if (saved >= needed || !reciprocal)
            {
                break;
            }

            if (i.Op != Div || i.Length != 10 || Extended(words[i.At]) || Saturated(words[i.At]) || !Read(words, i.At + 1, out Operand d) || !Read(words, d.End, out Operand a) || !Read(words, a.End, out Operand b))
            {
                continue;
            }

            if (d.Kind != Temp || d.Selection != 0 || d.Single < 0 || a.Kind != Immediate || a.Values.Length != 4 || b.Kind != Temp || b.Modifier != 0 || b.End != i.At + i.Length)
            {
                continue;
            }

            if (a.Values[0] != One || a.Values[1] != One || a.Values[2] != One || a.Values[3] != One)
            {
                continue;
            }

            List<uint> rcp = new List<uint> { Rcp | (5u << 24) };

            for (int w = d.At; w < b.End; w++)
            {
                if (w < a.At || w >= a.End)
                {
                    rcp.Add(words[w]);
                }
            }

            shorter[i.At] = rcp.ToArray();
            saved += 5;
        }

        // add temp.xyz, temp.xyzx, l(-0,-0,-1,0)  ->  add temp.z, temp.z, l(-1)
        foreach (Instruction i in list)
        {
            if (saved >= needed)
            {
                break;
            }

            if (i.Op != Add || i.Length != 10 || Extended(words[i.At]) || Saturated(words[i.At]) || !Read(words, i.At + 1, out Operand d) || !Read(words, d.End, out Operand a) || !Read(words, a.End, out Operand b))
            {
                continue;
            }

            if (d.Kind != Temp || d.Selection != 0 || (d.Components & 0xf) != 7 || a.Kind != Temp || a.Modifier != 0 || a.Index[0] != d.Index[0] || b.Kind != Immediate || b.Values.Length != 4)
            {
                continue;
            }

            if (b.Values[0] != MinusZero || b.Values[1] != MinusZero || b.Values[2] != MinusOne || b.Values[3] != 0)
            {
                continue;
            }

            // The source must read each part from itself, as xyz(x) does.
            if (a.Selection != 1 || (a.Components & 0x3f) != 0x24)
            {
                continue;
            }

            uint register = d.Index[0];

            shorter[i.At] = new[] { Add | (7u << 24), 0x100042u, register, 0x10002Au, register, 0x4001u, MinusOne };
            saved += 3;
        }

        // A four-part constant whose parts the instruction uses are all the same  ->  one number
        foreach (Instruction i in list)
        {
            if (saved >= needed)
            {
                break;
            }

            if (shorter.ContainsKey(i.At) || !PerPart.Contains(i.Op) || Extended(words[i.At]))
            {
                continue;
            }

            List<Operand> operands = new List<Operand>();
            int at = i.At + 1;
            bool plain = true;

            while (at < i.At + i.Length)
            {
                if (!Read(words, at, out Operand o))
                {
                    plain = false;
                    break;
                }

                operands.Add(o);
                at = o.End;
            }

            if (!plain || at != i.At + i.Length || operands.Count < 2 || (operands[0].Kind != Temp && operands[0].Kind != Output) || operands[0].Selection != 0)
            {
                continue;
            }

            uint mask = operands[0].Components & 0xf;
            List<uint> written = new List<uint> { 0 };
            int cut = 0;

            for (int n = 0; n < operands.Count; n++)
            {
                Operand o = operands[n];

                if (n > 0 && o.Kind == Immediate && o.Values.Length == 4 && Same(o.Values, mask, out uint value))
                {
                    written.Add(0x4001u);
                    written.Add(value);
                    cut += 3;
                }
                else
                {
                    AddWords(written, words, o.At, o.End);
                }
            }

            if (cut == 0)
            {
                continue;
            }

            written[0] = (words[i.At] & ~(0x7fu << 24)) | ((uint)(i.Length - cut) << 24);
            shorter[i.At] = written.ToArray();
            saved += cut;
        }

        return saved >= needed ? shorter : null;
    }

    /// <summary>Whether the parts of a constant an instruction writes to are all one value, and which.</summary>
    private static bool Same(uint[] values, uint mask, out uint value)
    {
        value = 0;
        bool any = false;

        for (int c = 0; c < 4; c++)
        {
            if ((mask >> c & 1) == 0)
            {
                continue;
            }

            if (any && values[c] != value)
            {
                return false;
            }

            value = values[c];
            any = true;
        }

        return any;
    }

    private static bool Extended(uint opcode)
    {
        return opcode >> 31 != 0;
    }

    private static bool Saturated(uint opcode)
    {
        return ((opcode >> 13) & 1) != 0;
    }

    private static List<Instruction> Instructions(uint[] words)
    {
        List<Instruction> list = new List<Instruction>();
        int at = 2;

        while (at < words.Length)
        {
            uint op = words[at] & 0x7ff;
            int length = op == CustomData ? (int)words[at + 1] : (int)((words[at] >> 24) & 0x7f);

            if (length <= 0)
            {
                break;
            }

            list.Add(new Instruction { At = at, Op = op, Length = length });
            at += length;
        }

        return list;
    }

    /// <summary>Reads one operand with plain indices; false for anything else, such as an index read from a register.</summary>
    private static bool Read(uint[] words, int at, out Operand operand)
    {
        operand = default;

        if (at >= words.Length)
        {
            return false;
        }

        uint token = words[at];
        int next = at + 1;
        uint modifier = 0;
        bool extended = token >> 31 != 0;

        while (extended)
        {
            if (next >= words.Length)
            {
                return false;
            }

            uint more = words[next++];

            if ((more & 0x3f) == 1)
            {
                modifier = (more >> 6) & 0xff;
            }

            extended = more >> 31 != 0;
        }

        operand.At = at;
        operand.Kind = (token >> 12) & 0xff;
        operand.Selection = (token >> 2) & 3;
        operand.Components = (token >> 4) & 0xff;
        operand.Modifier = modifier;

        if (operand.Kind == Immediate)
        {
            int count = (token & 3) == 2 ? 4 : 1;

            if (next + count > words.Length)
            {
                return false;
            }

            operand.Values = new uint[count];
            System.Array.Copy(words, next, operand.Values, 0, count);
            operand.Index = new uint[0];
            operand.End = next + count;

            return true;
        }

        int dimensions = (int)((token >> 20) & 3);

        operand.Index = new uint[dimensions];

        for (int k = 0; k < dimensions; k++)
        {
            if (((token >> (22 + 3 * k)) & 7) != 0 || next >= words.Length)
            {
                return false;
            }

            operand.Index[k] = words[next++];
        }

        operand.End = next;

        return true;
    }
}
