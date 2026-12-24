using System.Text;

namespace Spektr.Core;

// Один кадр в памяти. Своя палитра на каждый кадр оставляет больше оттенков для плавных переходов.
public sealed class GifEncoder : IDisposable
{
    private readonly BinaryWriter _writer;
    private readonly int _width, _height;
    private readonly bool _transparent;
    private readonly int _bits;
    private readonly byte[] _indices;

    public GifEncoder(Stream stream, int width, int height, bool transparent, int loops, int quality)
    {
        _writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        (_width, _height, _transparent) = (width, height, transparent);
        _indices = new byte[width * height];
        _bits = quality > 80 ? 7 : quality > 50 ? 6 : 5;
        _writer.Write("GIF89a"u8);
        Size();
        _writer.Write(new byte[] { 0x70, 0, 0 });
        if (loops == 1) return;
        _writer.Write(new byte[] { 0x21, 0xff, 11 });
        _writer.Write("NETSCAPE2.0"u8);
        _writer.Write(new byte[] { 3, 1 });
        _writer.Write((ushort)Math.Max(0, loops - 1));
        _writer.Write((byte)0);
    }

    private void Size()
    {
        _writer.Write((ushort)_width);
        _writer.Write((ushort)_height);
    }

    private sealed class Bin(int color)
    {
        public readonly int R = color >> 16 & 255, G = color >> 8 & 255, B = color & 255;
        public int Count;
        public byte Index;
    }

    private int Key(int color)
    {
        int mask = 255 << (8 - _bits) & 255;
        return color & (mask | mask << 8 | mask << 16);
    }

    public void Frame(int[] pixels, int delay, CancellationToken token)
    {
        Dictionary<int, Bin> bins = [];
        for (int i = 0; i < pixels.Length; i++)
        {
            if (i % 65536 == 0) token.ThrowIfCancellationRequested();
            int c = pixels[i];
            if (_transparent && c >>> 24 < 128) continue;
            int key = Key(c);
            if (!bins.TryGetValue(key, out var bin)) bins[key] = bin = new(c);
            bin.Count++;
        }

        _writer.Write(new byte[] { 0x21, 0xf9, 4, (byte)(_transparent ? 9 : 4) });
        _writer.Write((ushort)Math.Max(1, delay));
        _writer.Write(new byte[] { 0, 0, 0x2c, 0, 0, 0, 0 });
        Size();
        _writer.Write((byte)0x87);
        byte[] table = new byte[768];
        int first = _transparent ? 1 : 0;
        if (bins.Count != 0) Split(bins.Values.ToArray(), first, 256 - first, table);
        _writer.Write(table);
        for (int i = 0; i < pixels.Length; i++)
        {
            int c = pixels[i];
            _indices[i] = _transparent && c >>> 24 < 128 ? (byte)0 : bins[Key(c)].Index;
        }
        Compress(token);
    }

    // Median cut по каналу с наибольшим разбросом.
    private static void Split(Span<Bin> bins, int index, int space, byte[] table)
    {
        if (space == 1 || bins.Length == 1)
        {
            long r = 0, g = 0, b = 0, count = 0;
            foreach (var bin in bins)
            {
                bin.Index = (byte)index;
                count += bin.Count;
                r += (long)bin.R * bin.Count;
                g += (long)bin.G * bin.Count;
                b += (long)bin.B * bin.Count;
            }
            table[3 * index] = (byte)(r / count);
            table[3 * index + 1] = (byte)(g / count);
            table[3 * index + 2] = (byte)(b / count);
            return;
        }
        int r0 = 255, g0 = 255, b0 = 255, r1 = 0, g1 = 0, b1 = 0;
        foreach (var bin in bins)
        {
            r0 = Math.Min(r0, bin.R); r1 = Math.Max(r1, bin.R);
            g0 = Math.Min(g0, bin.G); g1 = Math.Max(g1, bin.G);
            b0 = Math.Min(b0, bin.B); b1 = Math.Max(b1, bin.B);
        }
        int range = Math.Max(r1 - r0, Math.Max(g1 - g0, b1 - b0));
        if (range == r1 - r0) bins.Sort((a, b) => a.R.CompareTo(b.R));
        else if (range == g1 - g0) bins.Sort((a, b) => a.G.CompareTo(b.G));
        else bins.Sort((a, b) => a.B.CompareTo(b.B));
        int half = bins.Length / 2;
        Split(bins[..half], index, space / 2, table);
        Split(bins[half..], index + space / 2, space - space / 2, table);
    }

    private void Compress(CancellationToken token)
    {
        _writer.Write((byte)8);
        byte[] block = new byte[255];
        int length = 0, bits = 0, buffer = 0, width = 9, next = 258;
        void Write(int code)
        {
            buffer |= code << bits;
            bits += width;
            while (bits >= 8)
            {
                block[length++] = (byte)buffer;
                buffer >>= 8;
                bits -= 8;
                if (length < 255) continue;
                _writer.Write((byte)length);
                _writer.Write(block);
                length = 0;
            }
        }
        Dictionary<int, int> dictionary = new(4096);
        Write(256);
        int prefix = _indices[0];
        for (int i = 1; i < _indices.Length; i++)
        {
            if (i % 65536 == 0) token.ThrowIfCancellationRequested();
            int pair = prefix << 8 | _indices[i];
            if (dictionary.TryGetValue(pair, out int code)) { prefix = code; continue; }
            Write(prefix);
            if (next == 1 << width && width < 12) width++;
            if (next < 4096) dictionary.Add(pair, next++);
            else
            {
                Write(256);
                dictionary.Clear();
                next = 258;
                width = 9;
            }
            prefix = _indices[i];
        }
        Write(prefix);
        if (next == 1 << width && width < 12) width++;
        Write(257);
        if (bits > 0) block[length++] = (byte)buffer;
        if (length > 0)
        {
            _writer.Write((byte)length);
            _writer.Write(block, 0, length);
        }
        _writer.Write((byte)0);
    }

    public void Dispose()
    {
        _writer.Write((byte)0x3b);
        _writer.Dispose();
    }
}
