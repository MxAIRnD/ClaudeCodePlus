using System;
using System.Buffers;
using System.IO;

namespace Feature.CodexRuns;

/// <summary>
/// Reads a text file's lines from its end, so that the last of them cost the same in a file of any
/// size. It holds one block of the file at a time.
/// </summary>
internal static class TailLines
{
    private const int BlockSize = 64 * 1024;

    // A line of Codex's file can be a megabyte (a tool's whole output); none that is looked for comes near this.
    private const int MaxLine = 32 * 1024;

    /// <summary>Takes a line without its line break, cut when it is very long; true ends the reading.</summary>
    internal delegate bool Visitor(ReadOnlySpan<byte> line);

    /// <summary>
    /// Hands the finished lines of <paramref name="stream"/> to <paramref name="visit"/>, the last
    /// one first, back to the offset <paramref name="floor"/>, which is the beginning of a line.
    /// Returns the floor for the next reading: the beginning of the line not finished yet.
    /// </summary>
    internal static long Visit(Stream stream, long floor, Visitor visit)
    {
        byte[] block = ArrayPool<byte>.Shared.Rent(BlockSize);
        byte[] apart = ArrayPool<byte>.Shared.Rent(MaxLine);
        try
        {
            long next = floor;
            long end = -1; // where the line being looked for ends; none before the last line break is met
            long at = stream.Length;
            int size = 0;
            while (at > floor)
            {
                size = (int)Math.Min(BlockSize, at - floor);
                at -= size;
                stream.Position = at;
                stream.ReadExactly(block, 0, size);
                int i = size;
                while ((i = block.AsSpan(0, i).LastIndexOf((byte)'\n')) >= 0)
                {
                    if (end < 0)
                    {
                        next = at + i + 1;
                    }
                    else if (visit(Line(at + i + 1, end)))
                    {
                        return next;
                    }

                    end = at + i;
                }
            }

            if (end >= 0)
            {
                visit(Line(floor, end));
            }

            return next;

            // A line that ends in a block read before this one is read once more, by itself.
            ReadOnlySpan<byte> Line(long from, long to)
            {
                int length = (int)Math.Min(MaxLine, to - from);
                ReadOnlySpan<byte> line;
                if (from + length <= at + size)
                {
                    line = block.AsSpan((int)(from - at), length);
                }
                else
                {
                    stream.Position = from;
                    stream.ReadExactly(apart, 0, length);
                    line = apart.AsSpan(0, length);
                }

                return line.EndsWith("\r"u8) ? line[..^1] : line;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(block);
            ArrayPool<byte>.Shared.Return(apart);
        }
    }
}
