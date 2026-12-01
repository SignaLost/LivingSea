using System;
using System.Collections.Generic;
using System.IO;
using NullSignal.Shared;

namespace LivingSea.Core;

/// <summary>
///     Makes one of the game's shader bundles over with one shader's programs rewritten. The changed shader is
///     put at the end of the file it is in and the file's table is pointed at it; the old one stays where it
///     was, unused. Nothing else in the bundle moves, so its blocks are taken as they are.
/// </summary>
internal static class ShaderBundle
{
    private const int ObjectAlignment = 16;

    /// <summary>Gives out the changed bundle and returns true, or returns false when the rewrite changed nothing in the shader.</summary>
    internal static bool Rewrite(string source, IBundleOutput output, string shaderPath, Func<uint[], Dxbc.Signatures, bool> rewrite, out int programs, out List<uint> untouched)
    {
        programs = 0;
        untouched = new List<uint>();

        using (UnityBundle bundle = UnityBundle.Open(source))
        {
            foreach (UnityBundle.Node node in bundle.Nodes)
            {
                // Streamed resources ride along in the same bundle; they are not serialized files.
                if (node.Path.EndsWith(".resS") || node.Path.EndsWith(".resource") || node.Size < SerializedFile.HeaderSize)
                {
                    continue;
                }

                int headLength = SerializedFile.HeadLength(bundle.Read(node.Offset, SerializedFile.HeaderSize));
                SerializedFile file = SerializedFile.Parse(bundle.Read(node.Offset, headLength));
                Dictionary<long, string> wanted = Wanted(bundle, node, file, shaderPath);

                if (wanted.Count == 0)
                {
                    continue;
                }

                List<UnityBundle.Overwrite> overwrites = new List<UnityBundle.Overwrite>();
                MemoryStream added = new MemoryStream();

                // The new object starts on a boundary of its own, whatever the file's length was.
                long newEnd = Align(node.Size);

                added.Write(new byte[newEnd - node.Size], 0, (int)(newEnd - node.Size));

                foreach (SerializedFile.Entry entry in file.Objects)
                {
                    if (entry.Class != SerializedFile.ShaderClass || !wanted.ContainsKey(entry.PathId))
                    {
                        continue;
                    }

                    byte[] shader = bundle.Read(node.Offset + file.DataStart + entry.Start, entry.Size);
                    byte[] split = ShaderObject.Rewrite(shader,
                        platform => platform == ShaderObject.Direct3D11 ? segment => Dxbc.Rewrite(segment, rewrite) : (Func<byte[], int>)null,
                        out Dictionary<uint, int> changed, out untouched);

                    changed.TryGetValue(ShaderObject.Direct3D11, out programs);

                    if (split == null)
                    {
                        continue;
                    }

                    overwrites.Add(Number(node.Offset + entry.StartAt, BitConverter.GetBytes(newEnd - file.DataStart)));
                    overwrites.Add(Number(node.Offset + entry.SizeAt, BitConverter.GetBytes((uint)split.Length)));

                    added.Write(split, 0, split.Length);
                    newEnd += split.Length;

                    long padded = Align(newEnd);

                    added.Write(new byte[padded - newEnd], 0, (int)(padded - newEnd));
                    newEnd = padded;
                }

                if (overwrites.Count == 0)
                {
                    continue;
                }

                byte[] fileSize = new byte[8];

                Bytes.PutI64Big(fileSize, 0, newEnd);
                overwrites.Add(Number(node.Offset + SerializedFile.FileSizeAt, fileSize));

                bundle.WriteChanged(output, overwrites, node, added.ToArray());

                return true;
            }

            return false;
        }
    }

    /// <summary>Returns the id of the shader asked for, read from the file's own list of assets.</summary>
    private static Dictionary<long, string> Wanted(UnityBundle bundle, UnityBundle.Node node, SerializedFile file, string shaderPath)
    {
        foreach (SerializedFile.Entry entry in file.Objects)
        {
            if (entry.Class == SerializedFile.AssetBundleClass)
            {
                return AssetIndex.Find(bundle.Read(node.Offset + file.DataStart + entry.Start, entry.Size), new[] { shaderPath });
            }
        }

        return new Dictionary<long, string>();
    }

    private static UnityBundle.Overwrite Number(long at, byte[] bytes)
    {
        return new UnityBundle.Overwrite { At = at, Bytes = bytes };
    }

    private static long Align(long value)
    {
        return (value + ObjectAlignment - 1) / ObjectAlignment * ObjectAlignment;
    }
}
